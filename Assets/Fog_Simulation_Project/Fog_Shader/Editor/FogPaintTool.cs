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
        public static bool ShowMaskOverlay = true;
        public static FogSimulationFeature TargetFeature;

        private static bool _isPainting;
        private static bool _hooked;
        private static bool _hasSurface;
        private static bool _surfaceMatchesTag;
        private static Vector3 _surfacePoint;
        private static Vector3 _surfaceNormal = Vector3.up;
        private static GameObject _surfaceObject;
        private static FogPaintMode _strokeMode;
        private static bool _toolsWereHidden;
        private static Vector2 _lastPaintUV;
        private static bool _hasLastPaintUV;
        private static Color32[] _pixelCache;
        private static Texture2D _cachedTex;
        private static float[] _smoothBuffer;
        private static readonly RaycastHit[] s_HitBuffer = new RaycastHit[64];
        private static readonly int s_BrushControlHint = "FogPaintBrush".GetHashCode();
        #endregion

        #region Lifecycle
        public static void SetEnabled(bool enabled, FogSimulationFeature feature)
        {
            TargetFeature = feature;
            if (enabled) Hook();
            else EnsureUnhooked();
            SceneView.RepaintAll();
        }

        private static void Hook()
        {
            Enabled = true;
            if (_hooked) return;

            _hooked = true;
            _toolsWereHidden = Tools.hidden;
            Tools.current = Tool.Move;
            Tools.hidden = true;
            SceneView.duringSceneGui += OnSceneGUI;
            Undo.undoRedoPerformed += OnUndoRedo;

            FogSimulationSettings s = TargetFeature != null ? TargetFeature.settings : null;
            if (s == null) return;
            s.enablePaintMask = true;
            if (s.paintMaskAsset != null) EnsurePixelCache(s.paintMaskAsset);
        }

        public static void EnsureUnhooked()
        {
            if (_hooked)
            {
                SceneView.duringSceneGui -= OnSceneGUI;
                Undo.undoRedoPerformed -= OnUndoRedo;
                Tools.hidden = _toolsWereHidden;
                _hooked = false;
            }
            if (_isPainting) EndStroke();
            Enabled = false;
            _hasSurface = false;
            FogPaintOverlay.Release();
        }

        private static void OnUndoRedo()
        {
            if (TargetFeature == null || TargetFeature.settings.paintMaskAsset == null) return;
            _cachedTex = null;
            TargetFeature.settings.paintMaskAsset.Apply(false, false);
            EnsurePixelCache(TargetFeature.settings.paintMaskAsset);
            FogSimulationPass.MarkPaintMaskDirty();
            FogPaintOverlay.Invalidate();
            SceneView.RepaintAll();
        }
        #endregion

        #region SceneGui
        private static void OnSceneGUI(SceneView sceneView)
        {
            if (!Enabled || TargetFeature == null || TargetFeature.settings == null)
                return;

            FogSimulationSettings s = TargetFeature.settings;
            Event e = Event.current;
            int controlId = GUIUtility.GetControlID(s_BrushControlHint, FocusType.Passive);
            EventType type = e.GetTypeForControl(controlId);

            Rect panel = new Rect(52f, 12f, 250f, 176f);
            bool overPanel = panel.Contains(e.mousePosition);

            if (type == EventType.Layout)
                HandleUtility.AddDefaultControl(controlId);

            if (type == EventType.MouseMove || type == EventType.MouseDown || type == EventType.MouseDrag)
                UpdateSurface(HandleUtility.GUIPointToWorldRay(e.mousePosition), e.mousePosition, s.paintTargetTag);

            HandleShortcuts(e, type);

            switch (type)
            {
                case EventType.MouseDown:
                    if (overPanel || e.alt || e.button != 0) break;
                    GUIUtility.hotControl = controlId;
                    if (_hasSurface && _surfaceMatchesTag) BeginStroke(s, e);
                    e.Use();
                    break;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != controlId) break;
                    if (_isPainting && _hasSurface && _surfaceMatchesTag) ApplyStrokeAt(s, _surfacePoint);
                    else _hasLastPaintUV = false;
                    e.Use();
                    break;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl != controlId) break;
                    GUIUtility.hotControl = 0;
                    if (_isPainting) EndStroke();
                    e.Use();
                    break;

                case EventType.Repaint:
                    if (ShowMaskOverlay && _hasSurface && s.paintMaskAsset != null)
                    {
                        EnsurePixelCache(s.paintMaskAsset);
                        FogPaintOverlay.Draw(_surfacePoint, BrushSizeMeters, s, _pixelCache, s.paintMaskAsset.width);
                    }
                    if (_hasSurface && !overPanel) DrawBrushGizmo(ResolveMode(e));
                    break;
            }

            DrawPanel(panel, s, ResolveMode(e));

            if (type == EventType.MouseMove || type == EventType.MouseDrag || type == EventType.MouseLeaveWindow)
                sceneView.Repaint();
        }

        private static FogPaintMode ResolveMode(Event e)
        {
            if (_isPainting) return _strokeMode;
            if (e.shift) return FogPaintMode.Erase;
            if (e.control) return FogPaintMode.Smooth;
            return Mode;
        }

        private static void HandleShortcuts(Event e, EventType type)
        {
            if (type != EventType.KeyDown) return;

            if (e.keyCode == KeyCode.LeftBracket) BrushSizeMeters = Mathf.Max(BrushSizeMeters / 1.15f, 0.5f);
            else if (e.keyCode == KeyCode.RightBracket) BrushSizeMeters = Mathf.Min(BrushSizeMeters * 1.15f, 40f);
            else if (e.keyCode == KeyCode.Escape) EditorApplication.delayCall += () => SetEnabled(false, TargetFeature);
            else return;

            e.Use();
        }

        private static void BeginStroke(FogSimulationSettings s, Event e)
        {
            FogPaintMode mode = ResolveMode(e);
            if (s.paintMaskAsset == null)
            {
                float fill = mode == FogPaintMode.Add ? 0f : 1f;
                s.paintMaskAsset = CreatePaintMaskAsset(s, Mathf.Clamp(s.paintResolution, 128, 1024), "FogPaintMask", fill);
                EditorUtility.SetDirty(TargetFeature);
            }

            EnsurePixelCache(s.paintMaskAsset);
            Undo.RegisterCompleteObjectUndo(s.paintMaskAsset, "Paint Fog Density");
            _strokeMode = mode;
            _isPainting = true;
            _hasLastPaintUV = false;
            ApplyStrokeAt(s, _surfacePoint);
        }

        private static void EndStroke()
        {
            _isPainting = false;
            _hasLastPaintUV = false;
            Texture2D tex = TargetFeature != null ? TargetFeature.settings.paintMaskAsset : null;
            if (tex == null) return;
            EditorUtility.SetDirty(tex);
            AssetDatabase.SaveAssetIfDirty(tex);
        }

        private static void UpdateSurface(Ray ray, Vector2 mousePos, string targetTag)
        {
            bool filterByTag = !string.IsNullOrWhiteSpace(targetTag);
            int hitCount = Physics.RaycastNonAlloc(ray, s_HitBuffer, 10000f, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool bestMatches = false;
            _hasSurface = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = s_HitBuffer[i];
                bool matches = !filterByTag || MatchesTagInHierarchy(h.collider.gameObject, targetTag);
                if (bestMatches && !matches) continue;
                if (matches == bestMatches && h.distance >= bestDist) continue;

                bestDist = h.distance;
                bestMatches = matches;
                SetSurface(h.point, h.normal, h.collider.gameObject, matches);
            }

            if (_hasSurface && _surfaceMatchesTag) return;

            GameObject picked = HandleUtility.PickGameObject(mousePos, false);
            if (picked == null) return;
            bool pickedMatches = !filterByTag || MatchesTagInHierarchy(picked, targetTag);
            if (_hasSurface && !pickedMatches) return;
            if (HandleUtility.PlaceObject(mousePos, out Vector3 point, out Vector3 normal))
                SetSurface(point, normal, picked, pickedMatches);
        }

        private static void SetSurface(Vector3 point, Vector3 normal, GameObject go, bool matches)
        {
            _hasSurface = true;
            _surfacePoint = point;
            _surfaceNormal = normal.sqrMagnitude > 1e-4f ? normal : Vector3.up;
            _surfaceObject = go;
            _surfaceMatchesTag = matches;
        }

        public static bool MatchesTagInHierarchy(GameObject go, string targetTag)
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

        private static void DrawBrushGizmo(FogPaintMode mode)
        {
            Color col = !_surfaceMatchesTag ? new Color(0.6f, 0.6f, 0.6f, 0.9f)
                : mode == FogPaintMode.Add ? new Color(0.2f, 0.85f, 1f, 0.9f)
                : mode == FogPaintMode.Erase ? new Color(1f, 0.35f, 0.25f, 0.9f)
                : new Color(1f, 0.85f, 0.2f, 0.9f);

            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
            Handles.color = col;
            Handles.DrawWireDisc(_surfacePoint, _surfaceNormal, BrushSizeMeters, 2f);

            Color inner = col;
            inner.a = 0.45f;
            Handles.color = inner;
            Handles.DrawWireDisc(_surfacePoint, _surfaceNormal, BrushSizeMeters * Mathf.Clamp01(BrushHardness));
            Handles.DrawLine(_surfacePoint, _surfacePoint + _surfaceNormal * Mathf.Max(BrushSizeMeters * 0.25f, 0.5f));

            if (!_surfaceMatchesTag && _surfaceObject != null)
                Handles.Label(_surfacePoint, $"  \"{_surfaceObject.name}\" is not tagged");
        }

        private static void DrawPanel(Rect rect, FogSimulationSettings s, FogPaintMode activeMode)
        {
            Handles.BeginGUI();
            GUILayout.BeginArea(rect, EditorStyles.helpBox);

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Fog Paint", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Done", EditorStyles.miniButton, GUILayout.Width(48f)))
                    EditorApplication.delayCall += () => SetEnabled(false, TargetFeature);
            }

            EditorGUI.BeginChangeCheck();
            int mode = GUILayout.Toolbar((int)activeMode, s_ModeLabels, EditorStyles.miniButton);
            if (EditorGUI.EndChangeCheck()) Mode = (FogPaintMode)mode;

            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 62f;
            BrushSizeMeters = EditorGUILayout.Slider("Size (m)", BrushSizeMeters, 0.5f, 40f);
            BrushOpacity = EditorGUILayout.Slider("Opacity", BrushOpacity, 0.05f, 1f);
            BrushHardness = EditorGUILayout.Slider("Hardness", BrushHardness, 0f, 0.99f);
            EditorGUIUtility.labelWidth = labelWidth;
            ShowMaskOverlay = GUILayout.Toggle(ShowMaskOverlay, "Show painted mask");

            string tag = string.IsNullOrWhiteSpace(s.paintTargetTag) ? "any" : s.paintTargetTag;
            bool needsTag = _surfaceObject != null && !_surfaceMatchesTag;
            string status = needsTag ? $"Tag \"{_surfaceObject.name}\" as \"{tag}\"" : $"Painting on: {tag}";
            using (new EditorGUI.DisabledScope(!needsTag))
            {
                if (GUILayout.Button(status, EditorStyles.miniButton))
                    AssignTag(_surfaceObject, s.paintTargetTag);
            }
            GUILayout.Label("Shift erase   Ctrl smooth   [ ] size   Esc exit", EditorStyles.miniLabel);

            GUILayout.EndArea();
            Handles.EndGUI();
        }

        private static readonly string[] s_ModeLabels = { "Add", "Erase", "Smooth" };

        public static void AssignTag(GameObject go, string tagName)
        {
            if (go == null || string.IsNullOrWhiteSpace(tagName)) return;
            EnsureTag(tagName);
            Undo.RecordObject(go, "Assign Paint Tag");
            go.tag = tagName;
            EditorUtility.SetDirty(go);
            _surfaceMatchesTag = true;
            FogPaintOverlay.Invalidate();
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
                int steps = Mathf.Clamp(Mathf.CeilToInt(stepDist / maxStep), 1, 64);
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
            FogPaintOverlay.InvalidateColors();
        }

        private static void ApplyDab(Texture2D tex, Vector2 centerUV, float radiusU, float radiusV)
        {
            int w = tex.width;
            int h = tex.height;

            int minX = Mathf.Clamp(Mathf.FloorToInt((centerUV.x - radiusU) * w), 0, w - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt((centerUV.x + radiusU) * w), 0, w - 1);
            int minY = Mathf.Clamp(Mathf.FloorToInt((centerUV.y - radiusV) * h), 0, h - 1);
            int maxY = Mathf.Clamp(Mathf.CeilToInt((centerUV.y + radiusV) * h), 0, h - 1);

            if (_strokeMode == FogPaintMode.Smooth)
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

                    if (_strokeMode == FogPaintMode.Add)
                        next = Mathf.Lerp(cur, 1f, strength);
                    else if (_strokeMode == FogPaintMode.Erase)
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
        public static Texture2D CreatePaintMaskAsset(FogSimulationSettings s, int resolution, string baseName, float fillValue)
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
            byte fillByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(fillValue) * 255f);
            var fill = new Color32(fillByte, fillByte, fillByte, 255);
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
            FogPaintOverlay.Invalidate();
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
            _smoothBuffer = new float[count];
            EditorUtility.SetDirty(tex);
            AssetDatabase.SaveAssetIfDirty(tex);
            FogSimulationPass.MarkPaintMaskDirty();
            FogPaintOverlay.Invalidate();
            SceneView.RepaintAll();
        }

        public static bool IsMaskFull(Texture2D tex)
        {
            if (tex == null) return false;
            EnsurePixelCache(tex);
            int step = Mathf.Max(_pixelCache.Length / 4096, 1);
            for (int i = 0; i < _pixelCache.Length; i += step)
            {
                if (_pixelCache[i].r < 250) return false;
            }
            return true;
        }

        public static bool FitPaintBoundsToZones(FogSimulationSettings s)
        {
            if (FogZone.Active.Count == 0) return false;
            Bounds total = FogZone.Active[0].GetWorldBounds();
            for (int i = 1; i < FogZone.Active.Count; i++)
                total.Encapsulate(FogZone.Active[i].GetWorldBounds());
            s.paintWorldMin = new Vector2(total.min.x - 5f, total.min.z - 5f);
            s.paintWorldMax = new Vector2(total.max.x + 5f, total.max.z + 5f);
            FogPaintOverlay.Invalidate();
            return true;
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

        #region TagUtility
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
        #endregion
    }
}
