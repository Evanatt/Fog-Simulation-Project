using System.IO;
using UnityEditor;
using UnityEngine;

namespace FogSimulation.Editor
{
    public static class FogPaintTool
    {
        #region Constants
        public const string PaintMasksFolder = "Assets/Fog_Simulation_Project/Fog_Shader/PaintMasks";
        #endregion

        #region State
        public static bool Enabled { get; private set; }
        public static FogPaintMode Mode = FogPaintMode.Add;
        public static float BrushSizeMeters = 6.0f;
        public static float BrushOpacity = 0.7f;
        public static float BrushHardness = 0.35f;
        public static FogSimulationFeature TargetFeature;

        private static bool _isPainting;
        private static bool _hooked;
        private static Vector2 _lastPaintUV;
        private static bool _hasLastPaintUV;
        private static Color32[] _pixelCache;
        private static Texture2D _cachedTex;
        private static float[] _smoothBuffer;
        private static readonly RaycastHit[] s_HitBuffer = new RaycastHit[32];
        #endregion

        #region Lifecycle
        public static void SetEnabled(bool enabled, FogSimulationFeature feature)
        {
            TargetFeature = feature;
            Enabled = enabled;

            if (enabled && !_hooked)
            {
                SceneView.duringSceneGui += OnSceneGUI;
                _hooked = true;
            }
            else if (!enabled && _hooked)
            {
                SceneView.duringSceneGui -= OnSceneGUI;
                _hooked = false;
                _isPainting = false;
                _hasLastPaintUV = false;
            }

            SceneView.RepaintAll();
        }

        public static void EnsureUnhooked()
        {
            if (_hooked)
            {
                SceneView.duringSceneGui -= OnSceneGUI;
                _hooked = false;
            }
            Enabled = false;
            _isPainting = false;
            _hasLastPaintUV = false;
        }
        #endregion

        #region SceneGui
        private static void OnSceneGUI(SceneView sceneView)
        {
            if (!Enabled || TargetFeature == null || TargetFeature.settings == null)
                return;

            var s = TargetFeature.settings;
            Event e = Event.current;
            int controlId = GUIUtility.GetControlID(FocusType.Passive);

            if (e.type == EventType.Layout && !e.alt)
                HandleUtility.AddDefaultControl(controlId);

            bool hasHit = TryPickSurface(e.mousePosition, s.paintTargetTag, out RaycastHit hit);

            if (hasHit)
            {
                DrawBrushGizmo(hit.point, hit.normal);

                if (!e.alt && e.button == 0)
                {
                    if (e.type == EventType.MouseDown)
                    {
                        if (s.paintMaskAsset == null)
                        {
                            s.paintMaskAsset = CreatePaintMaskAsset(s, Mathf.Clamp(s.paintResolution, 128, 1024), "FogPaintMask");
                            EditorUtility.SetDirty(TargetFeature);
                        }

                        if (s.paintMaskAsset != null)
                        {
                            _isPainting = true;
                            _hasLastPaintUV = false;
                            EnsurePixelCache(s.paintMaskAsset);
                            Undo.RegisterCompleteObjectUndo(s.paintMaskAsset, "Paint Fog Density");
                            ApplyStrokeAt(s, hit.point);
                            e.Use();
                        }
                    }
                    else if (e.type == EventType.MouseDrag && _isPainting)
                    {
                        ApplyStrokeAt(s, hit.point);
                        e.Use();
                    }
                }

                if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag)
                    sceneView.Repaint();
            }

            if ((e.type == EventType.MouseUp || e.type == EventType.Ignore) && _isPainting)
            {
                _isPainting = false;
                _hasLastPaintUV = false;
                if (s.paintMaskAsset != null)
                {
                    EditorUtility.SetDirty(s.paintMaskAsset);
                    AssetDatabase.SaveAssets();
                }
                e.Use();
            }
        }

