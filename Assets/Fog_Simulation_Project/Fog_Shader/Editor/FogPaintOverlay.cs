using UnityEngine;
using UnityEngine.Rendering;

namespace FogSimulation.Editor
{
    public static class FogPaintOverlay
    {
        #region State
        private const int Cells = 72;
        private const float Lift = 0.06f;
        private static Mesh _mesh;
        private static Material _material;
        private static readonly Vector3[] s_Verts = new Vector3[(Cells + 1) * (Cells + 1)];
        private static readonly Color32[] s_Colors = new Color32[(Cells + 1) * (Cells + 1)];
        private static readonly bool[] s_Valid = new bool[(Cells + 1) * (Cells + 1)];
        private static readonly RaycastHit[] s_Hits = new RaycastHit[32];
        private static Vector2 _origin;
        private static float _cell;
        private static bool _geometryDirty = true;
        private static bool _colorsDirty = true;
        #endregion

        #region Api
        public static void Invalidate()
        {
            _geometryDirty = true;
            _colorsDirty = true;
        }

        public static void InvalidateColors()
        {
            _colorsDirty = true;
        }

        public static void Release()
        {
            if (_mesh != null) Object.DestroyImmediate(_mesh);
            if (_material != null) Object.DestroyImmediate(_material);
            _mesh = null;
            _material = null;
            Invalidate();
        }

        public static void Draw(Vector3 center, float brushSize, FogSimulationSettings s, Color32[] pixels, int resolution)
        {
            EnsureResources();

            float span = Mathf.Max(brushSize * 5f, 30f);
            float cell = span / Cells;
            float snap = cell * 9f;
            Vector2 origin = new Vector2(
                Mathf.Round((center.x - span * 0.5f) / snap) * snap,
                Mathf.Round((center.z - span * 0.5f) / snap) * snap);

            if (_geometryDirty || origin != _origin || !Mathf.Approximately(cell, _cell))
            {
                _origin = origin;
                _cell = cell;
                RebuildGeometry(center.y, s.paintTargetTag);
                _geometryDirty = false;
                _colorsDirty = true;
            }

            if (_colorsDirty)
            {
                RebuildColors(s, pixels, resolution);
                _colorsDirty = false;
            }

            _material.SetPass(0);
            Graphics.DrawMeshNow(_mesh, Matrix4x4.identity);
        }
        #endregion

        #region Build
        private static void EnsureResources()
        {
            if (_material == null)
            {
                _material = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
                _material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                _material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                _material.SetInt("_Cull", (int)CullMode.Off);
                _material.SetInt("_ZWrite", 0);
                _material.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            }

            if (_mesh != null) return;

            _mesh = new Mesh { name = "FogPaintOverlay", hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();
            int row = Cells + 1;
            var tris = new int[Cells * Cells * 6];
            int w = 0;
            for (int z = 0; z < Cells; z++)
            {
                for (int x = 0; x < Cells; x++)
                {
                    int i = z * row + x;
                    tris[w++] = i;
                    tris[w++] = i + row;
                    tris[w++] = i + row + 1;
                    tris[w++] = i;
                    tris[w++] = i + row + 1;
                    tris[w++] = i + 1;
                }
            }
            _mesh.vertices = s_Verts;
            _mesh.triangles = tris;
            _geometryDirty = true;
        }

        private static void RebuildGeometry(float referenceY, string tag)
        {
            int row = Cells + 1;
            for (int z = 0; z < row; z++)
            {
                for (int x = 0; x < row; x++)
                {
                    int i = z * row + x;
                    float wx = _origin.x + x * _cell;
                    float wz = _origin.y + z * _cell;
                    s_Valid[i] = TryGroundHeight(wx, wz, referenceY, tag, out float y);
                    s_Verts[i] = new Vector3(wx, y + Lift, wz);
                }
            }
            _mesh.vertices = s_Verts;
            _mesh.RecalculateBounds();
        }

        private static bool TryGroundHeight(float x, float z, float referenceY, string tag, out float y)
        {
            y = referenceY;
            bool filter = !string.IsNullOrWhiteSpace(tag);
            int count = Physics.RaycastNonAlloc(new Vector3(x, referenceY + 500f, z), Vector3.down, s_Hits, 1000f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = s_Hits[i];
                if (h.distance >= best) continue;
                if (filter && !FogPaintTool.MatchesTagInHierarchy(h.collider.gameObject, tag)) continue;
                best = h.distance;
                y = h.point.y;
            }
            return best < float.MaxValue;
        }

        private static void RebuildColors(FogSimulationSettings s, Color32[] pixels, int resolution)
        {
            Vector2 range = Vector2.Max(s.paintWorldMax - s.paintWorldMin, new Vector2(1f, 1f));
            for (int i = 0; i < s_Verts.Length; i++)
            {
                float u = (s_Verts[i].x - s.paintWorldMin.x) / range.x;
                float v = (s_Verts[i].z - s.paintWorldMin.y) / range.y;
                if (!s_Valid[i] || u < 0f || u > 1f || v < 0f || v > 1f)
                {
                    s_Colors[i] = new Color32(0, 0, 0, 0);
                    continue;
                }
                byte value = SampleMask(pixels, resolution, u, v);
                s_Colors[i] = new Color32((byte)(255 - value), (byte)(70 + value * 0.6f), (byte)(60 + value * 0.76f), 95);
            }
            _mesh.colors32 = s_Colors;
        }

        private static byte SampleMask(Color32[] pixels, int resolution, float u, float v)
        {
            float px = Mathf.Clamp(u * resolution - 0.5f, 0f, resolution - 1f);
            float py = Mathf.Clamp(v * resolution - 0.5f, 0f, resolution - 1f);
            int x0 = (int)px;
            int y0 = (int)py;
            int x1 = Mathf.Min(x0 + 1, resolution - 1);
            int y1 = Mathf.Min(y0 + 1, resolution - 1);
            float bottom = Mathf.Lerp(pixels[y0 * resolution + x0].r, pixels[y0 * resolution + x1].r, px - x0);
            float top = Mathf.Lerp(pixels[y1 * resolution + x0].r, pixels[y1 * resolution + x1].r, px - x0);
            return (byte)Mathf.Lerp(bottom, top, py - y0);
        }
        #endregion
    }
}
