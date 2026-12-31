using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FogSimulation.Editor
{
    public static class FogWallBaker
    {
        #region Constants
        private const int MinResolution = 128;
        private const int MaxResolution = 2048;
        private const int TileSize = 16;
        private const int MaxHits = 128;
        private const float AreaMargin = 2f;
        private const float ProbeHalfHeight = 0.05f;
        private const float Far = 1e12f;
        private const float CliffAngle = 50f;
        private const float CliffReach = 1f;
        #endregion

        #region State
        private static readonly Collider[] s_Hits = new Collider[MaxHits];
        private static readonly RaycastHit[] s_RayHits = new RaycastHit[MaxHits];
        private static FogSimulationSettings _settings;
        private static ushort[] _relief;
        private static int _reliefWidth;
        private static int _reliefHeight;
        private static int _res;
        private static float _texel;
        private static Vector2 _min;
        private static Collider _touched;
        private static Terrain[] _terrains;
        private static int _queryMask;
        private static readonly Dictionary<Collider, bool> s_IsWall = new Dictionary<Collider, bool>();
        #endregion

        #region Api
        public static bool TryGetArea(FogSimulationSettings s, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            if (s.useZones)
            {
                for (int i = 0; i < FogZone.Active.Count; i++)
                {
                    FogZone zone = FogZone.Active[i];
                    if (zone == null || !zone.isActiveAndEnabled) continue;
                    Bounds b = zone.GetWorldBounds();
                    min = Vector2.Min(min, new Vector2(b.min.x, b.min.z));
                    max = Vector2.Max(max, new Vector2(b.max.x, b.max.z));
                }
                if (s.PaintJoinsZones && FogSimulationPass.TryGetPaintedArea(s, out Vector4 painted))
                {
                    min = Vector2.Min(min, new Vector2(painted.x, painted.y));
                    max = Vector2.Max(max, new Vector2(painted.z, painted.w));
                }
                if (min.x > max.x) return false;
                min -= Vector2.one * AreaMargin;
                max += Vector2.one * AreaMargin;
            }
            else if (s.enablePaintMask && s.paintMaskAsset != null)
            {
                min = s.paintWorldMin;
                max = s.paintWorldMax;
            }
            else
            {
                min = s.fogWorldMin;
                max = s.fogWorldMax;
            }

            Vector2 center = (min + max) * 0.5f;
            float half = Mathf.Max(max.x - min.x, max.y - min.y, 4f) * 0.5f;
            min = center - new Vector2(half, half);
            max = center + new Vector2(half, half);
            return true;
        }

        public static int ResolutionFor(FogSimulationSettings s, float size)
        {
            int res = Mathf.CeilToInt(size / Mathf.Max(s.wallDetail, 0.05f));
            return Mathf.Clamp((res + 3) / 4 * 4, MinResolution, MaxResolution);
        }

        public static bool CoversArea(FogSimulationSettings s)
        {
            if (s.wallMapAsset == null || !TryGetArea(s, out Vector2 min, out Vector2 max)) return false;
            const float slack = AreaMargin * 0.5f;
            return min.x >= s.wallWorldMin.x - slack && min.y >= s.wallWorldMin.y - slack
                && max.x <= s.wallWorldMax.x + slack && max.y <= s.wallWorldMax.y + slack;
        }

        public static bool Bake(FogSimulationFeature feature)
        {
            if (feature == null || !TryGetArea(feature.settings, out Vector2 min, out Vector2 max)) return false;

            _settings = feature.settings;
            _min = min;
            float size = max.x - min.x;
            _res = ResolutionFor(_settings, size);
            _texel = size / _res;
            _terrains = Terrain.activeTerrains;
            _queryMask = QueryMask(_settings);
            s_IsWall.Clear();
            LoadRelief();
            Physics.SyncTransforms();

            var heights = new float[_res * _res];
            bool finished;
            try
            {
                finished = Detect(heights);
                if (finished)
                {
                    EditorUtility.DisplayProgressBar("Fog Walls", "Building the collision map", 0.95f);
                    WriteAsset(feature, heights, min, max);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                _relief = null;
                _settings = null;
                _terrains = null;
                _touched = null;
                s_IsWall.Clear();
            }

            if (!finished) return false;
            FogSimulationPass.MarkWallMapDirty();
            FogWallOverlay.Invalidate();
            SceneView.RepaintAll();
            return true;
        }
        #endregion

        #region Floor
        public static float[] FloorAt(FogSimulationSettings s, Vector2[] points)
        {
            _settings = s;
            LoadRelief();
            var floors = new float[points.Length];
            for (int i = 0; i < points.Length; i++)
                floors[i] = FloorAt(points[i]);
            _relief = null;
            _settings = null;
            return floors;
        }

        private static float FloorAt(Vector2 p)
        {
            if (_settings.useZones)
            {
                for (int i = 0; i < FogZone.Active.Count; i++)
                {
                    FogZone zone = FogZone.Active[i];
                    if (zone == null || !zone.isActiveAndEnabled) continue;
                    Bounds b = zone.GetWorldBounds();
                    b.Expand(AreaMargin * 2f);
                    if (p.x < b.min.x || p.x > b.max.x || p.y < b.min.z || p.y > b.max.z) continue;
                    bool warped = _settings.ReliefActive && zone.followRelief;
                    return warped ? _settings.fogFloorY + zone.minHeight + ReliefShift(p.x, p.y) : zone.WorldMinY;
                }
            }
            return _settings.fogFloorY + (_settings.ReliefActive ? ReliefShift(p.x, p.y) : 0f);
        }
        #endregion

        #region Detection
        private static bool Detect(float[] heights)
        {
            int tiles = (_res + TileSize - 1) / TileSize;
            for (int tz = 0; tz < tiles; tz++)
            {
                if (EditorUtility.DisplayCancelableProgressBar("Fog Walls", "Looking for walls", tz / (float)tiles * 0.9f)) return false;
                for (int tx = 0; tx < tiles; tx++)
                    DetectTile(tx * TileSize, tz * TileSize, heights);
            }
            return true;
        }

        private static void DetectTile(int x0, int z0, float[] heights)
        {
            int x1 = Mathf.Min(x0 + TileSize, _res);
            int z1 = Mathf.Min(z0 + TileSize, _res);
            var tile = new Bounds(
                new Vector3(_min.x + (x0 + x1) * 0.5f * _texel, 0f, _min.y + (z0 + z1) * 0.5f * _texel),
                new Vector3((x1 - x0) * _texel, 0f, (z1 - z0) * _texel));

            if (!_settings.useZones)
            {
                DetectTileForFloor(x0, x1, z0, z1, tile, _settings.fogFloorY, _settings.ReliefActive, null, heights);
                return;
            }

            for (int i = 0; i < FogZone.Active.Count; i++)
            {
                FogZone zone = FogZone.Active[i];
                if (zone == null || !zone.isActiveAndEnabled) continue;
                Bounds b = zone.GetWorldBounds();
                b.Expand(AreaMargin * 2f);
                if (b.min.x > tile.max.x || b.max.x < tile.min.x || b.min.z > tile.max.z || b.max.z < tile.min.z) continue;

                bool warped = _settings.ReliefActive && zone.followRelief;
                float floor = warped ? _settings.fogFloorY + zone.minHeight : zone.WorldMinY;
                DetectTileForFloor(x0, x1, z0, z1, tile, floor, warped, zone, heights);
            }

            if (!_settings.PaintJoinsZones || !FogSimulationPass.TryGetPaintedArea(_settings, out Vector4 painted)) return;
            if (painted.x > tile.max.x || painted.z < tile.min.x || painted.y > tile.max.z || painted.w < tile.min.z) return;
            DetectTileForFloor(x0, x1, z0, z1, tile, _settings.fogFloorY, _settings.ReliefActive, null, heights);
        }

        private static void DetectTileForFloor(int x0, int x1, int z0, int z1, Bounds tile, float floor, bool warped, FogZone zone, float[] heights)
        {
            float low = floor;
            float high = floor;
            if (warped)
            {
                low += Mathf.Min(_settings.reliefMinY - _settings.fogFloorY, 0f);
                high += Mathf.Max(_settings.reliefMaxY - _settings.fogFloorY, 0f);
            }

            var center = new Vector3(tile.center.x, (low + high) * 0.5f + _settings.wallMinHeight, tile.center.z);
            var half = new Vector3(tile.extents.x, (high - low) * 0.5f + ProbeHalfHeight, tile.extents.z);
            bool checkTerrain = !warped && _terrains.Length > 0;
            bool checkColliders = Touches(center, half);
            if (!checkTerrain && !checkColliders) return;

            Bounds zoneBounds = zone != null ? zone.GetWorldBounds() : tile;
            zoneBounds.Expand(AreaMargin * 2f);
            var texelHalf = new Vector3(_texel * 0.5f, ProbeHalfHeight, _texel * 0.5f);
            for (int z = z0; z < z1; z++)
            {
                float wz = _min.y + (z + 0.5f) * _texel;
                if (zone != null && (wz < zoneBounds.min.z || wz > zoneBounds.max.z)) continue;
                for (int x = x0; x < x1; x++)
                {
                    float wx = _min.x + (x + 0.5f) * _texel;
                    if (zone != null && (wx < zoneBounds.min.x || wx > zoneBounds.max.x)) continue;

                    float ground = floor + (warped ? ReliefShift(wx, wz) : 0f);
                    var probe = new Vector3(wx, ground + _settings.wallMinHeight, wz);
                    float height = checkTerrain ? TerrainHeight(probe, ground) : 0f;
                    if (checkColliders && Touches(probe, texelHalf))
                        height = Mathf.Max(height, MeasureHeight(probe, ground));
                    if (height <= 0f) continue;

                    int index = z * _res + x;
                    heights[index] = Mathf.Max(heights[index], height);
                }
            }
        }

        private static bool Touches(Vector3 center, Vector3 half)
        {
            int count = Physics.OverlapBoxNonAlloc(center, half, s_Hits, Quaternion.identity, _queryMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!IsWall(s_Hits[i])) continue;
                _touched = s_Hits[i];
                return true;
            }
            return false;
        }

        private static float MeasureHeight(Vector3 probe, float ground)
        {
            const float limit = FogSimulationSettings.WallMapHeight;
            var origin = new Vector3(probe.x, ground + limit, probe.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, s_RayHits, limit, _queryMask, QueryTriggerInteraction.Ignore);
            float top = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                if (IsWall(s_RayHits[i].collider))
                    top = Mathf.Max(top, s_RayHits[i].point.y - ground);
            }
            if (top < _settings.wallMinHeight)
                top = _touched.bounds.max.y - ground;
            return Mathf.Clamp(top, _settings.wallMinHeight, limit);
        }

        private static float TerrainHeight(Vector3 probe, float ground)
        {
            for (int i = 0; i < _terrains.Length; i++)
            {
                Terrain terrain = _terrains[i];
                if (terrain.terrainData == null || !PassesFilter(terrain.gameObject)) continue;
                Vector3 position = terrain.GetPosition();
                Vector3 size = terrain.terrainData.size;
                if (probe.x < position.x || probe.z < position.z || probe.x > position.x + size.x || probe.z > position.z + size.z) continue;
                if (position.y + terrain.SampleHeight(probe) - ground <= _settings.wallMinHeight) continue;

                float u = (probe.x - position.x) / size.x;
                float v = (probe.z - position.z) / size.z;
                if (terrain.terrainData.GetSteepness(u, v) < CliffAngle) continue;
                return Mathf.Min(CliffTop(terrain, position.y, probe) - ground, FogSimulationSettings.WallMapHeight);
            }
            return 0f;
        }

        private static float CliffTop(Terrain terrain, float baseY, Vector3 probe)
        {
            float top = terrain.SampleHeight(probe);
            top = Mathf.Max(top, terrain.SampleHeight(probe + Vector3.right * CliffReach));
            top = Mathf.Max(top, terrain.SampleHeight(probe + Vector3.left * CliffReach));
            top = Mathf.Max(top, terrain.SampleHeight(probe + Vector3.forward * CliffReach));
            top = Mathf.Max(top, terrain.SampleHeight(probe + Vector3.back * CliffReach));
            return baseY + top;
        }

        private static int QueryMask(FogSimulationSettings s)
        {
            if (s.wallFilter == FogWallFilter.Layers) return s.wallMask;
            int ignored = LayerMask.NameToLayer(FogSetupActions.IgnoreLayer);
            return ignored >= 0 ? ~(1 << ignored) : ~0;
        }

        private static bool PassesFilter(GameObject go)
        {
            int layer = 1 << go.layer;
            if ((_queryMask & layer) == 0) return false;
            if (_settings.wallFilter == FogWallFilter.Layers) return true;
            if (_settings.wallFilter == FogWallFilter.LayersOrTags && (_settings.wallMask.value & layer) != 0) return true;
            if (_settings.wallTags == null) return false;
            for (int i = 0; i < _settings.wallTags.Length; i++)
            {
                string tag = _settings.wallTags[i];
                if (!string.IsNullOrEmpty(tag) && FogPaintTool.MatchesTagInHierarchy(go, tag)) return true;
            }
            return false;
        }

        private static bool IsWall(Collider col)
        {
            if (s_IsWall.TryGetValue(col, out bool known)) return known;
            bool wall = CheckWall(col);
            s_IsWall[col] = wall;
            return wall;
        }

        private static bool CheckWall(Collider col)
        {
            if (!PassesFilter(col.gameObject)) return false;
            if (col is TerrainCollider || col is CharacterController || col.CompareTag("Player")) return false;
            Rigidbody body = col.attachedRigidbody;
            if (body != null && !body.isKinematic) return false;
            if (col.GetComponentInParent<FogZone>() != null || col.GetComponentInParent<FogCollider>() != null) return false;
            if (col.GetComponentInParent<CharacterController>() != null) return false;
            return string.IsNullOrWhiteSpace(_settings.paintTargetTag)
                || !FogPaintTool.TagExists(_settings.paintTargetTag)
                || !FogPaintTool.MatchesTagInHierarchy(col.gameObject, _settings.paintTargetTag);
        }
        #endregion

        #region Relief
        private static void LoadRelief()
        {
            _relief = null;
            if (!_settings.ReliefActive || !_settings.reliefMapAsset.isReadable) return;
            _relief = _settings.reliefMapAsset.GetPixelData<ushort>(0).ToArray();
            _reliefWidth = _settings.reliefMapAsset.width;
            _reliefHeight = _settings.reliefMapAsset.height;
        }

        private static float ReliefShift(float x, float z)
        {
            if (_relief == null) return 0f;
            Vector2 size = Vector2.Max(_settings.reliefWorldMax - _settings.reliefWorldMin, new Vector2(1f, 1f));
            float u = (x - _settings.reliefWorldMin.x) / size.x;
            float v = (z - _settings.reliefWorldMin.y) / size.y;
            if (u <= 0f || u >= 1f || v <= 0f || v >= 1f) return 0f;

            float px = Mathf.Clamp(u * _reliefWidth - 0.5f, 0f, _reliefWidth - 1.001f);
            float pz = Mathf.Clamp(v * _reliefHeight - 0.5f, 0f, _reliefHeight - 1.001f);
            int ix = (int)px;
            int iz = (int)pz;
            int index = (iz * _reliefWidth + ix) * 2;
            if (_relief[index + 1] < 32768) return 0f;

            float fx = px - ix;
            float fz = pz - iz;
            int up = index + _reliefWidth * 2;
            float bottom = Mathf.Lerp(_relief[index], _relief[index + 2], fx);
            float top = Mathf.Lerp(_relief[up], _relief[up + 2], fx);
            return Mathf.Lerp(_settings.reliefMinY, _settings.reliefMaxY, Mathf.Lerp(bottom, top, fz) / 65535f) - _settings.fogFloorY;
        }
        #endregion

        #region DistanceField
        private static void DistanceTransform(float[] heights, bool toSolid, float[] distance, int[] nearest)
        {
            int n = _res;
            var f = new float[n];
            var d = new float[n];
            var source = new int[n];
            var v = new int[n];
            var z = new float[n + 1];
            var columnNearest = new int[n * n];

            for (int x = 0; x < n; x++)
            {
                for (int y = 0; y < n; y++)
                    f[y] = heights[y * n + x] > 0f == toSolid ? 0f : Far;
                Transform1D(f, d, source, v, z);
                for (int y = 0; y < n; y++)
                {
                    distance[y * n + x] = d[y];
                    columnNearest[y * n + x] = source[y];
                }
            }

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                    f[x] = distance[y * n + x];
                Transform1D(f, d, source, v, z);
                for (int x = 0; x < n; x++)
                {
                    distance[y * n + x] = Mathf.Sqrt(d[x]);
                    nearest[y * n + x] = columnNearest[y * n + source[x]] * n + source[x];
                }
            }
        }

        private static void Transform1D(float[] f, float[] d, int[] source, int[] v, float[] z)
        {
            int n = f.Length;
            int k = 0;
            v[0] = 0;
            z[0] = float.NegativeInfinity;
            z[1] = float.PositiveInfinity;
            for (int q = 1; q < n; q++)
            {
                float s = Intersection(f, q, v[k]);
                while (k > 0 && s <= z[k])
                {
                    k--;
                    s = Intersection(f, q, v[k]);
                }
                k++;
                v[k] = q;
                z[k] = s;
                z[k + 1] = float.PositiveInfinity;
            }

            k = 0;
            for (int q = 0; q < n; q++)
            {
                while (z[k + 1] < q) k++;
                float delta = q - v[k];
                d[q] = delta * delta + f[v[k]];
                source[q] = v[k];
            }
        }

        private static float Intersection(float[] f, int q, int p)
        {
            return (float)(((double)f[q] - f[p] + (double)q * q - (double)p * p) / (2.0 * (q - p)));
        }
        #endregion

        #region Output
        private static void WriteAsset(FogSimulationFeature feature, float[] heights, Vector2 min, Vector2 max)
        {
            int total = _res * _res;
            var outside = new float[total];
            var inside = new float[total];
            var nearestWall = new int[total];
            var unused = new int[total];
            DistanceTransform(heights, true, outside, nearestWall);
            DistanceTransform(heights, false, inside, unused);

            var signed = new float[total];
            int solidCount = 0;
            for (int i = 0; i < total; i++)
            {
                bool solid = heights[i] > 0f;
                if (solid) solidCount++;
                signed[i] = (solid ? 0.5f - inside[i] : outside[i] - 0.5f) * _texel;
            }

            const float range = FogSimulationSettings.WallMapRange;
            var data = new ushort[total * 2];
            for (int z = 0; z < _res; z++)
            {
                for (int x = 0; x < _res; x++)
                {
                    int i = z * _res + x;
                    float distance = Mathf.Clamp(Smooth(signed, x, z), -range, range);
                    float height = solidCount > 0 && outside[i] * _texel < range ? heights[nearestWall[i]] : 0f;
                    data[i * 2] = (ushort)Mathf.RoundToInt((distance / range * 0.5f + 0.5f) * 65535f);
                    data[i * 2 + 1] = (ushort)Mathf.RoundToInt(Mathf.Clamp01(height / FogSimulationSettings.WallMapHeight) * 65535f);
                }
            }

            FogSimulationSettings s = feature.settings;
            Texture2D tex = s.wallMapAsset;
            if (tex == null || tex.width != _res || tex.format != TextureFormat.RG32)
                tex = CreateAsset(tex);

            tex.SetPixelData(data, 0);
            tex.Apply(false, false);
            EditorUtility.SetDirty(tex);
            AssetDatabase.SaveAssetIfDirty(tex);

            s.wallMapAsset = tex;
            s.wallWorldMin = min;
            s.wallWorldMax = max;
            s.wallCoverage = solidCount / (float)total;
            EditorUtility.SetDirty(feature);
        }

        private static float Smooth(float[] signed, int x, int z)
        {
            float center = signed[z * _res + x];
            if (Mathf.Abs(center) > _texel * 4f || Mathf.Abs(center) > FogSimulationSettings.WallMapRange) return center;

            float sum = center * 2f;
            int left = Mathf.Max(x - 1, 0);
            int right = Mathf.Min(x + 1, _res - 1);
            int down = Mathf.Max(z - 1, 0);
            int up = Mathf.Min(z + 1, _res - 1);
            sum += signed[z * _res + left] + signed[z * _res + right] + signed[down * _res + x] + signed[up * _res + x];
            float smooth = sum / 6f;
            return center < 0f ? Mathf.Min(smooth, -_texel * 0.25f) : Mathf.Max(smooth, _texel * 0.05f);
        }

        private static Texture2D CreateAsset(Texture2D previous)
        {
            string path = previous != null ? AssetDatabase.GetAssetPath(previous) : string.Empty;
            if (string.IsNullOrEmpty(path))
            {
                EnsureFolder(FogPaintTool.PaintMasksFolder);
                path = AssetDatabase.GenerateUniqueAssetPath($"{FogPaintTool.PaintMasksFolder}/FogWallMap.asset");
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

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
        #endregion
    }
}
