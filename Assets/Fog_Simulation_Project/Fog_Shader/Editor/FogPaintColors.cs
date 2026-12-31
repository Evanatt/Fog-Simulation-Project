using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FogSimulation.Editor
{
    [InitializeOnLoad]
    public static class FogPaintColors
    {
        #region Types
        private struct ZoneShape
        {
            public Vector2 center;
            public float cos;
            public float sin;
            public FogZoneShape shape;
            public Vector2 size;
            public Vector2[] points;
            public Rect bounds;
            public float ramp;
            public bool colored;
            public Vector3 color;
        }

        private struct LampSource
        {
            public Vector3 position;
            public Vector3 forward;
            public Vector3 color;
            public float intensity;
            public float range;
            public bool spot;
            public float outer;
            public float coneScale;
        }

        public struct LightSummary
        {
            public int baked;
            public int pending;
            public int moving;
            public int cookies;
        }
        #endregion

        #region State
        private const double WatchInterval = 0.3;
        public const string BakedLayerName = "Baked Lights";

        private static double s_NextWatch;
        private static double s_NextSummary;
        private static LightSummary s_Summary;
        private static bool IsLinear => QualitySettings.activeColorSpace == ColorSpace.Linear;
        #endregion

        #region Watch
        static FogPaintColors()
        {
            EditorApplication.update += Watch;
        }

        private static void Watch()
        {
            if (EditorApplication.timeSinceStartup < s_NextWatch) return;
            s_NextWatch = EditorApplication.timeSinceStartup + WatchInterval;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating || GUIUtility.hotControl != 0) return;

            FogSimulationFeature feature = FogSimulationFeature.Instance;
            if (feature == null || feature.settings == null || FogZone.Active.Count == 0) return;
            if (NeedsSync(feature.settings)) SyncZones(feature);
        }

        private static bool NeedsSync(FogSimulationSettings s)
        {
            List<FogPaintLayer> layers = s.PaintLayers;
            for (int i = 0; i < layers.Count; i++)
                if (layers[i].useZoneColors && layers[i].zoneHash != HashSources(s, layers[i])) return true;
            return false;
        }

        private static int HashSources(FogSimulationSettings s, FogPaintLayer layer)
        {
            int hash = 17;
            hash = hash * 31 + s.paintWorldMin.GetHashCode();
            hash = hash * 31 + s.paintWorldMax.GetHashCode();
            hash = hash * 31 + layer.zoneColorReach.GetHashCode();
            hash = hash * 31 + (layer.zoneColor != null ? 1 : 0);
            for (int i = 0; i < FogZone.Active.Count; i++)
                if (FogZone.Active[i] != null) hash = hash * 31 + KeyOf(FogZone.Active[i]);
            return hash;
        }

        private static int KeyOf(FogZone zone)
        {
            zone.GetYawCosSin(out float cos, out float sin);
            int hash = 17 + (int)zone.shape;
            hash = hash * 31 + zone.CenterXZ.x.GetHashCode();
            hash = hash * 31 + zone.CenterXZ.y.GetHashCode();
            hash = hash * 31 + cos.GetHashCode();
            hash = hash * 31 + sin.GetHashCode();
            hash = hash * 31 + zone.radius.GetHashCode();
            hash = hash * 31 + zone.width.GetHashCode();
            hash = hash * 31 + zone.depth.GetHashCode();
            hash = hash * 31 + zone.edgeSoftness.GetHashCode();
            hash = hash * 31 + (zone.useBoundsAsCollider ? 1 : 0);
            hash = hash * 31 + (zone.useCustomColor ? 1 : 0);
            hash = hash * 31 + zone.customColor.r.GetHashCode();
            hash = hash * 31 + zone.customColor.g.GetHashCode();
            hash = hash * 31 + zone.customColor.b.GetHashCode();
            for (int i = 0; zone.shape == FogZoneShape.Polygon && i < zone.polygonPoints.Count; i++)
            {
                hash = hash * 31 + zone.polygonPoints[i].x.GetHashCode();
                hash = hash * 31 + zone.polygonPoints[i].y.GetHashCode();
            }
            return hash;
        }
        #endregion

        #region ZoneColors
        public static void SetZoneColors(FogSimulationFeature feature, bool on)
        {
            FogPaintLayer layer = feature.settings.EnsureActiveLayer();
            layer.useZoneColors = on;
            layer.zoneHash = 0;
            if (on) SyncZones(feature);
            FogPaintLayers.MarkChanged(feature);
        }

        public static bool HasColoredZone()
        {
            for (int i = 0; i < FogZone.Active.Count; i++)
                if (FogZone.Active[i] != null && FogZone.Active[i].useCustomColor) return true;
            return false;
        }

        private static void SyncZones(FogSimulationFeature feature)
        {
            FogSimulationSettings s = feature.settings;
            List<FogZone> zones = FogZoneActions.FindAll();
            if (zones.Count == 0) return;

            bool changed = false;
            for (int i = 0; i < s.PaintLayers.Count; i++)
            {
                FogPaintLayer layer = s.PaintLayers[i];
                if (!layer.useZoneColors || layer.zoneHash == HashSources(s, layer)) continue;
                changed |= SyncLayer(s, layer, zones);
                layer.zoneHash = HashSources(s, layer);
                EditorUtility.SetDirty(feature);
            }
            if (changed) FogPaintLayers.MarkChanged(feature);
        }

        private static bool SyncLayer(FogSimulationSettings s, FogPaintLayer layer, List<FogZone> zones)
        {
            var shapes = new List<ZoneShape>();
            var keys = new List<int>();
            foreach (FogZone zone in zones)
            {
                int key = KeyOf(zone);
                bool kept = layer.zoneKeys != null && System.Array.IndexOf(layer.zoneKeys, key) >= 0;
                if (!zone.isActiveAndEnabled && !kept) continue;
                shapes.Add(ShapeOf(zone));
                if (zone.useCustomColor) keys.Add(key);
            }

            if (keys.Count == 0 && layer.zoneColor == null) return false;
            if (layer.zoneColor == null)
            {
                int size = layer.color != null ? layer.color.width : layer.mask != null ? layer.mask.width : s.paintResolution;
                layer.zoneColor = FogPaintTool.CreatePaintColorAsset(s, size, "FogZoneColor");
            }

            Texture2D tex = layer.zoneColor;
            int w = tex.width;
            int h = tex.height;
            var pixels = new Color32[w * h];
            Vector2 size2 = PaintSize(s);
            float reach = Mathf.Max(layer.zoneColorReach, 0.05f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Vector4 tint = ZoneTintAt(shapes, WorldAt(s, size2, x, y, w, h), reach);
                    if (tint.w > 0.002f) pixels[y * w + x] = ToPixel(tint);
                }
            }

            layer.zoneKeys = keys.ToArray();
            if (SamePixels(tex.GetPixels32(), pixels)) return false;
            FogPaintTool.Upload(tex, pixels);
            FogPaintTool.SaveTexture(tex);
            FogPaintTool.ForgetColorCache();
            return true;
        }

        private static bool SamePixels(Color32[] a, Color32[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i].r != b[i].r || a[i].g != b[i].g || a[i].b != b[i].b || a[i].a != b[i].a) return false;
            return true;
        }

        private static ZoneShape ShapeOf(FogZone zone)
        {
            zone.GetYawCosSin(out float cos, out float sin);
            Bounds bounds = zone.GetWorldBounds();
            Color color = ToWorking(zone.customColor);
            float peak = Mathf.Max(color.maxColorComponent, 1f);
            return new ZoneShape
            {
                center = zone.CenterXZ,
                cos = cos,
                sin = sin,
                shape = zone.shape,
                size = zone.shape == FogZoneShape.Cylinder ? new Vector2(Mathf.Max(zone.radius, 0.5f), 0f)
                    : new Vector2(Mathf.Max(zone.width, 0.5f), Mathf.Max(zone.depth, 0.5f)) * 0.5f,
                points = zone.polygonPoints.ToArray(),
                bounds = Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z),
                ramp = zone.useBoundsAsCollider ? 0.02f : Mathf.Max(zone.Inradius * Mathf.Clamp(zone.edgeSoftness, 0.04f, 1f), 0.02f),
                colored = zone.useCustomColor,
                color = new Vector3(color.r, color.g, color.b) / peak
            };
        }

        private static Vector4 ZoneTintAt(List<ZoneShape> zones, Vector2 world, float reach)
        {
            Vector3 sum = Vector3.zero;
            float colored = 0f;
            float total = 0f;
            float cover = 0f;
            for (int i = 0; i < zones.Count; i++)
            {
                ZoneShape zone = zones[i];
                if (world.x < zone.bounds.xMin - reach || world.x > zone.bounds.xMax + reach
                    || world.y < zone.bounds.yMin - reach || world.y > zone.bounds.yMax + reach) continue;

                float distance = DistanceTo(zone, world);
                float weight = Falloff(-zone.ramp, reach, distance);
                total += weight;
                if (!zone.colored) continue;
                sum += zone.color * weight;
                colored += weight;
                cover = Mathf.Max(cover, Falloff(0f, reach, distance));
            }
            if (colored < 1e-5f) return Vector4.zero;
            Vector3 color = sum / colored;
            return new Vector4(color.x, color.y, color.z, cover * colored / total);
        }

        private static float Falloff(float from, float to, float value)
        {
            float t = Mathf.InverseLerp(from, to, value);
            return 1f - t * t * (3f - 2f * t);
        }

        private static float DistanceTo(in ZoneShape zone, Vector2 world)
        {
            Vector2 d = world - zone.center;
            var p = new Vector2(d.x * zone.cos - d.y * zone.sin, d.x * zone.sin + d.y * zone.cos);
            if (zone.shape == FogZoneShape.Cylinder) return p.magnitude - zone.size.x;
            if (zone.shape != FogZoneShape.Polygon)
            {
                var q = new Vector2(Mathf.Abs(p.x) - zone.size.x, Mathf.Abs(p.y) - zone.size.y);
                return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f);
            }

            float nearest = float.MaxValue;
            float sign = 1f;
            for (int i = 0; i < zone.points.Length; i++)
            {
                Vector2 a = zone.points[i];
                Vector2 b = zone.points[(i + 1) % zone.points.Length];
                Vector2 e = b - a;
                Vector2 v = p - a;
                Vector2 q = v - e * Mathf.Clamp01(Vector2.Dot(v, e) / Mathf.Max(e.sqrMagnitude, 1e-6f));
                nearest = Mathf.Min(nearest, q.sqrMagnitude);
                bool above = p.y >= a.y;
                bool below = p.y < b.y;
                bool left = e.x * v.y > e.y * v.x;
                if ((above && below && left) || (!above && !below && !left)) sign = -sign;
            }
            return sign * Mathf.Sqrt(nearest);
        }
        #endregion

        #region Sampling
        public static Color PickAt(FogSimulationSettings s, Vector3 world)
        {
            List<ZoneShape> zones = s.useZones ? ActiveZones() : new List<ZoneShape>();
            int layers = s.enablePaintMask ? s.PaintLayers.Count : 0;
            Vector3 c = ColorAt(s, zones, new Vector2(world.x, world.z), layers);
            Color picked = ToStored(c);
            return new Color(Mathf.Clamp01(picked.r), Mathf.Clamp01(picked.g), Mathf.Clamp01(picked.b), 1f);
        }

        private static List<ZoneShape> ActiveZones()
        {
            var zones = new List<ZoneShape>();
            for (int i = 0; i < FogZone.Active.Count; i++)
                if (FogZone.Active[i] != null) zones.Add(ShapeOf(FogZone.Active[i]));
            return zones;
        }

        private static Vector3 ColorAt(FogSimulationSettings s, List<ZoneShape> zones, Vector2 world, int layerCount)
        {
            Color fog = ToWorking(s.fogColor);
            var color = new Vector3(fog.r, fog.g, fog.b);
            Vector4 tint = ZoneTintAt(zones, world, Mathf.Max(s.zoneBlendDistance, 0.05f));
            color = Vector3.Lerp(color, tint, tint.w);

            Vector2 size = PaintSize(s);
            float u = (world.x - s.paintWorldMin.x) / size.x;
            float v = (world.y - s.paintWorldMin.y) / size.y;
            if (u < 0f || u > 1f || v < 0f || v > 1f) return color;
            for (int i = 0; i < layerCount; i++)
            {
                FogPaintLayer layer = s.PaintLayers[i];
                if (layer.AddsZoneColor) color = Over(color, layer.zoneColor, u, v, layer.strength);
                if (layer.AddsColor) color = Over(color, layer.color, u, v, layer.strength);
            }
            return color;
        }

        private static Vector3 Over(Vector3 below, Texture2D tex, float u, float v, float strength)
        {
            if (!tex.isReadable) return below;
            Color top = tex.GetPixel(Mathf.Min((int)(u * tex.width), tex.width - 1), Mathf.Min((int)(v * tex.height), tex.height - 1));
            Color color = ToWorking(top);
            return Vector3.Lerp(below, new Vector3(color.r, color.g, color.b), top.a * strength);
        }

        private static Vector2 PaintSize(FogSimulationSettings s)
        {
            return Vector2.Max(s.paintWorldMax - s.paintWorldMin, new Vector2(1f, 1f));
        }

        private static Vector2 WorldAt(FogSimulationSettings s, Vector2 size, int x, int y, int w, int h)
        {
            return new Vector2(s.paintWorldMin.x + (x + 0.5f) / w * size.x, s.paintWorldMin.y + (y + 0.5f) / h * size.y);
        }

        private static Color ToWorking(Color c) => IsLinear ? c.linear : c;

        private static Color ToStored(Vector3 c)
        {
            var color = new Color(c.x, c.y, c.z, 1f);
            return IsLinear ? color.gamma : color;
        }

        private static Color32 ToPixel(Vector4 tint)
        {
            Color color = ToStored(tint);
            color.a = tint.w;
            return color;
        }
        #endregion

        #region LightBake
        public static FogPaintLayer FindBakedLayer(FogSimulationSettings s)
        {
            for (int i = 0; i < s.PaintLayers.Count; i++)
                if (s.PaintLayers[i].fromLights) return s.PaintLayers[i];
            return null;
        }

        public static LightSummary Summarize(FogSimulationSettings s)
        {
            if (EditorApplication.timeSinceStartup < s_NextSummary || Event.current.type != EventType.Layout) return s_Summary;
            s_NextSummary = EditorApplication.timeSinceStartup + 1.0;
            s_Summary = default;
            FogPaintLayer baked = FindBakedLayer(s);
            foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (!IsSource(light)) continue;
                if (light.cookie != null) s_Summary.cookies++;
                else if (baked != null && baked.HasBaked(light.transform.position, light.range)) s_Summary.baked++;
                else if (IsStatic(light)) s_Summary.pending++;
                else s_Summary.moving++;
            }
            return s_Summary;
        }

        private static bool IsSource(Light light)
        {
            return light.isActiveAndEnabled && light.intensity > 0.001f && (light.type == LightType.Point || light.type == LightType.Spot);
        }

        private static bool IsStatic(Light light)
        {
            return GameObjectUtility.GetStaticEditorFlags(light.gameObject) != 0;
        }

        public static void SelectMovingLights()
        {
            var found = new List<Object>();
            foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (IsSource(light) && light.cookie == null && !IsStatic(light)) found.Add(light.gameObject);
            Selection.objects = found.ToArray();
        }

        public static void BakeLights(FogSimulationFeature feature)
        {
            FogSimulationSettings s = feature.settings;
            var lamps = new List<LampSource>();
            foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (IsSource(light) && light.cookie == null && IsStatic(light)) lamps.Add(LampOf(light));
            if (lamps.Count == 0)
            {
                EditorUtility.DisplayDialog("Fog Simulation", "This scene has no Point or Spot light that can be baked. Select the lights that never move and turn on Static at the top of the Inspector.", "OK");
                return;
            }

            FogPaintLayer layer = FindBakedLayer(s);
            if (layer == null && s.PaintLayers.Count >= FogPaintLayer.MaxLayers)
            {
                EditorUtility.DisplayDialog("Fog Simulation", $"There are already {FogPaintLayer.MaxLayers} paint layers. Remove one to bake the lights.", "OK");
                return;
            }

            Undo.RecordObject(feature, "Bake Light Colors");
            if (layer == null)
            {
                s.EnsureActiveLayer();
                layer = new FogPaintLayer { name = BakedLayerName, fromLights = true };
                s.PaintLayers.Add(layer);
            }
            if (layer.color == null) layer.color = FogPaintTool.CreatePaintColorAsset(s, s.paintResolution, "FogBakedLights");

            Undo.RegisterCompleteObjectUndo(layer.color, "Bake Light Colors");
            int below = s.PaintLayers.IndexOf(layer);
            Color32[] pixels = RenderLights(s, lamps, layer.color.width, layer.color.height, below);
            FogPaintTool.Upload(layer.color, pixels);
            FogPaintTool.SaveTexture(layer.color);
            FogPaintTool.ForgetColorCache();

            layer.enabled = true;
            layer.bakedLights = new Vector4[lamps.Count];
            for (int i = 0; i < lamps.Count; i++)
                layer.bakedLights[i] = new Vector4(lamps[i].position.x, lamps[i].position.y, lamps[i].position.z, lamps[i].range);
            s_NextSummary = 0.0;
            FogPaintLayers.MarkChanged(feature);
        }

        public static void RemoveBakedLights(FogSimulationFeature feature)
        {
            FogSimulationSettings s = feature.settings;
            FogPaintLayer layer = FindBakedLayer(s);
            if (layer == null) return;
            Undo.RecordObject(feature, "Remove Baked Light Colors");
            int index = s.PaintLayers.IndexOf(layer);
            s.PaintLayers.RemoveAt(index);
            if (s.activePaintLayer >= index) s.activePaintLayer = Mathf.Max(s.activePaintLayer - 1, 0);
            s_NextSummary = 0.0;
            FogPaintLayers.MarkChanged(feature);
        }

        private static LampSource LampOf(Light light)
        {
            Color color = light.color.linear;
            if (light.useColorTemperature && UnityEngine.Rendering.GraphicsSettings.lightsUseColorTemperature)
                color *= Mathf.CorrelatedColorTemperatureToRGB(light.colorTemperature);
            float peak = Mathf.Max(color.maxColorComponent, 1e-4f);
            float outer = Mathf.Cos(light.spotAngle * 0.5f * Mathf.Deg2Rad);
            float inner = Mathf.Cos(light.innerSpotAngle * 0.5f * Mathf.Deg2Rad);
            return new LampSource
            {
                position = light.transform.position,
                forward = light.transform.forward,
                color = new Vector3(color.r, color.g, color.b) / peak,
                intensity = light.intensity * peak,
                range = light.range,
                spot = light.type == LightType.Spot,
                outer = outer,
                coneScale = 1f / Mathf.Max(inner - outer, 0.001f)
            };
        }

        private static Color32[] RenderLights(FogSimulationSettings s, List<LampSource> lamps, int w, int h, int below)
        {
            var pixels = new Color32[w * h];
            Vector2 size = PaintSize(s);
            List<ZoneShape> zones = s.useZones ? ActiveZones() : new List<ZoneShape>();
            float strength = Mathf.Max(s.bakedLightStrength, 0.1f);
            try
            {
                for (int y = 0; y < h; y++)
                {
                    if ((y & 63) == 0) EditorUtility.DisplayProgressBar("Fog Simulation", "Baking light colors", y / (float)h);
                    for (int x = 0; x < w; x++)
                    {
                        Vector2 world = WorldAt(s, size, x, y, w, h);
                        if (!InReach(lamps, world)) continue;
                        Vector3 lit = LightAt(lamps, FogPointAt(s, world));
                        float level = Mathf.Max(lit.x, Mathf.Max(lit.y, lit.z));
                        float amount = 0.9f * level * strength / (level * strength + 0.8f);
                        if (amount < 0.004f) continue;

                        Vector3 fog = ColorAt(s, zones, world, below);
                        Vector3 hue = lit / level;
                        float peak = Mathf.Max(fog.x, Mathf.Max(fog.y, fog.z));
                        Vector3 color = hue * Mathf.Min(Luminance(fog) / Mathf.Max(Luminance(hue), 1e-3f), peak * 1.35f);
                        pixels[y * w + x] = ToPixel(new Vector4(color.x, color.y, color.z, amount));
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            return pixels;
        }

        private static float Luminance(Vector3 c) => c.x * 0.2126f + c.y * 0.7152f + c.z * 0.0722f;

        private static bool InReach(List<LampSource> lamps, Vector2 world)
        {
            for (int i = 0; i < lamps.Count; i++)
            {
                float x = lamps[i].position.x - world.x;
                float z = lamps[i].position.z - world.y;
                if (x * x + z * z < lamps[i].range * lamps[i].range) return true;
            }
            return false;
        }

        private static Vector3 FogPointAt(FogSimulationSettings s, Vector2 world)
        {
            float ground = s.fogFloorY;
            float height = Mathf.Max(s.fogHeight, 0.05f);
            bool warped = s.ReliefActive;
            for (int i = 0; s.useZones && i < FogZone.Active.Count; i++)
            {
                FogZone zone = FogZone.Active[i];
                if (zone == null || !zone.ContainsXZ(world)) continue;
                warped = s.ReliefActive && zone.followRelief;
                ground = warped ? s.fogFloorY + zone.minHeight : zone.WorldMinY;
                height = zone.Height;
                break;
            }
            if (warped) ground += FogSimulationPass.ReliefShift(s, world.x, world.y);
            return new Vector3(world.x, ground + Mathf.Min(height * 0.4f, 1f), world.y);
        }

        private static Vector3 LightAt(List<LampSource> lamps, Vector3 point)
        {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < lamps.Count; i++)
            {
                LampSource lamp = lamps[i];
                Vector3 toLight = lamp.position - point;
                float distSq = Mathf.Max(toLight.sqrMagnitude, 0.01f);
                float ratio = distSq / Mathf.Max(lamp.range * lamp.range, 0.0001f);
                float window = Mathf.Clamp01(1f - ratio * ratio);
                float level = lamp.intensity * window * window / distSq;
                if (lamp.spot)
                {
                    float angle = Mathf.Clamp01((Vector3.Dot(-toLight / Mathf.Sqrt(distSq), lamp.forward) - lamp.outer) * lamp.coneScale);
                    level *= angle * angle;
                }
                sum += lamp.color * level;
            }
            return sum;
        }
        #endregion
    }
}
