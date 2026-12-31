using System.IO;
using UnityEditor;
using UnityEngine;

namespace FogSimulation.Editor
{
    public static class FogReliefBaker
    {
        #region Constants
        private const float MetersPerTexel = 0.5f;
        private const int MinResolution = 128;
        private const int MaxResolution = 1024;
        private const int DilateIterations = 4;
        private const float Empty = float.NegativeInfinity;
        #endregion

        #region State
        private static float[] _heights;
        private static int _res;
        private static Vector2 _min;
        private static Vector2 _size;
        #endregion

        #region Api
        public static bool IsCurrent(FogSimulationSettings s)
        {
            return s.reliefMapAsset != null
                && s.reliefWorldMin == s.paintWorldMin
                && s.reliefWorldMax == s.paintWorldMax;
        }

        public static void BakeIfNeeded(FogSimulationFeature feature)
        {
            if (feature == null || FogPaintLayers.AnyMask(feature.settings) == null) return;
            if (feature.settings.useTerrainFog && !IsCurrent(feature.settings)) Bake(feature);
        }

        public static bool Bake(FogSimulationFeature feature)
        {
            if (feature == null || FogPaintLayers.AnyMask(feature.settings) == null) return false;

            FogSimulationSettings s = feature.settings;
            _min = s.paintWorldMin;
            _size = Vector2.Max(s.paintWorldMax - s.paintWorldMin, new Vector2(1f, 1f));
            _res = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(_size.x, _size.y) / MetersPerTexel), MinResolution, MaxResolution);
            _heights = new float[_res * _res];
            for (int i = 0; i < _heights.Length; i++)
                _heights[i] = Empty;

            try
            {
                SampleTerrains(s.paintTargetTag);
                SampleColliders(s.paintTargetTag);
                SampleMeshes(s.paintTargetTag);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            bool found = WriteAsset(feature);
            _heights = null;
            SceneView.RepaintAll();
            return found;
        }
        #endregion

        #region Sampling
        private static bool Accepts(GameObject go, string tag)
        {
            if (!go.activeInHierarchy) return false;
            if (!string.IsNullOrWhiteSpace(tag)) return FogPaintTool.MatchesTagInHierarchy(go, tag);
            return go.GetComponentInParent<Rigidbody>() == null && go.GetComponentInParent<CharacterController>() == null;
        }

        private static bool TexelRange(Bounds b, out int x0, out int x1, out int z0, out int z1)
        {
            x0 = Mathf.Max(Mathf.FloorToInt((b.min.x - _min.x) / _size.x * _res), 0);
            x1 = Mathf.Min(Mathf.CeilToInt((b.max.x - _min.x) / _size.x * _res), _res - 1);
            z0 = Mathf.Max(Mathf.FloorToInt((b.min.z - _min.y) / _size.y * _res), 0);
            z1 = Mathf.Min(Mathf.CeilToInt((b.max.z - _min.y) / _size.y * _res), _res - 1);
            return x0 <= x1 && z0 <= z1;
        }

        private static float WorldX(int x) => _min.x + (x + 0.5f) / _res * _size.x;
        private static float WorldZ(int z) => _min.y + (z + 0.5f) / _res * _size.y;

        private static void Raise(int x, int z, float y)
        {
            int i = z * _res + x;
            if (y > _heights[i]) _heights[i] = y;
        }

