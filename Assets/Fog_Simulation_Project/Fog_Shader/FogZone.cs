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

        [Header("Bounds Collider")]
        public bool useBoundsAsCollider = false;

        [Range(0.1f, 10f)]
        public float boundaryFalloffMeters = 1.5f;

        [Header("Gizmo")]
        public Color gizmoColor = new Color(0.45f, 0.72f, 0.95f, 0.35f);
        #endregion

        #region StaticRegistry
        public static readonly List<FogZone> Active = new List<FogZone>();
        #endregion

        #region Internal
#if UNITY_EDITOR
        private Mesh _previewMesh;
        private FogZoneShape _lastMeshShape = (FogZoneShape)(-1);
        private float _lastMeshRadius;
        private float _lastMeshWidth;
        private float _lastMeshDepth;
        private float _lastMeshMinH;
        private float _lastMeshMaxH;
        private int _lastPolyHash;
#endif
        #endregion

        #region Properties
        public float WorldMinY => transform.position.y + minHeight;
        public float WorldMaxY => transform.position.y + Mathf.Max(maxHeight, minHeight + 0.1f);
        public float Height => Mathf.Max(maxHeight - minHeight, 0.1f);
        public Vector2 CenterXZ => new Vector2(transform.position.x, transform.position.z);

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

        #region Lifecycle
        private void OnEnable()
        {
            if (!Active.Contains(this))
                Active.Add(this);
            EnsurePolygonValid();
            SyncBoundaryCollider();
        }

        private void OnDisable()
        {
            Active.Remove(this);
#if UNITY_EDITOR
            if (_previewMesh != null)
            {
                DestroyImmediate(_previewMesh);
                _previewMesh = null;
            }
#endif
        }

        private void OnValidate()
        {
            if (radius < 0.5f) radius = 0.5f;
            if (width < 0.5f) width = 0.5f;
            if (depth < 0.5f) depth = 0.5f;
            if (maxHeight < minHeight + 0.1f) maxHeight = minHeight + 0.1f;
            if (boundaryFalloffMeters < 0.1f) boundaryFalloffMeters = 0.1f;
            EnsurePolygonValid();
            SyncBoundaryCollider();
        }
        #endregion

        #region BoundsCollider
        public void SyncBoundaryCollider()
        {
            Transform child = transform.Find(BoundsChildName);

            if (!useBoundsAsCollider)
            {
                if (child != null)
                {
                    if (Application.isPlaying)
                        Destroy(child.gameObject);
                    else
                        DestroyImmediate(child.gameObject);
                }
                return;
            }

            if (child == null)
            {
                GameObject go = new GameObject(BoundsChildName);
                go.hideFlags = HideFlags.DontSaveInBuild;
                child = go.transform;
                child.SetParent(transform, false);
            }

            child.localPosition = Vector3.zero;
            child.localRotation = Quaternion.identity;
            child.localScale = Vector3.one;

            float h = Height;
            float midY = (minHeight + Mathf.Max(maxHeight, minHeight + 0.1f)) * 0.5f;

            if (shape == FogZoneShape.Cylinder)
            {
                RemoveColliderIfTypeMismatch<CapsuleCollider>(child.gameObject);
                CapsuleCollider cap = child.GetComponent<CapsuleCollider>();
                if (cap == null) cap = child.gameObject.AddComponent<CapsuleCollider>();
                cap.isTrigger = true;
                cap.center = new Vector3(0f, midY, 0f);
                cap.radius = Mathf.Max(radius, 0.5f);
                cap.height = Mathf.Max(h, cap.radius * 2f);
            }
            else if (shape == FogZoneShape.Box || shape == FogZoneShape.Rectangle)
            {
                RemoveColliderIfTypeMismatch<BoxCollider>(child.gameObject);
                BoxCollider box = child.GetComponent<BoxCollider>();
                if (box == null) box = child.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = new Vector3(0f, midY, 0f);
                box.size = new Vector3(Mathf.Max(width, 0.5f), h, Mathf.Max(depth, 0.5f));
            }
            else
            {
                RemoveColliderIfTypeMismatch<MeshCollider>(child.gameObject);
                MeshCollider mc = child.GetComponent<MeshCollider>();
                if (mc == null) mc = child.gameObject.AddComponent<MeshCollider>();
                mc.convex = true;
                mc.isTrigger = true;
#if UNITY_EDITOR
                EnsurePreviewMesh();
                mc.sharedMesh = _previewMesh;
#else
                mc.sharedMesh = BuildPolygonVolumeMesh();
#endif
            }
        }

        private static void RemoveColliderIfTypeMismatch<T>(GameObject go) where T : Collider
        {
            Collider[] cols = go.GetComponents<Collider>();
            for (int i = 0; i < cols.Length; i++)
            {
                if (!(cols[i] is T))
                {
                    if (Application.isPlaying) Destroy(cols[i]);
                    else DestroyImmediate(cols[i]);
                }
            }
        }

        private Mesh BuildPolygonVolumeMesh()
        {
            EnsurePolygonValid();
            int n = polygonPoints.Count;
            Vector3[] verts = new Vector3[n * 2];
            float yMin = minHeight;
            float yMax = Mathf.Max(maxHeight, minHeight + 0.1f);

            for (int i = 0; i < n; i++)
            {
                Vector2 p = polygonPoints[i];
                verts[i] = new Vector3(p.x, yMin, p.y);
                verts[i + n] = new Vector3(p.x, yMax, p.y);
            }

            List<int> tris = new List<int>(n * 12);
            for (int i = 1; i < n - 1; i++)
            {
                tris.Add(0);
                tris.Add(i);
                tris.Add(i + 1);

                tris.Add(n);
                tris.Add(n + i + 1);
                tris.Add(n + i);
            }

            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                int b0 = i;
                int b1 = next;
                int t0 = i + n;
                int t1 = next + n;

                tris.Add(b0);
                tris.Add(t0);
                tris.Add(t1);

                tris.Add(b0);
                tris.Add(t1);
                tris.Add(b1);
            }

            Mesh m = new Mesh { name = "FogZonePolygon" };
            m.vertices = verts;
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            return m;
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

        private int ComputePolyHash()
        {
            if (polygonPoints == null) return 0;
            int hash = polygonPoints.Count;
            for (int i = 0; i < polygonPoints.Count; i++)
            {
                hash = hash * 31 + polygonPoints[i].x.GetHashCode();
                hash = hash * 31 + polygonPoints[i].y.GetHashCode();
            }
            return hash;
        }

        private void EnsurePreviewMesh()
        {
            int polyHash = shape == FogZoneShape.Polygon ? ComputePolyHash() : 0;
            bool dirty = _previewMesh == null
                || _lastMeshShape != shape
                || !Mathf.Approximately(_lastMeshRadius, radius)
                || !Mathf.Approximately(_lastMeshWidth, width)
                || !Mathf.Approximately(_lastMeshDepth, depth)
                || !Mathf.Approximately(_lastMeshMinH, minHeight)
                || !Mathf.Approximately(_lastMeshMaxH, maxHeight)
                || _lastPolyHash != polyHash;

            if (!dirty) return;

            if (_previewMesh != null)
                DestroyImmediate(_previewMesh);

            _lastMeshShape = shape;
            _lastMeshRadius = radius;
            _lastMeshWidth = width;
            _lastMeshDepth = depth;
            _lastMeshMinH = minHeight;
            _lastMeshMaxH = maxHeight;
            _lastPolyHash = polyHash;

            if (shape == FogZoneShape.Cylinder)
                _previewMesh = BuildCylinderVolumeMesh();
            else if (shape == FogZoneShape.Box || shape == FogZoneShape.Rectangle)
                _previewMesh = BuildBoxVolumeMesh();
            else
                _previewMesh = BuildPolygonVolumeMesh();

            _previewMesh.hideFlags = HideFlags.HideAndDontSave;
        }

        private Mesh BuildCylinderVolumeMesh()
        {
            const int seg = 32;
            float r = Mathf.Max(radius, 0.5f);
            float yMin = minHeight;
            float yMax = Mathf.Max(maxHeight, minHeight + 0.1f);

            Vector3[] verts = new Vector3[seg * 2 + 2];
            verts[0] = new Vector3(0f, yMin, 0f);
            verts[1] = new Vector3(0f, yMax, 0f);
            for (int i = 0; i < seg; i++)
            {
                float a = i * (Mathf.PI * 2f / seg);
                float cx = Mathf.Cos(a) * r;
                float sz = Mathf.Sin(a) * r;
                verts[2 + i] = new Vector3(cx, yMin, sz);
                verts[2 + seg + i] = new Vector3(cx, yMax, sz);
            }

            List<int> tris = new List<int>(seg * 12);
            for (int i = 0; i < seg; i++)
            {
                int next = (i + 1) % seg;
                int b0 = 2 + i;
                int b1 = 2 + next;
                int t0 = 2 + seg + i;
                int t1 = 2 + seg + next;

                tris.Add(0); tris.Add(b0); tris.Add(b1);
                tris.Add(1); tris.Add(t1); tris.Add(t0);
                tris.Add(b0); tris.Add(t0); tris.Add(t1);
                tris.Add(b0); tris.Add(t1); tris.Add(b1);
            }

            Mesh m = new Mesh { name = "FogZoneCylinderPreview" };
            m.vertices = verts;
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            return m;
        }

        private Mesh BuildBoxVolumeMesh()
        {
            float hw = Mathf.Max(width, 0.5f) * 0.5f;
            float hd = Mathf.Max(depth, 0.5f) * 0.5f;
            float yMin = minHeight;
            float yMax = Mathf.Max(maxHeight, minHeight + 0.1f);

            Vector3[] verts =
            {
                new Vector3(-hw, yMin, -hd),
                new Vector3(hw, yMin, -hd),
                new Vector3(hw, yMin, hd),
                new Vector3(-hw, yMin, hd),
                new Vector3(-hw, yMax, -hd),
                new Vector3(hw, yMax, -hd),
                new Vector3(hw, yMax, hd),
                new Vector3(-hw, yMax, hd)
            };

            int[] tris =
            {
                0, 1, 2, 0, 2, 3,
                4, 6, 5, 4, 7, 6,
                0, 4, 5, 0, 5, 1,
                1, 5, 6, 1, 6, 2,
                2, 6, 7, 2, 7, 3,
                3, 7, 4, 3, 4, 0
            };

            Mesh m = new Mesh { name = "FogZoneBoxPreview" };
            m.vertices = verts;
            m.triangles = tris;
            m.RecalculateNormals();
            return m;
        }
#endif
        #endregion
    }
}
