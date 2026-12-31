using System.Collections.Generic;
using UnityEngine;

namespace FogSimulation
{
    public enum FogZoneShape
    {
        Cylinder = 0,
        Box = 1,
        Rectangle = 2,
        Polygon = 3
    }

    public enum FogZoneWindMode
    {
        Global = 0,
        Custom = 1,
        None = 2
    }

    [ExecuteAlways]
    [AddComponentMenu("Fog Simulation/Fog Zone")]
    [DisallowMultipleComponent]
    public class FogZone : MonoBehaviour
    {
        #region Constants
        public const int MAX_POLYGON_POINTS = 16;
        private const string BoundsChildName = "FogZoneBounds";
        #endregion

        #region Inspector
        [Header("Shape")]
        public FogZoneShape shape = FogZoneShape.Cylinder;

        [Min(0.5f)]
        public float radius = 15f;

        [Min(0.5f)]
        public float width = 20f;

        [Min(0.5f)]
        public float depth = 20f;

        public List<Vector2> polygonPoints = new List<Vector2>
        {
            new Vector2(-10f, -10f),
            new Vector2(10f, -10f),
            new Vector2(10f, 10f),
            new Vector2(-10f, 10f)
        };

        public float minHeight = 0f;
        public float maxHeight = 4f;

        [Header("Appearance")]
        [Range(0f, 2f)]
        public float baseDensity = 1f;

        [Range(0f, 1f)]
        public float edgeSoftness = 0.25f;

        public LayerMask layerMask = ~0;

        [Header("Wind")]
        public FogZoneWindMode windMode = FogZoneWindMode.Global;
        public Vector2 customWindDirection = new Vector2(1f, 0f);

        [Range(0f, 5f)]
        public float customWindSpeed = 1f;

        [Header("Relief")]
        public bool followRelief = true;

        [Header("Bounds Collider")]
        public bool useBoundsAsCollider = false;

        [Range(0.1f, 10f)]
        public float boundaryFalloffMeters = 1.5f;

        [SerializeField, HideInInspector]
        private bool pausedWithZones;

        [Header("Gizmo")]
        public Color gizmoColor = new Color(0.45f, 0.72f, 0.95f, 0.35f);
        #endregion

        #region StaticRegistry
        public static readonly List<FogZone> Active = new List<FogZone>();
        #endregion

        #region Internal
        private const int CylinderSegments = 32;
        private readonly List<Mesh> _colliderMeshes = new List<Mesh>();
        private readonly List<Vector2> _outline = new List<Vector2>(CylinderSegments);
        private int _colliderHash;
        private bool _colliderDirty = true;
#if UNITY_EDITOR
        private Mesh _previewMesh;
        private int _previewHash;
#endif
        #endregion

        #region Properties
        public float WorldMinY => transform.position.y + minHeight;
        public float WorldMaxY => transform.position.y + Mathf.Max(maxHeight, minHeight + 0.1f);
        public float Height => Mathf.Max(maxHeight - minHeight, 0.1f);
        public Vector2 WindScroll { get; set; }

        public bool PausedWithZones
        {
            get => pausedWithZones;
            set => pausedWithZones = value;
        }
        public Vector2 CenterXZ => new Vector2(transform.position.x, transform.position.z);

        public float Inradius
        {
            get
            {
                if (shape == FogZoneShape.Cylinder) return Mathf.Max(radius, 0.5f);
                if (shape != FogZoneShape.Polygon) return Mathf.Max(Mathf.Min(width, depth), 0.5f) * 0.5f;
                Vector3 ext = GetWorldBounds().extents;
                return Mathf.Max(Mathf.Min(ext.x, ext.z), 0.25f);
            }
        }

        public bool OverlapsHeight(float floorY, float topY)
        {
            return WorldMaxY >= floorY && WorldMinY <= topY;
        }

        public void GetYawCosSin(out float cosYaw, out float sinYaw)
        {
            Vector3 fwd = transform.forward;
            Vector2 fwdXZ = new Vector2(fwd.x, fwd.z);
            if (fwdXZ.sqrMagnitude > 1e-5f)
            {
                fwdXZ.Normalize();
                cosYaw = fwdXZ.y;
                sinYaw = fwdXZ.x;
            }
            else
            {
                cosYaw = 1f;
                sinYaw = 0f;
            }
        }

