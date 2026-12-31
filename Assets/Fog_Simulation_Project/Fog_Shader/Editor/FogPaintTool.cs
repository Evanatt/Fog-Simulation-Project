using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FogSimulation.Editor
{
    public static class FogPaintTool
    {
        #region Constants
        public const string PaintMasksFolder = "Assets/Fog_Simulation_Project/Fog_Shader/PaintMasks";
        public const byte NeutralDensity = 80;
        public const float MaxDensity = 3f;
        private const byte UnsetDensity = 255;
        private const string SmoothColorKey = "FogSimulation.SmoothColor";
        private const int MaxColorBlur = 12;
        #endregion

        #region State
        public static bool Enabled { get; private set; }
        public static FogPaintMode Mode = FogPaintMode.Add;
        public static float BrushSizeMeters = 6.0f;
        public static float BrushOpacity = 0.7f;
        public static float BrushHardness = 0.35f;
        public static float BrushDensity = 2f;
        public static Color BrushColor = new Color(0.55f, 0.85f, 0.6f, 1f);
        public static bool ShowMaskOverlay;
        public static bool LimitToZones;
        public static FogEraseTarget EraseTarget = FogEraseTarget.FogAndColor;
        public static bool SmoothColor
        {
            get => EditorPrefs.GetBool(SmoothColorKey, true);
            set
            {
                if (value != SmoothColor) EditorPrefs.SetBool(SmoothColorKey, value);
            }
        }
        public static FogSimulationFeature TargetFeature;

        private static bool _isPainting;
        private static bool _hooked;
        private static bool _hasSurface;
        private static bool _surfaceMatchesTag;
        private static Vector3 _surfacePoint;
        private static Vector3 _surfaceNormal = Vector3.up;
        private static GameObject _surfaceObject;
        private static FogPaintMode _strokeMode;
        private static FogPaintMode _maskMode;
        private static bool _strokeAddsFog;
        private static bool _touchMask;
        private static bool _touchColor;
        private static bool _touchZoneColor;
        private static bool _toolsWereHidden;
        private static Vector2 _lastPaintUV;
        private static bool _hasLastPaintUV;
        private static Color32[] _pixelCache;
        private static Texture2D _cachedTex;
        private static Color32[] _colorCache;
        private static Texture2D _cachedColorTex;
        private static Vector4[] _colorBuffer;
        private static Vector4[] _colorRows;
        private static Color32[] _zoneColorCache;
        private static int _zoneColorWidth;
        private static int _zoneColorHeight;
        private static Vector2[] _smoothBuffer;
        private static bool[] _zonePixels;
        private static int _zoneWidth;
        private static int _zoneHeight;
        private static bool _zonesHaveFog;
        private static bool _surfaceIsTagged;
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
            if (FogPaintLayers.AnyMask(s) == null) return;
            if (s.useTerrainFog) EditorApplication.delayCall += () => FogReliefBaker.Bake(TargetFeature);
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
            if (TargetFeature == null) return;
            _cachedTex = null;
            _cachedColorTex = null;
            List<FogPaintLayer> layers = TargetFeature.settings.PaintLayers;
            for (int i = 0; i < layers.Count; i++)
            {
                if (layers[i].mask != null && layers[i].mask.isReadable) layers[i].mask.Apply(false, false);
                if (layers[i].color != null && layers[i].color.isReadable) layers[i].color.Apply(false, false);
                if (layers[i].zoneColor != null && layers[i].zoneColor.isReadable) layers[i].zoneColor.Apply(false, false);
            }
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

            Rect panel = new Rect(52f, 12f, 280f, Mode == FogPaintMode.Density || Mode == FogPaintMode.Color || Mode == FogPaintMode.Smooth || Mode == FogPaintMode.Erase ? 258f : 238f);
            bool overPanel = panel.Contains(e.mousePosition);

            if (type == EventType.Layout)
                HandleUtility.AddDefaultControl(controlId);

            if (type == EventType.MouseMove || type == EventType.MouseDown || type == EventType.MouseDrag)
                UpdateSurface(HandleUtility.GUIPointToWorldRay(e.mousePosition), e.mousePosition, s.paintTargetTag);

            HandleShortcuts(e, type, s);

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
                    if (ShowMaskOverlay && _hasSurface && s.ActivePaintMask != null)
                    {
                        EnsurePixelCache(s.ActivePaintMask);
                        FogPaintOverlay.Draw(_surfacePoint, BrushSizeMeters, s, _pixelCache, s.ActivePaintMask.width);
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

        private static void HandleShortcuts(Event e, EventType type, FogSimulationSettings s)
        {
            if (type != EventType.KeyDown) return;

            if (e.keyCode == KeyCode.LeftBracket) BrushSizeMeters = Mathf.Max(BrushSizeMeters / 1.15f, 0.5f);
            else if (e.keyCode == KeyCode.RightBracket) BrushSizeMeters = Mathf.Min(BrushSizeMeters * 1.15f, 40f);
            else if (e.keyCode == KeyCode.C && Mode == FogPaintMode.Color && _hasSurface && !e.control && !e.command) BrushColor = FogPaintColors.PickAt(s, _surfacePoint);
            else if (e.keyCode == KeyCode.Escape) EditorApplication.delayCall += () => SetEnabled(false, TargetFeature);
            else return;

            e.Use();
        }

        private static void BeginStroke(FogSimulationSettings s, Event e)
        {
            FogPaintMode mode = ResolveMode(e);
            bool colorBrush = Mode == FogPaintMode.Color;
            Undo.RecordObject(TargetFeature, "Paint Fog");
            s.enablePaintMask = true;
            FogPaintLayer layer = s.EnsureActiveLayer();
            bool cuts = s.useZones && s.paintBlend == FogPaintBlend.CutFromZones;
            bool onEmptyGround = !cuts && !HasFogAt(s, _surfacePoint, colorBrush);
            _strokeAddsFog = onEmptyGround && (mode == FogPaintMode.Density || (mode == FogPaintMode.Color && s.UsesAreas));
            bool erases = mode == FogPaintMode.Erase;
            FogEraseTarget target = Mode == FogPaintMode.Erase ? EraseTarget : FogEraseTarget.FogAndColor;
            bool onlyColor = erases && (colorBrush || target == FogEraseTarget.OnlyColor);
            _touchMask = (!colorBrush || _strokeAddsFog) && !onlyColor;
            _maskMode = colorBrush ? FogPaintMode.Add : mode;

            if (layer.mask == null && _touchMask)
            {
                float fill = _maskMode == FogPaintMode.Add || _maskMode == FogPaintMode.Density || FogPaintLayers.HasTextures(s) ? 0f : 1f;
                layer.mask = CreatePaintMaskAsset(s, Mathf.Clamp(s.paintResolution, 128, 1024), "FogPaintMask", fill);
            }
            bool smoothsColor = mode == FogPaintMode.Smooth && (colorBrush || SmoothColor);
            if (layer.color == null && ((colorBrush && mode == FogPaintMode.Color) || (smoothsColor && layer.AddsZoneColor)))
                layer.color = CreatePaintColorAsset(s, layer.mask != null ? layer.mask.width : s.paintResolution, "FogPaintColor");
            _touchColor = layer.color != null && (colorBrush || smoothsColor || (erases && target != FogEraseTarget.OnlyFog));
            _touchZoneColor = onlyColor && layer.AddsZoneColor && layer.zoneColor.isReadable;
            CacheZoneColors(layer);
            EditorUtility.SetDirty(TargetFeature);
            if (!_touchMask && !_touchColor && !_touchZoneColor) return;
            FogReliefBaker.BakeIfNeeded(TargetFeature);

            if (_touchMask)
            {
                EnsurePixelCache(layer.mask);
                Undo.RegisterCompleteObjectUndo(layer.mask, "Paint Fog Density");
            }
            if (_touchColor)
            {
                EnsureColorCache(layer.color);
                Undo.RegisterCompleteObjectUndo(layer.color, "Paint Fog Color");
            }
            if (_touchZoneColor) Undo.RegisterCompleteObjectUndo(layer.zoneColor, "Erase Fog Zone Color");

            _strokeMode = mode;
            _isPainting = true;
            _zonesHaveFog = s.useZones && s.PaintAddsFog;
            FindZonePixels(s, _touchMask ? layer.mask : _touchColor ? layer.color : layer.zoneColor);
            _hasLastPaintUV = false;
            ApplyStrokeAt(s, _surfacePoint);
        }

        private static bool HasFogAt(FogSimulationSettings s, Vector3 worldPos, bool includeZones)
        {
            if (includeZones && s.useZones && FogZoneActions.AnyContains(worldPos)) return true;
            Vector2 range = Vector2.Max(s.paintWorldMax - s.paintWorldMin, new Vector2(1f, 1f));
            float u = (worldPos.x - s.paintWorldMin.x) / range.x;
            float v = (worldPos.z - s.paintWorldMin.y) / range.y;
            for (int i = 0; i < s.PaintLayers.Count; i++)
            {
                FogPaintLayer layer = s.PaintLayers[i];
                if (layer.AddsFog && layer.mask.isReadable && layer.mask.GetPixelBilinear(u, v).r * layer.strength >= 0.05f) return true;
            }
            return false;
        }

        private static void EndStroke()
        {
            _isPainting = false;
            _hasLastPaintUV = false;
            FogPaintLayer layer = TargetFeature != null ? TargetFeature.settings.ActiveLayer : null;
            if (layer == null) return;
            if (_touchMask) SaveTexture(layer.mask);
            if (_touchColor) SaveTexture(layer.color);
            if (_touchZoneColor) SaveTexture(layer.zoneColor);
        }

        internal static void SaveTexture(Texture2D tex)
        {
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

            _surfaceIsTagged = _surfaceMatchesTag;
            if (_hasSurface && LimitToZones && FogZoneActions.AnyContains(_surfacePoint)) _surfaceMatchesTag = true;
            if (_hasSurface && _surfaceMatchesTag) return;

            GameObject picked = HandleUtility.PickGameObject(mousePos, false);
            if (picked == null) return;
            bool pickedMatches = !filterByTag || MatchesTagInHierarchy(picked, targetTag);
            if (_hasSurface && !pickedMatches) return;
            if (!HandleUtility.PlaceObject(mousePos, out Vector3 point, out Vector3 normal)) return;
            _surfaceIsTagged = pickedMatches;
            SetSurface(point, normal, picked, pickedMatches || (LimitToZones && FogZoneActions.AnyContains(point)));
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
                : mode == FogPaintMode.Color ? new Color(BrushColor.r, BrushColor.g, BrushColor.b, 0.9f)
                : mode == FogPaintMode.Density ? new Color(0.72f, 0.4f, 1f, 0.9f)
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
                Handles.Label(_surfacePoint, LimitToZones ? "  Outside the Fog Zones" : $"  \"{_surfaceObject.name}\" is not tagged");
        }

        private static void DrawPanel(Rect rect, FogSimulationSettings s, FogPaintMode activeMode)
        {
            Handles.BeginGUI();
            GUILayout.BeginArea(rect, EditorStyles.helpBox);
            bool showDensity = Mode == FogPaintMode.Density;

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Fog Paint", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Done", EditorStyles.miniButton, GUILayout.Width(48f)))
                    EditorApplication.delayCall += () => SetEnabled(false, TargetFeature);
            }

            DrawLayerPicker(s);
            EditorGUI.BeginChangeCheck();
            int mode = GUILayout.Toolbar((int)(Mode == FogPaintMode.Color ? Mode : activeMode), s_ModeLabels, EditorStyles.miniButton);
            if (EditorGUI.EndChangeCheck()) Mode = (FogPaintMode)mode;

            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 62f;
            BrushSizeMeters = EditorGUILayout.Slider("Size (m)", BrushSizeMeters, 0.5f, 40f);
            BrushOpacity = EditorGUILayout.Slider("Opacity", BrushOpacity, 0.05f, 1f);
            BrushHardness = EditorGUILayout.Slider("Hardness", BrushHardness, 0f, 0.99f);
            if (showDensity)
                BrushDensity = EditorGUILayout.Slider("Density x", BrushDensity, 0f, MaxDensity);
            if (Mode == FogPaintMode.Color)
                BrushColor = EditorGUILayout.ColorField(new GUIContent("Color"), BrushColor, true, false, false);
            if (Mode == FogPaintMode.Erase)
                EraseTarget = (FogEraseTarget)EditorGUILayout.EnumPopup("Erases", EraseTarget);
            EditorGUIUtility.labelWidth = labelWidth;
            if (Mode == FogPaintMode.Smooth)
                SmoothColor = GUILayout.Toggle(SmoothColor, "Smooth the color too");
            ShowMaskOverlay = GUILayout.Toggle(ShowMaskOverlay, "Show painted mask");
            LimitToZones = GUILayout.Toggle(LimitToZones, "Only inside Fog Zones");

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                bool follow = GUILayout.Toggle(s.useTerrainFog, "Follow terrain relief");
                if (EditorGUI.EndChangeCheck()) SetFollowTerrain(TargetFeature, follow);
                using (new EditorGUI.DisabledScope(!s.useTerrainFog || FogPaintLayers.AnyMask(s) == null))
                {
                    if (GUILayout.Button("Rebake", EditorStyles.miniButton, GUILayout.Width(58f)))
                        EditorApplication.delayCall += () => FogReliefBaker.Bake(TargetFeature);
                }
            }

            string tag = string.IsNullOrWhiteSpace(s.paintTargetTag) ? "any" : s.paintTargetTag;
            bool needsTag = _surfaceObject != null && !_surfaceIsTagged && !LimitToZones;
            bool hidden = s.ActiveLayer != null && !s.ActiveLayer.Visible;
            string status = hidden ? "This layer is hidden, so you will not see the paint" : needsTag ? $"Tag \"{_surfaceObject.name}\" as \"{tag}\"" : LimitToZones ? "Painting on: Fog Zones" : $"Painting on: {tag}";
            using (new EditorGUI.DisabledScope(!needsTag || hidden))
            {
                if (GUILayout.Button(status, EditorStyles.miniButton))
                    AssignTag(_surfaceObject, s.paintTargetTag);
            }
            GUILayout.Label(Mode == FogPaintMode.Color ? "Shift erase   Ctrl smooth   C pick color   [ ] size" : "Shift erase   Ctrl smooth   [ ] size   Esc exit", EditorStyles.miniLabel);

            GUILayout.EndArea();
            Handles.EndGUI();
        }

        private static readonly string[] s_ModeLabels = { "Add", "Erase", "Smooth", "Density", "Color" };

        private static void DrawLayerPicker(FogSimulationSettings s)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Layer", GUILayout.Width(62f));
                FogPaintLayer layer = s.ActiveLayer;
                if (layer != null)
                {
                    bool on = GUILayout.Toggle(layer.enabled, GUIContent.none, GUILayout.Width(16f));
                    if (on != layer.enabled)
                    {
                        Undo.RecordObject(TargetFeature, "Toggle Fog Paint Layer");
                        layer.enabled = on;
                        FogPaintLayers.MarkChanged(TargetFeature);
                    }
                }
                int current = Mathf.Clamp(s.activePaintLayer, 0, Mathf.Max(s.PaintLayers.Count - 1, 0));
                int picked = EditorGUILayout.Popup(current, FogPaintLayers.Names(s));
                if (picked != current) FogPaintLayers.Select(TargetFeature, picked);
                if (GUILayout.Button("New", EditorStyles.miniButton, GUILayout.Width(40f))) FogPaintLayers.Add(TargetFeature);
            }
        }

        public static void SetFollowTerrain(FogSimulationFeature feature, bool follow)
        {
            if (feature == null) return;
            Undo.RecordObject(feature, "Follow Terrain");
            feature.settings.useTerrainFog = follow;
            EditorUtility.SetDirty(feature);
            if (follow) EditorApplication.delayCall += () => FogReliefBaker.Bake(feature);
            SceneView.RepaintAll();
        }

        public static void AssignTag(GameObject go, string tagName)
        {
            if (go == null || string.IsNullOrWhiteSpace(tagName)) return;
            EnsureTag(tagName);
            Undo.RecordObject(go, "Assign Paint Tag");
            go.tag = tagName;
            EditorUtility.SetDirty(go);
            _surfaceMatchesTag = true;
            _surfaceIsTagged = true;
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
                UpgradePixels(_pixelCache);
                _smoothBuffer = new Vector2[expected];
            }
        }

        private static void UpgradePixels(Color32[] pixels)
        {
            if (pixels.Length == 0 || pixels[0].a != UnsetDensity) return;
            for (int i = 0; i < pixels.Length; i++)
                pixels[i].a = NeutralDensity;
        }

        private static void EnsureColorCache(Texture2D tex)
        {
            int expected = tex.width * tex.height;
            if (_cachedColorTex == tex && _colorCache != null && _colorCache.Length == expected) return;
            _cachedColorTex = tex;
            _colorCache = tex.GetPixels32();
            _colorBuffer = new Vector4[expected];
            _colorRows = new Vector4[expected];
        }

        internal static void ForgetColorCache()
        {
            _cachedColorTex = null;
        }

        private static void CacheZoneColors(FogPaintLayer layer)
        {
            bool uses = layer.AddsZoneColor && layer.zoneColor.isReadable;
            _zoneColorCache = uses ? layer.zoneColor.GetPixels32() : null;
            _zoneColorWidth = uses ? layer.zoneColor.width : 0;
            _zoneColorHeight = uses ? layer.zoneColor.height : 0;
        }

        private static Vector4 LayerColorAt(int x, int y, int w, int h)
        {
            Vector4 paint = Weighted(_colorCache[y * w + x]);
            if (_zoneColorCache == null || paint.w >= 0.999f) return paint;
            Vector4 zone = Weighted(_zoneColorCache[y * _zoneColorHeight / h * _zoneColorWidth + x * _zoneColorWidth / w]);
            return paint + zone * (1f - paint.w);
        }

        private static void BlurColors(int minX, int maxX, int minY, int maxY, int w, int h, int radius)
        {
            float share = 1f / (radius * 2 + 1);
            int firstRow = Mathf.Max(minY - radius, 0);
            int lastRow = Mathf.Min(maxY + radius, h - 1);
            for (int y = firstRow; y <= lastRow; y++)
            {
                Vector4 sum = Vector4.zero;
                for (int o = -radius; o <= radius; o++)
                    sum += LayerColorAt(Mathf.Clamp(minX + o, 0, w - 1), y, w, h);
                for (int x = minX; x <= maxX; x++)
                {
                    _colorRows[y * w + x] = sum * share;
                    sum += LayerColorAt(Mathf.Min(x + radius + 1, w - 1), y, w, h) - LayerColorAt(Mathf.Max(x - radius, 0), y, w, h);
                }
            }

            for (int x = minX; x <= maxX; x++)
            {
                Vector4 sum = Vector4.zero;
                for (int o = -radius; o <= radius; o++)
                    sum += _colorRows[Mathf.Clamp(minY + o, 0, h - 1) * w + x];
                for (int y = minY; y <= maxY; y++)
                {
                    _colorBuffer[y * w + x] = sum * share;
                    sum += _colorRows[Mathf.Min(y + radius + 1, h - 1) * w + x] - _colorRows[Mathf.Max(y - radius, 0) * w + x];
                }
            }
        }

        private static bool IsNear(Vector4 a, Vector4 b)
        {
            Vector4 d = a - b;
            return Mathf.Max(Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y)), Mathf.Max(Mathf.Abs(d.z), Mathf.Abs(d.w))) < 0.004f;
        }

        private static void ApplyStrokeAt(FogSimulationSettings s, Vector3 worldPos)
        {
            FogPaintLayer layer = s.ActiveLayer;
            if (layer == null || (_touchMask && layer.mask == null) || (_touchColor && layer.color == null) || (_touchZoneColor && layer.zoneColor == null)) return;

            if (_touchMask) EnsurePixelCache(layer.mask);
            if (_touchColor) EnsureColorCache(layer.color);

            Vector2 range = Vector2.Max(s.paintWorldMax - s.paintWorldMin, new Vector2(1f, 1f));
            Vector2 uv = new Vector2(
                (worldPos.x - s.paintWorldMin.x) / range.x,
                (worldPos.z - s.paintWorldMin.y) / range.y);

            int steps = 1;
            if (_hasLastPaintUV)
            {
                float maxStep = Mathf.Max((BrushSizeMeters / range.x) * 0.25f, 0.002f);
                steps = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(_lastPaintUV, uv) / maxStep), 1, 64);
            }
            for (int i = 1; i <= steps; i++)
            {
                Vector2 sampleUV = _hasLastPaintUV ? Vector2.Lerp(_lastPaintUV, uv, i / (float)steps) : uv;
                if (_touchMask) ApplyDab(layer.mask, sampleUV, BrushSizeMeters / range.x, BrushSizeMeters / range.y);
                if (_touchColor) ApplyColorDab(layer.color, sampleUV, BrushSizeMeters / range.x, BrushSizeMeters / range.y);
                if (_touchZoneColor) EraseZoneColorDab(layer.zoneColor, sampleUV, BrushSizeMeters / range.x, BrushSizeMeters / range.y);
            }
            _lastPaintUV = uv;
            _hasLastPaintUV = true;

            if (_touchMask) Upload(layer.mask, _pixelCache);
            if (_touchColor) Upload(layer.color, _colorCache);
            if (_touchZoneColor) Upload(layer.zoneColor, _zoneColorCache);
            FogSimulationPass.MarkPaintMaskDirty();
            FogPaintOverlay.InvalidateColors();
        }

        internal static void Upload(Texture2D tex, Color32[] pixels)
        {
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
        }

        private static void FindZonePixels(FogSimulationSettings s, Texture2D tex)
        {
            int w = tex.width;
            int h = tex.height;
            _zoneWidth = w;
            _zoneHeight = h;
            if (_zonePixels == null || _zonePixels.Length != w * h) _zonePixels = new bool[w * h];
            else System.Array.Clear(_zonePixels, 0, _zonePixels.Length);

            Vector2 range = Vector2.Max(s.paintWorldMax - s.paintWorldMin, new Vector2(1f, 1f));
            for (int i = 0; i < FogZone.Active.Count; i++)
            {
                FogZone zone = FogZone.Active[i];
                if (zone == null) continue;
                Bounds b = zone.GetWorldBounds();
                int minX = Mathf.Max(Mathf.FloorToInt((b.min.x - s.paintWorldMin.x) / range.x * w), 0);
                int maxX = Mathf.Min(Mathf.CeilToInt((b.max.x - s.paintWorldMin.x) / range.x * w), w - 1);
                int minY = Mathf.Max(Mathf.FloorToInt((b.min.z - s.paintWorldMin.y) / range.y * h), 0);
                int maxY = Mathf.Min(Mathf.CeilToInt((b.max.z - s.paintWorldMin.y) / range.y * h), h - 1);
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        if (_zonePixels[y * w + x]) continue;
                        var world = new Vector2(
                            s.paintWorldMin.x + (x + 0.5f) / w * range.x,
                            s.paintWorldMin.y + (y + 0.5f) / h * range.y);
                        _zonePixels[y * w + x] = zone.ContainsXZ(world);
                    }
                }
            }
        }

        private static bool InsideZone(int x, int y, int w, int h)
        {
            if (_zonePixels == null || _zonePixels.Length != _zoneWidth * _zoneHeight || _zoneWidth == 0) return false;
            if (w != _zoneWidth || h != _zoneHeight)
            {
                x = x * _zoneWidth / w;
                y = y * _zoneHeight / h;
            }
            return _zonePixels[y * _zoneWidth + x];
        }

        private static Vector4 Weighted(Color32 c)
        {
            float a = c.a / 255f;
            return new Vector4(c.r / 255f * a, c.g / 255f * a, c.b / 255f * a, a);
        }

        private static Color32 Unweighted(Vector4 sum, Color32 fallback)
        {
            if (sum.w < 0.002f) return new Color32(fallback.r, fallback.g, fallback.b, 0);
            float inverse = 1f / sum.w;
            return new Color(sum.x * inverse, sum.y * inverse, sum.z * inverse, sum.w);
        }

        private static void ApplyColorDab(Texture2D tex, Vector2 centerUV, float radiusU, float radiusV)
        {
            int w = tex.width;
            int h = tex.height;
            int minX = Mathf.Clamp(Mathf.FloorToInt((centerUV.x - radiusU) * w) - 1, 0, w - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt((centerUV.x + radiusU) * w) + 1, 0, w - 1);
            int minY = Mathf.Clamp(Mathf.FloorToInt((centerUV.y - radiusV) * h) - 1, 0, h - 1);
            int maxY = Mathf.Clamp(Mathf.CeilToInt((centerUV.y + radiusV) * h) + 1, 0, h - 1);
            bool smooths = _strokeMode == FogPaintMode.Smooth;
            Color32 brush = BrushColor;

            if (smooths)
                BlurColors(minX, maxX, minY, maxY, w, h, Mathf.Clamp(Mathf.RoundToInt(radiusU * w * 0.15f), 1, MaxColorBlur));

            float hardStart = Mathf.Clamp(BrushHardness, 0f, 0.99f);
            float opacity = Mathf.Clamp01(BrushOpacity);
            for (int y = minY; y <= maxY; y++)
            {
                float dv = ((y + 0.5f) / h - centerUV.y) / Mathf.Max(radiusV, 1e-4f);
                for (int x = minX; x <= maxX; x++)
                {
                    int idx = y * w + x;
                    Color32 pixel = _colorCache[idx];
                    if (_strokeMode == FogPaintMode.Color && pixel.a == 0)
                        _colorCache[idx] = pixel = new Color32(brush.r, brush.g, brush.b, 0);

                    float du = ((x + 0.5f) / w - centerUV.x) / Mathf.Max(radiusU, 1e-4f);
                    float d = Mathf.Sqrt(du * du + dv * dv);
                    if (d > 1f || (LimitToZones && !InsideZone(x, y, w, h))) continue;

                    float falloff = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hardStart, 1f, d));
                    float strength = falloff * opacity * (smooths ? 0.6f : 0.35f);
                    float amount = pixel.a / 255f;
                    if (smooths)
                    {
                        if (pixel.a == 0 && IsNear(_colorBuffer[idx], LayerColorAt(x, y, w, h))) continue;
                        _colorCache[idx] = Unweighted(Vector4.Lerp(Weighted(pixel), _colorBuffer[idx], strength), pixel);
                    }
                    else if (_strokeMode == FogPaintMode.Erase)
                    {
                        pixel.a = (byte)Mathf.RoundToInt(Approach(amount, 0f, strength) * 255f);
                        _colorCache[idx] = pixel;
                    }
                    else
                    {
                        float next = Approach(amount, 1f, strength);
                        float share = next > 0f ? Mathf.Clamp01(strength / next) : 1f;
                        _colorCache[idx] = new Color32(
                            Toward(pixel.r, brush.r, share), Toward(pixel.g, brush.g, share), Toward(pixel.b, brush.b, share),
                            (byte)Mathf.RoundToInt(next * 255f));
                    }
                }
            }
        }

        private static void EraseZoneColorDab(Texture2D tex, Vector2 centerUV, float radiusU, float radiusV)
        {
            int w = tex.width;
            int h = tex.height;
            int minX = Mathf.Clamp(Mathf.FloorToInt((centerUV.x - radiusU) * w), 0, w - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt((centerUV.x + radiusU) * w), 0, w - 1);
            int minY = Mathf.Clamp(Mathf.FloorToInt((centerUV.y - radiusV) * h), 0, h - 1);
            int maxY = Mathf.Clamp(Mathf.CeilToInt((centerUV.y + radiusV) * h), 0, h - 1);
            float hardStart = Mathf.Clamp(BrushHardness, 0f, 0.99f);
            for (int y = minY; y <= maxY; y++)
            {
                float dv = ((y + 0.5f) / h - centerUV.y) / Mathf.Max(radiusV, 1e-4f);
                for (int x = minX; x <= maxX; x++)
                {
                    float du = ((x + 0.5f) / w - centerUV.x) / Mathf.Max(radiusU, 1e-4f);
                    float d = Mathf.Sqrt(du * du + dv * dv);
                    if (d > 1f || (LimitToZones && !InsideZone(x, y, w, h))) continue;
                    float falloff = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hardStart, 1f, d));
                    Color32 pixel = _zoneColorCache[y * w + x];
                    pixel.a = (byte)Mathf.RoundToInt(Approach(pixel.a / 255f, 0f, falloff * Mathf.Clamp01(BrushOpacity) * 0.35f) * 255f);
                    _zoneColorCache[y * w + x] = pixel;
                }
            }
        }

        private static byte Toward(byte from, byte to, float share)
        {
            return (byte)Mathf.RoundToInt(Approach(from / 255f, to / 255f, share) * 255f);
        }

        private static float Approach(float current, float target, float strength)
        {
            float next = Mathf.Lerp(current, target, strength);
            float step = strength > 0.01f ? 1f / 255f : 0f;
            return Mathf.Abs(next - current) < step ? Mathf.MoveTowards(current, target, step) : next;
        }

        private static void ApplyDab(Texture2D tex, Vector2 centerUV, float radiusU, float radiusV)
        {
            int w = tex.width;
            int h = tex.height;

            int minX = Mathf.Clamp(Mathf.FloorToInt((centerUV.x - radiusU) * w), 0, w - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt((centerUV.x + radiusU) * w), 0, w - 1);
            int minY = Mathf.Clamp(Mathf.FloorToInt((centerUV.y - radiusV) * h), 0, h - 1);
            int maxY = Mathf.Clamp(Mathf.CeilToInt((centerUV.y + radiusV) * h), 0, h - 1);

            if (_maskMode == FogPaintMode.Smooth)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        Vector2 sum = Vector2.zero;
                        int count = 0;
                        for (int oy = -1; oy <= 1; oy++)
                        {
                            int sy = Mathf.Clamp(y + oy, 0, h - 1);
                            for (int ox = -1; ox <= 1; ox++)
                            {
                                int sx = Mathf.Clamp(x + ox, 0, w - 1);
                                Color32 tap = _pixelCache[sy * w + sx];
                                sum += new Vector2(tap.r, tap.a) / 255f;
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
            float neutral = NeutralDensity / 255f;
            float target = Mathf.Clamp(BrushDensity, 0f, MaxDensity) * neutral;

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
                    bool inZone = InsideZone(x, y, w, h);
                    if (LimitToZones && !inZone) continue;
                    float mask = _pixelCache[idx].r / 255f;
                    float density = _pixelCache[idx].a / 255f;

                    if (_maskMode == FogPaintMode.Add)
                    {
                        if (_strokeMode == FogPaintMode.Color && inZone && _zonesHaveFog) continue;
                        mask = Mathf.Lerp(mask, 1f, strength);
                    }
                    else if (_maskMode == FogPaintMode.Erase)
                    {
                        mask = Mathf.Lerp(mask, 0f, strength);
                        density = Mathf.Lerp(density, neutral, strength);
                    }
                    else if (_maskMode == FogPaintMode.Density)
                    {
                        density = Approach(density, target, strength);
                        if (_strokeAddsFog && !(inZone && _zonesHaveFog)) mask = Mathf.Lerp(mask, 1f, strength);
                    }
                    else
                    {
                        float blend = falloff * opacity * 0.6f;
                        mask = Mathf.Lerp(mask, _smoothBuffer[idx].x, blend);
                        density = Mathf.Lerp(density, _smoothBuffer[idx].y, blend);
                    }

                    byte b = (byte)Mathf.RoundToInt(Mathf.Clamp01(mask) * 255f);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp(density * 255f, 0f, NeutralDensity * MaxDensity));
                    _pixelCache[idx] = new Color32(b, b, b, a);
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
            var fill = new Color32(fillByte, fillByte, fillByte, NeutralDensity);
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = fill;

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            AssetDatabase.CreateAsset(tex, assetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            _cachedTex = tex;
            _pixelCache = pixels;
            _smoothBuffer = new Vector2[res * res];
            if (!FogPaintLayers.HasTextures(s)) FitPaintBoundsToTargets(s);
            FogSimulationPass.MarkPaintMaskDirty();
            FogPaintOverlay.Invalidate();
            return tex;
        }

        internal static Texture2D CreatePaintColorAsset(FogSimulationSettings s, int resolution, string baseName)
        {
            EnsureFolderExists(PaintMasksFolder);
            int res = resolution >= 768 ? 1024 : 512;
            string assetPath = AssetDatabase.GenerateUniqueAssetPath($"{PaintMasksFolder}/{baseName}.asset");
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false, false)
            {
                name = Path.GetFileNameWithoutExtension(assetPath),
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Upload(tex, new Color32[res * res]);
            if (!FogPaintLayers.HasTextures(s)) FitPaintBoundsToTargets(s);
            AssetDatabase.CreateAsset(tex, assetPath);
            return tex;
        }

        public static void ClearPaintColor(FogSimulationFeature feature, FogPaintLayer layer)
        {
            if (layer == null) return;
            Undo.RecordObject(feature, "Clear Fog Paint Color");
            layer.useZoneColors = false;
            layer.zoneKeys = new int[0];
            layer.bakedLights = new Vector4[0];
            ClearColors(layer.color);
            ClearColors(layer.zoneColor);
            _cachedColorTex = null;
            FogPaintLayers.MarkChanged(feature);
        }

        private static void ClearColors(Texture2D tex)
        {
            if (tex == null) return;
            Undo.RegisterCompleteObjectUndo(tex, "Clear Fog Paint Color");
            Upload(tex, new Color32[tex.width * tex.height]);
            SaveTexture(tex);
        }

        public static void FillPaintMask(Texture2D tex, float value)
        {
            if (tex == null) return;
            Undo.RegisterCompleteObjectUndo(tex, "Fill Fog Paint Mask");
            byte b = (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);
            var fill = new Color32(b, b, b, NeutralDensity);
            int count = tex.width * tex.height;
            var pixels = new Color32[count];
            for (int i = 0; i < count; i++)
                pixels[i] = fill;
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            _cachedTex = tex;
            _pixelCache = pixels;
            _smoothBuffer = new Vector2[count];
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
            MovePaintArea(s, new Vector2(total.min.x - 5f, total.min.z - 5f), new Vector2(total.max.x + 5f, total.max.z + 5f));
            return true;
        }

        public static void GrowPaintAreaToZones(FogSimulationSettings s)
        {
            Vector2 min = s.paintWorldMin;
            Vector2 max = s.paintWorldMax;
            for (int i = 0; i < FogZone.Active.Count; i++)
            {
                if (FogZone.Active[i] == null) continue;
                Bounds b = FogZone.Active[i].GetWorldBounds();
                min = Vector2.Min(min, new Vector2(b.min.x - 1f, b.min.z - 1f));
                max = Vector2.Max(max, new Vector2(b.max.x + 1f, b.max.z + 1f));
            }
            MovePaintArea(s, min, max);
        }

        public static void MovePaintArea(FogSimulationSettings s, Vector2 min, Vector2 max)
        {
            Vector2 oldMin = s.paintWorldMin;
            Vector2 oldSize = Vector2.Max(s.paintWorldMax - oldMin, new Vector2(1f, 1f));
            s.paintWorldMin = min;
            s.paintWorldMax = max;
            if (oldMin != min || oldSize != max - min)
            {
                List<FogPaintLayer> layers = s.PaintLayers;
                for (int i = 0; i < layers.Count; i++)
                {
                    MoveTexture(layers[i].mask, false, oldMin, oldSize, min, max - min);
                    MoveTexture(layers[i].color, true, oldMin, oldSize, min, max - min);
                    MoveTexture(layers[i].zoneColor, true, oldMin, oldSize, min, max - min);
                }
                _cachedTex = null;
                _cachedColorTex = null;
                FogSimulationPass.MarkPaintMaskDirty();
            }
            FogPaintOverlay.Invalidate();
            SceneView.RepaintAll();
        }

        private static void MoveTexture(Texture2D tex, bool color, Vector2 oldMin, Vector2 oldSize, Vector2 min, Vector2 size)
        {
            if (tex == null || !tex.isReadable) return;
            Undo.RegisterCompleteObjectUndo(tex, "Move Fog Paint Area");
            Color32[] source = tex.GetPixels32();
            if (!color) UpgradePixels(source);
            int w = tex.width;
            int h = tex.height;
            var moved = new Color32[w * h];
            var empty = new Color32(0, 0, 0, color ? (byte)0 : NeutralDensity);
            for (int y = 0; y < h; y++)
            {
                float v = (min.y + (y + 0.5f) / h * size.y - oldMin.y) / oldSize.y;
                for (int x = 0; x < w; x++)
                {
                    float u = (min.x + (x + 0.5f) / w * size.x - oldMin.x) / oldSize.x;
                    moved[y * w + x] = u < 0f || u > 1f || v < 0f || v > 1f ? empty : SamplePixels(source, u * w - 0.5f, v * h - 0.5f, w, h, color);
                }
            }
            Upload(tex, moved);
            SaveTexture(tex);
        }

        private static Color32 SamplePixels(Color32[] source, float x, float y, int w, int h, bool color)
        {
            int x0 = Mathf.Clamp(Mathf.FloorToInt(x), 0, w - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(y), 0, h - 1);
            int x1 = Mathf.Min(x0 + 1, w - 1);
            int y1 = Mathf.Min(y0 + 1, h - 1);
            float fx = Mathf.Clamp01(x - x0);
            float fy = Mathf.Clamp01(y - y0);
            Color32 a = source[y0 * w + x0];
            Color32 b = source[y0 * w + x1];
            Color32 c = source[y1 * w + x0];
            Color32 d = source[y1 * w + x1];
            if (!color) return Color32.Lerp(Color32.Lerp(a, b, fx), Color32.Lerp(c, d, fx), fy);
            Vector4 sum = Vector4.Lerp(Vector4.Lerp(Weighted(a), Weighted(b), fx), Vector4.Lerp(Weighted(c), Weighted(d), fx), fy);
            return Unweighted(sum, a);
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