        private static bool TryPickSurface(Vector2 mousePos, string targetTag, out RaycastHit bestHit)
        {
            bestHit = default;
            bool filterByTag = !string.IsNullOrWhiteSpace(targetTag);
            bool tagValid = !filterByTag || TagExists(targetTag);
            if (filterByTag && !tagValid)
                return false;

            GameObject picked = HandleUtility.PickGameObject(mousePos, false);
            Ray ray = HandleUtility.GUIPointToWorldRay(mousePos);

            int hitCount = Physics.RaycastNonAlloc(ray, s_HitBuffer, 2000f, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;

            if (picked != null && (!filterByTag || MatchesTagInHierarchy(picked, targetTag)))
            {
                for (int i = 0; i < hitCount; i++)
                {
                    RaycastHit h = s_HitBuffer[i];
                    if (h.collider == null) continue;
                    GameObject hitGo = h.collider.gameObject;
                    if (hitGo == picked || hitGo.transform.IsChildOf(picked.transform) || picked.transform.IsChildOf(hitGo.transform))
                    {
                        if (h.distance < bestDist)
                        {
                            bestDist = h.distance;
                            bestHit = h;
                            found = true;
                        }
                    }
                }
                if (found) return true;
            }

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = s_HitBuffer[i];
                if (h.collider == null) continue;
                if (filterByTag && !MatchesTagInHierarchy(h.collider.gameObject, targetTag)) continue;
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestHit = h;
                    found = true;
                }
            }