        public Vector2 GetResolvedWind(Vector2 globalDir, float globalSpeed)
        {
            if (windMode == FogZoneWindMode.None)
                return Vector2.zero;

            if (windMode == FogZoneWindMode.Custom)
            {
                Vector2 dir = customWindDirection.sqrMagnitude > 1e-5f ? customWindDirection.normalized : Vector2.zero;
                return dir * customWindSpeed;
            }

            Vector2 gDir = globalDir.sqrMagnitude > 1e-5f ? globalDir.normalized : Vector2.zero;
            return gDir * globalSpeed;
        }

        public Bounds GetWorldBounds()
        {
            Vector3 center = transform.position;
            float yMin = center.y + minHeight;
            float yMax = center.y + Mathf.Max(maxHeight, minHeight + 0.1f);
            float midY = (yMin + yMax) * 0.5f;
            float h = Mathf.Max(yMax - yMin, 0.1f);

            if (shape == FogZoneShape.Cylinder)
            {
                float r = Mathf.Max(radius, 0.5f);
                return new Bounds(new Vector3(center.x, midY, center.z), new Vector3(r * 2f, h, r * 2f));
            }

            if (shape == FogZoneShape.Box || shape == FogZoneShape.Rectangle)
            {
                float hw = Mathf.Max(width, 0.5f) * 0.5f;
                float hd = Mathf.Max(depth, 0.5f) * 0.5f;
                GetYawCosSin(out float c, out float s);
                float extX = Mathf.Abs(c) * hw + Mathf.Abs(s) * hd;
                float extZ = Mathf.Abs(s) * hw + Mathf.Abs(c) * hd;
                return new Bounds(new Vector3(center.x, midY, center.z), new Vector3(extX * 2f, h, extZ * 2f));
            }

            EnsurePolygonValid();
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minZ = float.MaxValue;
            float maxZ = float.MinValue;
            GetYawCosSin(out float pc, out float ps);
            for (int i = 0; i < polygonPoints.Count; i++)
            {
                Vector2 lp = polygonPoints[i];
                float wx = center.x + (lp.x * pc + lp.y * ps);
                float wz = center.z + (-lp.x * ps + lp.y * pc);
                if (wx < minX) minX = wx;
                if (wx > maxX) maxX = wx;
                if (wz < minZ) minZ = wz;
                if (wz > maxZ) maxZ = wz;
            }
            return new Bounds(
                new Vector3((minX + maxX) * 0.5f, midY, (minZ + maxZ) * 0.5f),
                new Vector3(Mathf.Max(maxX - minX, 0.5f), h, Mathf.Max(maxZ - minZ, 0.5f)));
        }

        public Vector3 TransformLocalXZToWorld(Vector2 localXZ, float localY)
        {
            GetYawCosSin(out float c, out float s);
            Vector3 p = transform.position;
            return new Vector3(
                p.x + (localXZ.x * c + localXZ.y * s),
                p.y + localY,
                p.z + (-localXZ.x * s + localXZ.y * c));
        }

        public Vector2 TransformWorldToLocalXZ(Vector3 worldPos)
        {
            GetYawCosSin(out float c, out float s);
            float dx = worldPos.x - transform.position.x;
            float dz = worldPos.z - transform.position.z;
            return new Vector2(dx * c - dz * s, dx * s + dz * c);
        }