        private static void SampleTerrains(string tag)
        {
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                if (terrain.terrainData == null || !Accepts(terrain.gameObject, tag)) continue;

                Vector3 pos = terrain.GetPosition();
                Vector3 size = terrain.terrainData.size;
                if (!TexelRange(new Bounds(pos + size * 0.5f, size), out int x0, out int x1, out int z0, out int z1)) continue;

                for (int z = z0; z <= z1; z++)
                {
                    float v = (WorldZ(z) - pos.z) / size.z;
                    if (v < 0f || v > 1f) continue;
                    for (int x = x0; x <= x1; x++)
                    {
                        float u = (WorldX(x) - pos.x) / size.x;
                        if (u < 0f || u > 1f) continue;
                        Raise(x, z, pos.y + terrain.terrainData.GetInterpolatedHeight(u, v));
                    }
                }
            }
        }

        private static void SampleColliders(string tag)
        {
            Collider[] colliders = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (!col.enabled || col.isTrigger || col is TerrainCollider || !Accepts(col.gameObject, tag)) continue;

                Bounds b = col.bounds;
                if (!TexelRange(b, out int x0, out int x1, out int z0, out int z1)) continue;
                EditorUtility.DisplayProgressBar("Fog Relief", col.name, i / (float)colliders.Length);

                float top = b.max.y + 1f;
                float length = b.size.y + 2f;
                for (int z = z0; z <= z1; z++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        var ray = new Ray(new Vector3(WorldX(x), top, WorldZ(z)), Vector3.down);
                        if (col.Raycast(ray, out RaycastHit hit, length))
                            Raise(x, z, hit.point.y);
                    }
                }
            }
        }

        private static void SampleMeshes(string tag)
        {
            MeshFilter[] filters = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter filter = filters[i];
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || !mesh.isReadable || filter.TryGetComponent(out Collider _)) continue;
                if (!filter.TryGetComponent(out MeshRenderer renderer) || !renderer.enabled) continue;
                if (!Accepts(filter.gameObject, tag)) continue;
                if (string.IsNullOrWhiteSpace(tag) && !filter.gameObject.isStatic) continue;
                if (!TexelRange(renderer.bounds, out _, out _, out _, out _)) continue;

                Matrix4x4 toWorld = filter.transform.localToWorldMatrix;
                Vector3[] vertices = mesh.vertices;
                int[] triangles = mesh.triangles;
                for (int v = 0; v < vertices.Length; v++)
                    vertices[v] = toWorld.MultiplyPoint3x4(vertices[v]);
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                    RasterizeTriangle(vertices[triangles[t]], vertices[triangles[t + 1]], vertices[triangles[t + 2]]);
            }
        }

        private static void RasterizeTriangle(Vector3 a, Vector3 b, Vector3 c)
        {
            float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            if (Mathf.Abs(area) < 1e-8f) return;

            var bounds = new Bounds(a, Vector3.zero);
            bounds.Encapsulate(b);
            bounds.Encapsulate(c);
            if (!TexelRange(bounds, out int x0, out int x1, out int z0, out int z1)) return;

            float inv = 1f / area;
            for (int z = z0; z <= z1; z++)
            {
                float pz = WorldZ(z);
                for (int x = x0; x <= x1; x++)
                {
                    float px = WorldX(x);
                    float wb = ((px - a.x) * (c.z - a.z) - (c.x - a.x) * (pz - a.z)) * inv;
                    float wc = ((b.x - a.x) * (pz - a.z) - (px - a.x) * (b.z - a.z)) * inv;
                    if (wb < -1e-4f || wc < -1e-4f || wb + wc > 1.0001f) continue;
                    Raise(x, z, a.y + (b.y - a.y) * wb + (c.y - a.y) * wc);
                }
            }
        }
        #endregion

        #region Output
        private static bool WriteAsset(FogSimulationFeature feature)
        {
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            var valid = new bool[_heights.Length];
            for (int i = 0; i < _heights.Length; i++)
            {
                if (float.IsNegativeInfinity(_heights[i])) continue;
                valid[i] = true;
                minY = Mathf.Min(minY, _heights[i]);
                maxY = Mathf.Max(maxY, _heights[i]);
            }

            FogSimulationSettings s = feature.settings;
            bool found = minY <= maxY;
            if (!found)
            {
                minY = 0f;
                maxY = 0f;
            }

            for (int i = 0; i < DilateIterations; i++)
                Dilate();

            float inv = 1f / Mathf.Max(maxY - minY, 1e-4f);
            var data = new ushort[_heights.Length * 2];
            for (int i = 0; i < _heights.Length; i++)
            {
                float h = float.IsNegativeInfinity(_heights[i]) ? 0f : Mathf.Clamp01((_heights[i] - minY) * inv);
                data[i * 2] = (ushort)Mathf.RoundToInt(h * 65535f);
                int x = i % _res;
                int z = i / _res;
                bool border = x == 0 || z == 0 || x == _res - 1 || z == _res - 1;
                data[i * 2 + 1] = valid[i] && !border ? ushort.MaxValue : (ushort)0;
            }

            Texture2D tex = s.reliefMapAsset;
            if (tex == null || tex.width != _res || tex.format != TextureFormat.RG32)
                tex = CreateAsset(s, tex);

            tex.SetPixelData(data, 0);
            tex.Apply(false, false);
            EditorUtility.SetDirty(tex);
            AssetDatabase.SaveAssetIfDirty(tex);

            s.reliefMapAsset = tex;
            s.reliefWorldMin = s.paintWorldMin;
            s.reliefWorldMax = s.paintWorldMax;
            s.reliefMinY = minY;
            s.reliefMaxY = maxY;
            EditorUtility.SetDirty(feature);
            return found;
        }

        private static void Dilate()
        {
            var source = (float[])_heights.Clone();
            for (int z = 0; z < _res; z++)
            {
                for (int x = 0; x < _res; x++)
                {
                    int i = z * _res + x;
                    if (!float.IsNegativeInfinity(source[i])) continue;

                    float sum = 0f;
                    int count = 0;
                    for (int oz = -1; oz <= 1; oz++)
                    {
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int nx = x + ox;
                            int nz = z + oz;
                            if (nx < 0 || nz < 0 || nx >= _res || nz >= _res) continue;
                            float h = source[nz * _res + nx];
                            if (float.IsNegativeInfinity(h)) continue;
                            sum += h;
                            count++;
                        }
                    }
                    if (count > 0) _heights[i] = sum / count;
                }
            }
        }

        private static Texture2D CreateAsset(FogSimulationSettings s, Texture2D previous)
        {
            string path = previous != null ? AssetDatabase.GetAssetPath(previous) : string.Empty;
            if (string.IsNullOrEmpty(path))
            {
                Texture2D mask = FogPaintLayers.AnyMask(s);
                string maskPath = AssetDatabase.GetAssetPath(mask);
                string folder = string.IsNullOrEmpty(maskPath) ? FogPaintTool.PaintMasksFolder : Path.GetDirectoryName(maskPath).Replace('\\', '/');
                path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{mask.name}_Relief.asset");
            }

            var tex = new Texture2D(_res, _res, TextureFormat.RG32, false, true)
            {
                name = Path.GetFileNameWithoutExtension(path),
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            AssetDatabase.CreateAsset(tex, path);
            return tex;
        }
        #endregion
    }
}