            return found;
        }

        private static bool MatchesTagInHierarchy(GameObject go, string targetTag)
        {
            Transform t = go.transform;
            while (t != null)
            {
                if (string.Equals(t.gameObject.tag, targetTag, System.StringComparison.Ordinal))
                    return true;
                t = t.parent;
            }
            return false;
        }

        private static void DrawBrushGizmo(Vector3 point, Vector3 normal)
        {
            Color col = Mode == FogPaintMode.Add
                ? new Color(0.2f, 0.85f, 1f, 0.9f)
                : Mode == FogPaintMode.Erase
                    ? new Color(1f, 0.35f, 0.25f, 0.9f)
                    : new Color(1f, 0.85f, 0.2f, 0.9f);

            Handles.color = col;
            Handles.DrawWireDisc(point, normal, BrushSizeMeters);

            Color innerCol = col;
            innerCol.a = 0.45f;
            Handles.color = innerCol;
            Handles.DrawWireDisc(point, normal, BrushSizeMeters * Mathf.Clamp01(BrushHardness));
            Handles.DrawSolidDisc(point, normal, Mathf.Max(BrushSizeMeters * 0.04f, 0.05f));
        }
        #endregion

        #region BrushApplication
        private static void EnsurePixelCache(Texture2D tex)
        {
            int expected = tex.width * tex.height;
            if (_cachedTex != tex || _pixelCache == null || _pixelCache.Length != expected)
            {
                _cachedTex = tex;
                _pixelCache = tex.GetPixels32();
                _smoothBuffer = new float[expected];
            }
        }

        private static void ApplyStrokeAt(FogSimulationSettings s, Vector3 worldPos)
        {
            Texture2D tex = s.paintMaskAsset;
            if (tex == null) return;

            EnsurePixelCache(tex);

            Vector2 range = Vector2.Max(s.paintWorldMax - s.paintWorldMin, new Vector2(1f, 1f));
            Vector2 uv = new Vector2(
                (worldPos.x - s.paintWorldMin.x) / range.x,
                (worldPos.z - s.paintWorldMin.y) / range.y);

            if (_hasLastPaintUV)
            {
                float stepDist = Vector2.Distance(_lastPaintUV, uv);
                float maxStep = Mathf.Max((BrushSizeMeters / range.x) * 0.25f, 0.002f);
                int steps = Mathf.Clamp(Mathf.CeilToInt(stepDist / maxStep), 1, 16);
                for (int i = 1; i <= steps; i++)
                {
                    Vector2 sampleUV = Vector2.Lerp(_lastPaintUV, uv, i / (float)steps);
                    ApplyDab(tex, sampleUV, BrushSizeMeters / range.x, BrushSizeMeters / range.y);
                }
            }
            else
            {
                ApplyDab(tex, uv, BrushSizeMeters / range.x, BrushSizeMeters / range.y);
            }

            _lastPaintUV = uv;
            _hasLastPaintUV = true;

            tex.SetPixels32(_pixelCache);
            tex.Apply(false, false);
            FogSimulationPass.MarkPaintMaskDirty();
        }

        private static void ApplyDab(Texture2D tex, Vector2 centerUV, float radiusU, float radiusV)
        {
            int w = tex.width;
            int h = tex.height;

            int minX = Mathf.Clamp(Mathf.FloorToInt((centerUV.x - radiusU) * w), 0, w - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt((centerUV.x + radiusU) * w), 0, w - 1);
            int minY = Mathf.Clamp(Mathf.FloorToInt((centerUV.y - radiusV) * h), 0, h - 1);
            int maxY = Mathf.Clamp(Mathf.CeilToInt((centerUV.y + radiusV) * h), 0, h - 1);

            if (Mode == FogPaintMode.Smooth)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        float sum = 0f;
                        int count = 0;
                        for (int oy = -1; oy <= 1; oy++)
                        {
                            int sy = Mathf.Clamp(y + oy, 0, h - 1);
                            for (int ox = -1; ox <= 1; ox++)
                            {
                                int sx = Mathf.Clamp(x + ox, 0, w - 1);
                                sum += _pixelCache[sy * w + sx].r / 255f;
                                count++;
                            }
                        }
                        _smoothBuffer[y * w + x] = sum / count;
                    }
                }
            }

            float hardStart = Mathf.Clamp(BrushHardness, 0f, 0.99f);
            float invRadU = 1f / Mathf.Max(radiusU, 1e-4f);
            float invRadV = 1f / Mathf.Max(radiusV, 1e-4f);
            float opacity = Mathf.Clamp01(BrushOpacity);

            for (int y = minY; y <= maxY; y++)
            {
                float v = (y + 0.5f) / h;
                float dv = (v - centerUV.y) * invRadV;
                for (int x = minX; x <= maxX; x++)
                {
                    float u = (x + 0.5f) / w;
                    float du = (u - centerUV.x) * invRadU;
                    float d = Mathf.Sqrt(du * du + dv * dv);
                    if (d > 1f) continue;

                    float t = Mathf.InverseLerp(hardStart, 1f, d);
                    float smooth = t * t * (3f - 2f * t);
                    float falloff = d <= hardStart ? 1f : 1f - smooth;
                    float strength = falloff * opacity * 0.35f;

                    int idx = y * w + x;
                    float cur = _pixelCache[idx].r / 255f;
                    float next = cur;

                    if (Mode == FogPaintMode.Add)
                        next = Mathf.Lerp(cur, 1f, strength);
                    else if (Mode == FogPaintMode.Erase)
                        next = Mathf.Lerp(cur, 0f, strength);
                    else
                        next = Mathf.Lerp(cur, _smoothBuffer[idx], falloff * opacity * 0.6f);

                    byte b = (byte)Mathf.RoundToInt(Mathf.Clamp01(next) * 255f);
                    _pixelCache[idx] = new Color32(b, b, b, 255);
                }
            }
        }
        #endregion

        #region AssetHelpers
        public static Texture2D CreatePaintMaskAsset(FogSimulationSettings s, int resolution, string baseName)
        {
            EnsureFolderExists(PaintMasksFolder);
            int res = resolution >= 768 ? 1024 : 512;
            string safeName = string.IsNullOrWhiteSpace(baseName) ? "FogPaintMask" : baseName.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
                safeName = safeName.Replace(c, '_');

            string assetPath = AssetDatabase.GenerateUniqueAssetPath($"{PaintMasksFolder}/{safeName}.asset");
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false, true)
            {
                name = safeName,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[res * res];
            var fill = new Color32(255, 255, 255, 255);
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = fill;

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            AssetDatabase.CreateAsset(tex, assetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            _cachedTex = tex;
            _pixelCache = pixels;
            _smoothBuffer = new float[res * res];
            FitPaintBoundsToTargets(s);
            FogSimulationPass.MarkPaintMaskDirty();
            return tex;
        }

        public static void FillPaintMask(Texture2D tex, float value)
        {
            if (tex == null) return;
            Undo.RegisterCompleteObjectUndo(tex, "Fill Fog Paint Mask");
            byte b = (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);
            var fill = new Color32(b, b, b, 255);
            int count = tex.width * tex.height;
            var pixels = new Color32[count];
            for (int i = 0; i < count; i++)
                pixels[i] = fill;
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            _cachedTex = tex;
            _pixelCache = pixels;
            EditorUtility.SetDirty(tex);
            AssetDatabase.SaveAssets();
            FogSimulationPass.MarkPaintMaskDirty();
        }

        public static void FitPaintBoundsToTargets(FogSimulationSettings s)
        {
            bool hasBounds = false;
            Bounds total = default;

            if (!string.IsNullOrWhiteSpace(s.paintTargetTag) && TagExists(s.paintTargetTag))
            {
                GameObject[] tagged = GameObject.FindGameObjectsWithTag(s.paintTargetTag);
                for (int i = 0; i < tagged.Length; i++)
                {
                    var col = tagged[i].GetComponentInChildren<Collider>();
                    if (col != null)
                    {
                        if (!hasBounds) { total = col.bounds; hasBounds = true; }
                        else total.Encapsulate(col.bounds);
                        continue;
                    }
                    var rend = tagged[i].GetComponentInChildren<Renderer>();
                    if (rend != null)
                    {
                        if (!hasBounds) { total = rend.bounds; hasBounds = true; }
                        else total.Encapsulate(rend.bounds);
                    }
                }
            }

            if (!hasBounds)
            {
                var terrain = Object.FindFirstObjectByType<Terrain>();
                if (terrain != null)
                {
                    Vector3 pos = terrain.GetPosition();
                    Vector3 size = terrain.terrainData.size;
                    s.paintWorldMin = new Vector2(pos.x, pos.z);
                    s.paintWorldMax = new Vector2(pos.x + size.x, pos.z + size.z);
                    return;
                }
            }

            if (hasBounds)
            {
                s.paintWorldMin = new Vector2(total.min.x, total.min.z);
                s.paintWorldMax = new Vector2(total.max.x, total.max.z);
            }
        }

        private static void EnsureFolderExists(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
        #endregion

        #region TagAndLayerUtility
        public static bool TagExists(string tagName)
        {
            if (string.IsNullOrWhiteSpace(tagName)) return false;
            string[] tags = UnityEditorInternal.InternalEditorUtility.tags;
            for (int i = 0; i < tags.Length; i++)
            {
                if (string.Equals(tags[i], tagName, System.StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        public static void EnsureTag(string tagName)
        {
            if (string.IsNullOrWhiteSpace(tagName) || TagExists(tagName)) return;
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return;
            SerializedObject tagManager = new SerializedObject(assets[0]);
            SerializedProperty tagsProp = tagManager.FindProperty("tags");
            tagsProp.InsertArrayElementAtIndex(tagsProp.arraySize);
            tagsProp.GetArrayElementAtIndex(tagsProp.arraySize - 1).stringValue = tagName;
            tagManager.ApplyModifiedProperties();
        }

        public static bool LayerExists(string layerName)
        {
            if (string.IsNullOrWhiteSpace(layerName)) return false;
            return LayerMask.NameToLayer(layerName) >= 0;
        }

        public static bool EnsureLayer(string layerName)
        {
            if (string.IsNullOrWhiteSpace(layerName)) return false;
            if (LayerExists(layerName)) return true;

            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return false;
            SerializedObject tagManager = new SerializedObject(assets[0]);
            SerializedProperty layersProp = tagManager.FindProperty("layers");
            for (int i = 8; i < layersProp.arraySize; i++)
            {
                SerializedProperty sp = layersProp.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(sp.stringValue))
                {
                    sp.stringValue = layerName;
                    tagManager.ApplyModifiedProperties();
                    return true;
                }
            }
            return false;
        }
        #endregion
    }
}