        public bool ContainsXZ(Vector2 worldXZ)
        {
            Vector2 p = TransformWorldToLocalXZ(new Vector3(worldXZ.x, 0f, worldXZ.y));
            if (shape == FogZoneShape.Cylinder) return p.sqrMagnitude <= radius * radius;
            if (shape != FogZoneShape.Polygon) return Mathf.Abs(p.x) <= width * 0.5f && Mathf.Abs(p.y) <= depth * 0.5f;

            bool inside = false;
            for (int i = 0, k = polygonPoints.Count - 1; i < polygonPoints.Count; k = i++)
            {
                Vector2 a = polygonPoints[i];
                Vector2 b = polygonPoints[k];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        public void EnsurePolygonValid()
        {
            if (polygonPoints == null)
                polygonPoints = new List<Vector2>();

            if (polygonPoints.Count < 3)
            {
                polygonPoints.Clear();
                polygonPoints.Add(new Vector2(-10f, -10f));
                polygonPoints.Add(new Vector2(10f, -10f));
                polygonPoints.Add(new Vector2(10f, 10f));
                polygonPoints.Add(new Vector2(-10f, 10f));
            }

            if (polygonPoints.Count > MAX_POLYGON_POINTS)
                polygonPoints.RemoveRange(MAX_POLYGON_POINTS, polygonPoints.Count - MAX_POLYGON_POINTS);
        }
        #endregion

        #region ShapeEditing
        public void GetLocalOutline(List<Vector2> result)
        {
            result.Clear();
            if (shape == FogZoneShape.Cylinder)
            {
                float r = Mathf.Max(radius, 0.5f);
                for (int i = 0; i < CylinderSegments; i++)
                {
                    float a = i * (Mathf.PI * 2f / CylinderSegments);
                    result.Add(new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r));
                }
                return;
            }

            if (shape == FogZoneShape.Polygon)
            {
                EnsurePolygonValid();
                for (int i = 0; i < polygonPoints.Count; i++)
                    result.Add(polygonPoints[i]);
                return;
            }

            float hw = Mathf.Max(width, 0.5f) * 0.5f;
            float hd = Mathf.Max(depth, 0.5f) * 0.5f;
            result.Add(new Vector2(-hw, -hd));
            result.Add(new Vector2(hw, -hd));
            result.Add(new Vector2(hw, hd));
            result.Add(new Vector2(-hw, hd));
        }

        public void SetShape(FogZoneShape newShape)
        {
            if (newShape == shape) return;

            if (newShape == FogZoneShape.Polygon)
            {
                GetLocalOutline(_outline);
                int stride = shape == FogZoneShape.Cylinder ? CylinderSegments / 8 : 1;
                if (polygonPoints == null) polygonPoints = new List<Vector2>();
                polygonPoints.Clear();
                for (int i = 0; i < _outline.Count; i += stride)
                    polygonPoints.Add(_outline[i]);
            }
            else if (newShape != FogZoneShape.Cylinder && shape == FogZoneShape.Cylinder)
            {
                width = radius * 2f;
                depth = radius * 2f;
            }
            else if (newShape == FogZoneShape.Cylinder && shape != FogZoneShape.Polygon)
            {
                radius = Mathf.Max(width, depth) * 0.5f;
            }

            shape = newShape;
            _colliderDirty = true;
        }

        private int ComputeShapeHash()
        {
            unchecked
            {
                int hash = (int)shape * 397 + 17;
                hash = hash * 31 + minHeight.GetHashCode();
                hash = hash * 31 + maxHeight.GetHashCode();
                if (shape == FogZoneShape.Cylinder) return hash * 31 + radius.GetHashCode();
                if (shape != FogZoneShape.Polygon) return (hash * 31 + width.GetHashCode()) * 31 + depth.GetHashCode();
                if (polygonPoints == null) return hash;
                for (int i = 0; i < polygonPoints.Count; i++)
                {
                    hash = hash * 31 + polygonPoints[i].x.GetHashCode();
                    hash = hash * 31 + polygonPoints[i].y.GetHashCode();
                }
                return hash;
            }
        }
        #endregion

        #region Lifecycle
        private void OnEnable()
        {
            if (!Active.Contains(this))
                Active.Add(this);
            EnsurePolygonValid();
            _colliderDirty = true;
        }

        private void Update()
        {
            int hash = useBoundsAsCollider ? ComputeShapeHash() : 0;
            if (!_colliderDirty && hash == _colliderHash) return;
            _colliderHash = hash;
            _colliderDirty = false;
            SyncBoundaryCollider();
        }

        private void OnDisable()
        {
            Active.Remove(this);
            Transform child = transform.Find(BoundsChildName);
            if (child != null)
            {
                Collider[] cols = child.GetComponents<Collider>();
                for (int i = 0; i < cols.Length; i++)
                    cols[i].enabled = false;
            }
#if UNITY_EDITOR
            FogZoneMesh.Release(_previewMesh);
            _previewMesh = null;
#endif
        }

        private void OnDestroy()
        {
            ReleaseColliderMeshes();
        }

        private void OnValidate()
        {
            if (radius < 0.5f) radius = 0.5f;
            if (width < 0.5f) width = 0.5f;
            if (depth < 0.5f) depth = 0.5f;
            if (maxHeight < minHeight + 0.1f) maxHeight = minHeight + 0.1f;
            if (boundaryFalloffMeters < 0.1f) boundaryFalloffMeters = 0.1f;
            EnsurePolygonValid();
            _colliderDirty = true;
        }
        #endregion

        #region BoundsCollider
        private void SyncBoundaryCollider()
        {
            Transform child = transform.Find(BoundsChildName);

            if (child != null)
            {
                Collider[] old = child.GetComponents<Collider>();
                for (int i = 0; i < old.Length; i++)
                    DestroySafe(old[i]);
            }
            ReleaseColliderMeshes();

            if (!useBoundsAsCollider)
            {
                if (child != null) DestroySafe(child.gameObject);
                return;
            }

            if (child == null)
            {
                var go = new GameObject(BoundsChildName);
                go.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild | HideFlags.NotEditable;
                child = go.transform;
                child.SetParent(transform, false);
            }

            child.gameObject.layer = gameObject.layer;
            child.localPosition = Vector3.zero;
            child.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            child.localScale = InverseScale(transform.lossyScale);

            float yMin = minHeight;
            float yMax = minHeight + Height;

            if (shape == FogZoneShape.Box || shape == FogZoneShape.Rectangle)
            {
                BoxCollider box = child.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = new Vector3(0f, (yMin + yMax) * 0.5f, 0f);
                box.size = new Vector3(Mathf.Max(width, 0.5f), yMax - yMin, Mathf.Max(depth, 0.5f));
                return;
            }

            GetLocalOutline(_outline);
            if (FogZoneMesh.IsConvex(_outline))
            {
                AddPrismCollider(child.gameObject, _outline, yMin, yMax);
                return;
            }

            var tris = new List<int>();
            var piece = new List<Vector2>(3);
            FogZoneMesh.Triangulate(_outline, tris);
            for (int i = 0; i < tris.Count; i += 3)
            {
                piece.Clear();
                piece.Add(_outline[tris[i]]);
                piece.Add(_outline[tris[i + 1]]);
                piece.Add(_outline[tris[i + 2]]);
                AddPrismCollider(child.gameObject, piece, yMin, yMax);
            }
        }

        private void AddPrismCollider(GameObject go, List<Vector2> outline, float yMin, float yMax)
        {
            Mesh mesh = FogZoneMesh.BuildPrism(outline, yMin, yMax, "FogZoneCollider");
            _colliderMeshes.Add(mesh);
            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.convex = true;
            mc.isTrigger = true;
            mc.sharedMesh = mesh;
        }

        private void ReleaseColliderMeshes()
        {
            for (int i = 0; i < _colliderMeshes.Count; i++)
                FogZoneMesh.Release(_colliderMeshes[i]);
            _colliderMeshes.Clear();
        }

        private static Vector3 InverseScale(Vector3 s)
        {
            return new Vector3(
                Mathf.Abs(s.x) > 1e-4f ? 1f / s.x : 1f,
                Mathf.Abs(s.y) > 1e-4f ? 1f / s.y : 1f,
                Mathf.Abs(s.z) > 1e-4f ? 1f / s.z : 1f);
        }

        private static void DestroySafe(Object obj)
        {
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
        #endregion

        #region Gizmos
#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            DrawZoneGizmo(false);
        }

        private void OnDrawGizmosSelected()
        {
            DrawZoneGizmo(true);
        }

        private void DrawZoneGizmo(bool selected)
        {
            Color fillCol = gizmoColor;
            if (FogSimulationFeature.Instance != null && FogSimulationFeature.Instance.settings != null)
            {
                Color fc = FogSimulationFeature.Instance.settings.fogColor;
                fc /= Mathf.Max(fc.maxColorComponent, 1f);
                fillCol = new Color(fc.r, fc.g, fc.b, Mathf.Clamp01(0.18f + baseDensity * 0.14f) * (selected ? 1.25f : 0.9f));
            }
            else
            {
                fillCol.a = selected ? 0.35f : 0.22f;
            }

            if (!Application.isPlaying || selected)
            {
                EnsurePreviewMesh();
                if (_previewMesh != null)
                {
                    Gizmos.color = fillCol;
                    Vector3 pos = transform.position;
                    Quaternion rot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                    Gizmos.DrawMesh(_previewMesh, pos, rot, Vector3.one);
                }
            }

            Color wireCol = useBoundsAsCollider
                ? new Color(1f, 0.72f, 0.22f, selected ? 0.95f : 0.55f)
                : new Color(fillCol.r, fillCol.g, fillCol.b, selected ? 0.95f : 0.5f);
            Gizmos.color = wireCol;

            if (shape == FogZoneShape.Cylinder)
                DrawCylinderWire(selected);
            else if (shape == FogZoneShape.Box || shape == FogZoneShape.Rectangle)
                DrawBoxWire(selected);
            else
                DrawPolygonWire();

            if (windMode == FogZoneWindMode.Custom)
            {
                Vector2 dir = customWindDirection.sqrMagnitude > 1e-5f ? customWindDirection.normalized : Vector2.right;
                Vector3 center = new Vector3(transform.position.x, (WorldMinY + WorldMaxY) * 0.5f, transform.position.z);
                Vector3 end = center + new Vector3(dir.x, 0f, dir.y) * Mathf.Max(customWindSpeed * 3f, 2f);
                Gizmos.color = new Color(0.25f, 1f, 0.85f, 0.9f);
                Gizmos.DrawLine(center, end);
                Gizmos.DrawSphere(end, 0.25f);
            }
        }

        private void DrawCylinderWire(bool selected)
        {
            Vector3 center = transform.position;
            float yMin = center.y + minHeight;
            float yMax = center.y + Mathf.Max(maxHeight, minHeight + 0.1f);
            float r = Mathf.Max(radius, 0.5f);

            const int segments = 48;
            float step = Mathf.PI * 2f / segments;

            Vector3 prevBot = new Vector3(center.x + r, yMin, center.z);
            Vector3 prevTop = new Vector3(center.x + r, yMax, center.z);

            for (int i = 1; i <= segments; i++)
            {
                float a = i * step;
                float cx = Mathf.Cos(a) * r;
                float sz = Mathf.Sin(a) * r;
                Vector3 curBot = new Vector3(center.x + cx, yMin, center.z + sz);
                Vector3 curTop = new Vector3(center.x + cx, yMax, center.z + sz);
                Gizmos.DrawLine(prevBot, curBot);
                Gizmos.DrawLine(prevTop, curTop);
                prevBot = curBot;
                prevTop = curTop;
            }

            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f;
                float cx = Mathf.Cos(a) * r;
                float sz = Mathf.Sin(a) * r;
                Gizmos.DrawLine(
                    new Vector3(center.x + cx, yMin, center.z + sz),
                    new Vector3(center.x + cx, yMax, center.z + sz));
            }

            if (selected && (useBoundsAsCollider || edgeSoftness > 0.01f))
            {
                float innerR = useBoundsAsCollider
                    ? Mathf.Max(r - boundaryFalloffMeters, 0.1f)
                    : r * Mathf.Clamp01(1f - edgeSoftness);
                Color innerColor = Gizmos.color;
                innerColor.a = 0.45f;
                Gizmos.color = innerColor;
                Vector3 prevIn = new Vector3(center.x + innerR, yMin, center.z);
                for (int i = 1; i <= segments; i++)
                {
                    float a = i * step;
                    Vector3 curIn = new Vector3(center.x + Mathf.Cos(a) * innerR, yMin, center.z + Mathf.Sin(a) * innerR);
                    Gizmos.DrawLine(prevIn, curIn);
                    prevIn = curIn;
                }
            }
        }

