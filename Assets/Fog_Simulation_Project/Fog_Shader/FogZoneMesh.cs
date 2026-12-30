using System.Collections.Generic;
using UnityEngine;

namespace FogSimulation
{
    public static class FogZoneMesh
    {
        #region Outline
        public static float SignedArea(List<Vector2> outline)
        {
            float area = 0f;
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = outline[i];
                Vector2 b = outline[(i + 1) % outline.Count];
                area += a.x * b.y - b.x * a.y;
            }
            return area * 0.5f;
        }

        public static bool IsConvex(List<Vector2> outline)
        {
            bool hasPositive = false;
            bool hasNegative = false;
            int n = outline.Count;
            for (int i = 0; i < n; i++)
            {
                float c = Cross(outline[i], outline[(i + 1) % n], outline[(i + 2) % n]);
                if (c > 1e-4f) hasPositive = true;
                else if (c < -1e-4f) hasNegative = true;
            }
            return !(hasPositive && hasNegative);
        }

        private static float Cross(Vector2 a, Vector2 b, Vector2 c)
        {
            return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        }
        #endregion

        #region Triangulation
        public static void Triangulate(List<Vector2> outline, List<int> result)
        {
            result.Clear();
            int n = outline.Count;
            if (n < 3) return;

            var remaining = new List<int>(n);
            bool ccw = SignedArea(outline) >= 0f;
            for (int i = 0; i < n; i++)
                remaining.Add(ccw ? i : n - 1 - i);

            int guard = n * n;
            while (remaining.Count > 3 && guard-- > 0)
            {
                bool clipped = false;
                for (int i = 0; i < remaining.Count; i++)
                {
                    int ia = remaining[(i + remaining.Count - 1) % remaining.Count];
                    int ib = remaining[i];
                    int ic = remaining[(i + 1) % remaining.Count];
                    if (Cross(outline[ia], outline[ib], outline[ic]) <= 1e-6f) continue;
                    if (ContainsAnyPoint(outline, remaining, ia, ib, ic)) continue;

                    result.Add(ia);
                    result.Add(ib);
                    result.Add(ic);
                    remaining.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) remaining.RemoveAt(0);
            }

            if (remaining.Count == 3)
            {
                result.Add(remaining[0]);
                result.Add(remaining[1]);
                result.Add(remaining[2]);
            }
        }

        private static bool ContainsAnyPoint(List<Vector2> outline, List<int> remaining, int ia, int ib, int ic)
        {
            Vector2 a = outline[ia];
            Vector2 b = outline[ib];
            Vector2 c = outline[ic];
            for (int i = 0; i < remaining.Count; i++)
            {
                int ip = remaining[i];
                if (ip == ia || ip == ib || ip == ic) continue;
                Vector2 p = outline[ip];
                if (Cross(a, b, p) >= 0f && Cross(b, c, p) >= 0f && Cross(c, a, p) >= 0f)
                    return true;
            }
            return false;
        }
        #endregion

        #region Prism
        public static Mesh BuildPrism(List<Vector2> outline, float yMin, float yMax, string meshName)
        {
            int n = outline.Count;
            bool ccw = SignedArea(outline) >= 0f;
            var capTris = new List<int>(n * 3);
            Triangulate(outline, capTris);

            var verts = new Vector3[n * 6];
            var tris = new int[capTris.Count * 2 + n * 6];
            for (int i = 0; i < n; i++)
            {
                Vector2 p = outline[ccw ? i : n - 1 - i];
                Vector2 q = outline[ccw ? (i + 1) % n : (2 * n - 2 - i) % n];
                verts[i] = new Vector3(outline[i].x, yMin, outline[i].y);
                verts[n + i] = new Vector3(outline[i].x, yMax, outline[i].y);

                int v = n * 2 + i * 4;
                verts[v] = new Vector3(p.x, yMin, p.y);
                verts[v + 1] = new Vector3(p.x, yMax, p.y);
                verts[v + 2] = new Vector3(q.x, yMax, q.y);
                verts[v + 3] = new Vector3(q.x, yMin, q.y);
            }

            int w = 0;
            for (int i = 0; i < capTris.Count; i += 3)
            {
                tris[w++] = capTris[i];
                tris[w++] = capTris[i + 1];
                tris[w++] = capTris[i + 2];
                tris[w++] = n + capTris[i];
                tris[w++] = n + capTris[i + 2];
                tris[w++] = n + capTris[i + 1];
            }

            for (int i = 0; i < n; i++)
            {
                int v = n * 2 + i * 4;
                tris[w++] = v;
                tris[w++] = v + 1;
                tris[w++] = v + 2;
                tris[w++] = v;
                tris[w++] = v + 2;
                tris[w++] = v + 3;
            }

            var mesh = new Mesh { name = meshName, hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public static void Release(Mesh mesh)
        {
            if (mesh == null) return;
            if (Application.isPlaying) Object.Destroy(mesh);
            else Object.DestroyImmediate(mesh);
        }
        #endregion
    }
}