        private void DrawBoxWire(bool selected)
        {
            float hw = Mathf.Max(width, 0.5f) * 0.5f;
            float hd = Mathf.Max(depth, 0.5f) * 0.5f;
            float yMax = Mathf.Max(maxHeight, minHeight + 0.1f);

            Vector3 b0 = TransformLocalXZToWorld(new Vector2(-hw, -hd), minHeight);
            Vector3 b1 = TransformLocalXZToWorld(new Vector2(hw, -hd), minHeight);
            Vector3 b2 = TransformLocalXZToWorld(new Vector2(hw, hd), minHeight);
            Vector3 b3 = TransformLocalXZToWorld(new Vector2(-hw, hd), minHeight);

            Vector3 t0 = TransformLocalXZToWorld(new Vector2(-hw, -hd), yMax);
            Vector3 t1 = TransformLocalXZToWorld(new Vector2(hw, -hd), yMax);
            Vector3 t2 = TransformLocalXZToWorld(new Vector2(hw, hd), yMax);
            Vector3 t3 = TransformLocalXZToWorld(new Vector2(-hw, hd), yMax);

            Gizmos.DrawLine(b0, b1); Gizmos.DrawLine(b1, b2); Gizmos.DrawLine(b2, b3); Gizmos.DrawLine(b3, b0);
            Gizmos.DrawLine(t0, t1); Gizmos.DrawLine(t1, t2); Gizmos.DrawLine(t2, t3); Gizmos.DrawLine(t3, t0);
            Gizmos.DrawLine(b0, t0); Gizmos.DrawLine(b1, t1); Gizmos.DrawLine(b2, t2); Gizmos.DrawLine(b3, t3);

            if (selected && useBoundsAsCollider)
            {
                float ihw = Mathf.Max(hw - boundaryFalloffMeters, 0.1f);
                float ihd = Mathf.Max(hd - boundaryFalloffMeters, 0.1f);
                Color innerColor = Gizmos.color;
                innerColor.a = 0.45f;
                Gizmos.color = innerColor;
                Vector3 i0 = TransformLocalXZToWorld(new Vector2(-ihw, -ihd), minHeight);
                Vector3 i1 = TransformLocalXZToWorld(new Vector2(ihw, -ihd), minHeight);
                Vector3 i2 = TransformLocalXZToWorld(new Vector2(ihw, ihd), minHeight);
                Vector3 i3 = TransformLocalXZToWorld(new Vector2(-ihw, ihd), minHeight);
                Gizmos.DrawLine(i0, i1); Gizmos.DrawLine(i1, i2); Gizmos.DrawLine(i2, i3); Gizmos.DrawLine(i3, i0);
            }
        }

        private void DrawPolygonWire()
        {
            EnsurePolygonValid();
            int n = polygonPoints.Count;
            float yMax = Mathf.Max(maxHeight, minHeight + 0.1f);

            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                Vector3 b0 = TransformLocalXZToWorld(polygonPoints[i], minHeight);
                Vector3 b1 = TransformLocalXZToWorld(polygonPoints[next], minHeight);
                Vector3 t0 = TransformLocalXZToWorld(polygonPoints[i], yMax);
                Vector3 t1 = TransformLocalXZToWorld(polygonPoints[next], yMax);
                Gizmos.DrawLine(b0, b1);
                Gizmos.DrawLine(t0, t1);
                Gizmos.DrawLine(b0, t0);
            }
        }

        private void EnsurePreviewMesh()
        {
            int hash = ComputeShapeHash();
            if (_previewMesh != null && _previewHash == hash) return;

            FogZoneMesh.Release(_previewMesh);
            GetLocalOutline(_outline);
            _previewMesh = FogZoneMesh.BuildPrism(_outline, minHeight, minHeight + Height, "FogZonePreview");
            _previewHash = hash;
        }
#endif
        #endregion
    }
}
