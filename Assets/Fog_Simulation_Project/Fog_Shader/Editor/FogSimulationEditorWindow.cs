// =============================================================================
// FogSimulationEditorWindow.cs
// Unity Editor Tool – Fog Simulation control panel
// Menu: Window > Fog Simulation
// =============================================================================
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FogSimulation.Editor
{
    public class FogSimulationEditorWindow : EditorWindow
    {
        private Vector2 _scroll;
        private bool _showSimulation = true;
        private bool _showNoise = true;
        private bool _showWind = true;
        private bool _showAppearance = true;
        private bool _showHeight = true;
        private bool _showWorld = true;
        private bool _showPlayer = true;
        private bool _showBufferPreview = true;
        private bool _showHelp = false;

        private static GUIStyle _headerStyle;
        private static GUIStyle _sectionStyle;

        private bool _showPhysics = true;
        private bool _showOptimization = true;
        private bool _showPresets = true;

        private bool _showDualLayer = true;


        private static float _previewZoom = 0.25f;



        private const string PresetsFolder = "Assets/Fog_Simulation_Project/Fog_Shader/Presets";
        private string _newPresetName = "MyFogPreset";
        private int _selectedPresetIndex = 0;
        private readonly List<FogSimulationPreset> _presets = new List<FogSimulationPreset>();
        private string[] _presetNames = new string[0];
        // Open window
        [MenuItem("Window/Fog Simulation")]
        public static void Open()
        {
            var w = GetWindow<FogSimulationEditorWindow>("🌫 Fog Simulation");
            w.minSize = new Vector2(340, 500);
            w.Show();
        }
        // GUI
        private void OnGUI()
        {
            InitStyles();
            var feature = FindFogFeature();
            DrawHeader(feature);
            if (feature == null)
            {
                DrawNoFeatureWarning();
                return;
            }
            var s = feature.settings;
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            // ---- Global toggle ----
            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Fog Enabled", GUILayout.Width(100));
                bool newEnabled = EditorGUILayout.Toggle(s.enabled);
                if (newEnabled != s.enabled)
                {
                    Undo.RecordObject(feature, "Toggle Fog");
                    s.enabled = newEnabled;
                    EditorUtility.SetDirty(feature);
                }
            }
            EditorGUILayout.Space(6);
            // ---- Presets ----
            DrawSection("Presets", ref _showPresets, () =>
            {
                DrawPresetsSection(feature, s);
            }, feature);

            // ---- Sections ----
            DrawSection("Simulation", ref _showSimulation, () =>
            {
                s.simulationResolution = EditorGUILayout.IntSlider("Resolution", s.simulationResolution, 128, 512);
                s.curlStrength = EditorGUILayout.Slider("Curl Strength", s.curlStrength, 0f, 3f);
                s.trailRecoveryRate = EditorGUILayout.Slider("Trail Recovery", s.trailRecoveryRate, 0.02f, 2f);
                s.noiseDistortion = EditorGUILayout.Slider("Fluid Distortion", s.noiseDistortion, 0f, 1f);
            }, feature);

            DrawSection("Noise Texture", ref _showNoise, () =>
            {
                s.noiseTexture = (Texture2D)EditorGUILayout.ObjectField(
                    "Seamless Noise Tex", s.noiseTexture, typeof(Texture2D), false);
                s.noiseScale = EditorGUILayout.Slider("Noise Scale", s.noiseScale, 0.5f, 10f);
                s.noiseTiling = EditorGUILayout.Slider("Noise Tiling", s.noiseTiling, 0.5f, 10f);
                EditorGUILayout.HelpBox(
                    "No texture? The system uses procedural FBM automatically.", MessageType.Info);
            }, feature);

            DrawSection("Wind", ref _showWind, () =>
            {
                s.windDirection = EditorGUILayout.Vector2Field("Direction (XZ)", s.windDirection);
                s.windSpeed = EditorGUILayout.Slider("Speed", s.windSpeed, 0f, 5f);
            }, feature);

            DrawSection("Fog Appearance", ref _showAppearance, () =>
            {
                s.fogColor = EditorGUILayout.ColorField(new GUIContent("Fog Color (HDR)"),
                                       s.fogColor, true, false, true);
                s.fogDensity = EditorGUILayout.Slider("Density", s.fogDensity, 0f, 2.5f);
                s.fogThreshold = EditorGUILayout.Slider("Threshold", s.fogThreshold, 0f, 0.9f);
                s.fogContrast = EditorGUILayout.Slider("Contrast", s.fogContrast, 0.1f, 10f);
                s.windowFadeContrast = EditorGUILayout.Slider("Window Fade Contrast", s.windowFadeContrast, 0.1f, 10f);
                EditorGUILayout.HelpBox(
                "Contrast: global density curve (Beer-Lambert).\n" +
                "Window Fade Contrast: how sharply the Follow Player area fades at edges.",
                MessageType.Info);


                s.fogSoftEdge = EditorGUILayout.Slider("Soft Edge", s.fogSoftEdge, 0.05f, 1f);
                s.wakeRimStrength = EditorGUILayout.Slider("Wake Rim Pileup", s.wakeRimStrength, 0f, 2f);
            }, feature);

            DrawSection("Height Fog", ref _showHeight, () =>
            {
                s.useTerrainFog = EditorGUILayout.Toggle("Follow Terrain", s.useTerrainFog);
                s.fogNearDistance = EditorGUILayout.FloatField("Near Fade (m)", s.fogNearDistance);
                s.fogFarDistance = EditorGUILayout.FloatField("Far Cutoff (m)", s.fogFarDistance);
                EditorGUILayout.HelpBox(
                    s.useTerrainFog
                    ? "Fog sits on the terrain (depth-reconstructed). Floor Y is only the lower clamp."
                    : "Flat slab: Floor Y → Floor Y + Height.", MessageType.Info);

                s.fogFloorY = EditorGUILayout.FloatField("Floor Y (world)", s.fogFloorY);
                s.fogHeight = EditorGUILayout.Slider("Height Thickness", s.fogHeight, 0.2f, 20f);
                s.fogHeightFalloff = EditorGUILayout.Slider("Falloff Sharpness", s.fogHeightFalloff, 0.5f, 8f);

                s.heightFromDensity = EditorGUILayout.Slider("Height From Density", s.heightFromDensity, 0f, 1f);
                s.maxFogStep = EditorGUILayout.Slider("Max Fog Step (m)", s.maxFogStep, 0.1f, 2f);
                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("Volume Raymarching (Multi-Sample)", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    s.volumeSamples = EditorGUILayout.IntSlider("Samples", s.volumeSamples, 1, 16);
                    if (GUILayout.Button("4", GUILayout.Width(26))) s.volumeSamples = 4;
                    if (GUILayout.Button("8", GUILayout.Width(26))) s.volumeSamples = 8;
                    if (GUILayout.Button("16", GUILayout.Width(28))) s.volumeSamples = 16;
                }
                s.heightFalloffMode = (FogHeightFalloffMode)EditorGUILayout.EnumPopup("Vertical Curve", s.heightFalloffMode);
                s.parallaxStrength = EditorGUILayout.Slider("Parallax Strength", s.parallaxStrength, 0f, 2f);
                s.depthSoftness = EditorGUILayout.Slider("Depth Softness (m)", s.depthSoftness, 0.05f, 3f);
                s.enableSoftShadow = EditorGUILayout.Toggle("Soft Shadow", s.enableSoftShadow);
                if (s.enableSoftShadow)
                    s.softShadowStrength = EditorGUILayout.Slider("Shadow Strength", s.softShadowStrength, 0f, 1f);
            }, feature);

            DrawSection("World Coverage (XZ)", ref _showWorld, () =>
            {
                s.followPlayer = EditorGUILayout.Toggle("Follow Player (Hi-Res)", s.followPlayer);
                if (s.followPlayer)
                {
                    s.simulationAreaSize = EditorGUILayout.Slider("Area Size (m)", s.simulationAreaSize, 5f, 128f);
                    s.texelsPerMeter = EditorGUILayout.Slider("Texels per Meter", s.texelsPerMeter, 8f, 64f);
                    EditorGUILayout.CurveField("Density Curve", s.fogDensityCurve);
                    EditorGUILayout.HelpBox(
                        "X = densidad simulada (0=hueco, 1=lleno). Y = opacidad final.\n" +
                        "Curva en S: hueco desaparece rápido, fondo saturado.\n" +
                        "Curva baja a la izquierda: zonas grises se transparentan (lo que pedia con el heightmap).",
                        MessageType.Info);

                    s.useSimulationBoundsForFog = EditorGUILayout.Toggle("Use Sim Bounds for Fog Range", s.useSimulationBoundsForFog);
                    EditorGUILayout.HelpBox(
                        s.useSimulationBoundsForFog
                        ? "Fog range follows the simulation window (Area Size)."
                        : "Fog range uses fixed World Min/Max.", MessageType.Info);
                }
                else
                {
                    s.fogWorldMin = EditorGUILayout.Vector2Field("World Min (XZ)", s.fogWorldMin);
                    s.fogWorldMax = EditorGUILayout.Vector2Field("World Max (XZ)", s.fogWorldMax);

                    EditorGUILayout.HelpBox(
                        $"Coverage: {s.fogWorldMax.x - s.fogWorldMin.x:F0} x {s.fogWorldMax.y - s.fogWorldMin.y:F0} units",
                        MessageType.None);

                    if (GUILayout.Button("Set from Scene Terrain Bounds"))
                        AutoFitToTerrain(feature);
                }
            }, feature);

            DrawSection("Player Interaction", ref _showPlayer, () =>
            {
                s.playerRadiusUV = EditorGUILayout.Slider("Radius (UV)", s.playerRadiusUV, 0.005f, 0.25f);
                s.playerDisplacementStrength = EditorGUILayout.Slider("Push Strength", s.playerDisplacementStrength, 0f, 3f);
                s.jumpImpactStrength = EditorGUILayout.Slider("Jump Shockwave", s.jumpImpactStrength, 0f, 5f);
                EditorGUILayout.HelpBox(
                    "Player is auto-detected by tag \"Player\" (works in Edit & Play mode).", MessageType.Info);
            }, feature);

            DrawSection("Live Buffer & Player Mask", ref _showBufferPreview, () =>
            {
                DrawBufferPreview(feature, s);
            }, feature);

            DrawSection("Navier-Stokes Physics", ref _showPhysics, () =>
            {
                s.vorticityStrength = EditorGUILayout.Slider("Vorticity Confinement", s.vorticityStrength, 0f, 5f);
                s.pressureIterations = EditorGUILayout.IntSlider("Pressure Iterations", s.pressureIterations, 0, 32);
                s.divergenceStrength = EditorGUILayout.Slider("Divergence Source", s.divergenceStrength, 0f, 0.6f);
                EditorGUILayout.HelpBox(
                    "Pressure is warm-started between frames (no clear) so 4 iterations is usually enough.", MessageType.Info);
            }, feature);

            DrawSection("Dual Layer (Stacked Fog)", ref _showDualLayer, () =>
            {
                s.useDualLayer = EditorGUILayout.Toggle("Enable Dual Layer", s.useDualLayer);
                if (s.useDualLayer)
                {
                    s.upperLayerShear = EditorGUILayout.Slider("Upper Layer Shear", s.upperLayerShear, 1f, 2f);
                    s.upperLayerStrength = EditorGUILayout.Slider("Upper Layer Strength", s.upperLayerStrength, 0f, 1f);
                    s.layerBlendLow = EditorGUILayout.Slider("Blend Low (height)", s.layerBlendLow, 0f, 1f);
                    s.layerBlendHigh = EditorGUILayout.Slider("Blend High (height)", s.layerBlendHigh, 0f, 1f);
                    s.upperRecoveryMul = EditorGUILayout.Slider("Upper Recovery Mul", s.upperRecoveryMul, 0.5f, 3f);
                    EditorGUILayout.HelpBox(
                        "Two density fields at two heights. The upper layer advects faster (Shear) so puffs lean.\n" +
                        "Blend Low/High = height band where lower→upper crossfade.\n" +
                        "Strength = how much the upper layer contributes. Recovery Mul = upper refills faster.",
                        MessageType.Info);
                }
                else
                {
                    EditorGUILayout.HelpBox("Dual layer off: single-column fog (flat from the side).", MessageType.None);
                }
            }, feature);

            DrawSection("Optimization", ref _showOptimization, () =>
            {
                s.velocityResolution = EditorGUILayout.IntSlider("Vel/Pressure Res", s.velocityResolution, 64, 256);
                s.viewportLookAhead = EditorGUILayout.Slider("Viewport Look-Ahead", s.viewportLookAhead, 0f, 0.5f);
                s.useDistanceSampleLOD = EditorGUILayout.Toggle("Distance Sample LOD", s.useDistanceSampleLOD);
                s.halfResComposite = EditorGUILayout.Toggle("Half-Res Composite (4x)", s.halfResComposite);
                s.adaptiveSimulation = EditorGUILayout.Toggle("Adaptive Frame Skip", s.adaptiveSimulation);
                if (s.adaptiveSimulation)
                    s.frameBudgetMs = EditorGUILayout.Slider("Frame Budget (ms)", s.frameBudgetMs, 8f, 33f);

                s.debugMode = EditorGUILayout.IntSlider("Debug View", s.debugMode, 0, 5);
            }, feature);

            // ---- Quick actions ----
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Quick Actions", _headerStyle);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add FogController to Scene"))
                    AddFogControllerToScene();
                if (GUILayout.Button("Rebuild Buffers"))
                {
#if UNITY_EDITOR
                    feature.ForceRebuildPass();
#endif
                }
            }
            // ---- Help ----
            EditorGUILayout.Space(6);
            _showHelp = EditorGUILayout.Foldout(_showHelp, "Setup Guide", true);
            if (_showHelp)
            {
                EditorGUILayout.HelpBox(
                    "SETUP:\n" +
                    "1. Open your URP Renderer asset (Settings/PC_Renderer)\n" +
                    "2. Add Renderer Feature → Fog Simulation\n" +
                    "3. Assign shader FogSimulation/FlatFog (or leave auto)\n" +
                    "4. Add FogController.cs to any scene GameObject\n" +
                    "5. Tag your character capsule as 'Player'\n" +
                    "6. Adjust World Coverage to match terrain size\n\n" +
                    "OPTIONAL: Provide a seamless noise texture for richer look.\n",
                    MessageType.Info);
            }
            EditorGUILayout.EndScrollView();
            // Apply changes
            if (GUI.changed && feature != null)
                EditorUtility.SetDirty(feature);
        }
        // Helpers
        private void DrawHeader(FogSimulationFeature feature)
        {
            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("Fog Simulation System", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (feature != null)
                {
                    bool on = feature.settings.enabled;
                    string label = on ? "● ON" : "○ OFF";
                    GUIStyle style = new GUIStyle(EditorStyles.miniLabel)
                    {
                        normal = { textColor = on ? Color.green : Color.gray }
                    };
                    GUILayout.Label(label, style);
                }
            }
        }
        private void DrawNoFeatureWarning()
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.HelpBox(
                "FogSimulationFeature not found in any active URP Renderer.\n\n" +
                "Open your URP Renderer asset and add:\n" +
                "Renderer Features → (+) → Fog Simulation",
                MessageType.Warning);

            if (GUILayout.Button("Open PC_Renderer asset"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                    "Assets/Settings/PC_Renderer.asset");
                if (asset) Selection.activeObject = asset;
            }
        }
        private void DrawSection(string title, ref bool foldout, System.Action body, FogSimulationFeature feature)
        {
            EditorGUILayout.Space(4);
            foldout = EditorGUILayout.BeginFoldoutHeaderGroup(foldout, title);
            if (foldout)
            {
                EditorGUI.BeginChangeCheck();
                EditorGUI.indentLevel++;
                body();
                EditorGUI.indentLevel--;
                if (EditorGUI.EndChangeCheck())
                    EditorUtility.SetDirty(feature);
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private static FogSimulationFeature FindFogFeature()
        {
            var pipelineAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipelineAsset != null)
            {
                var renderers = pipelineAsset.rendererDataList;
                if (renderers != null)
                {
                    foreach (var renderer in renderers)
                    {
                        if (renderer == null) continue;
                        foreach (var feature in renderer.rendererFeatures)
                        {
                            if (feature is FogSimulationFeature fog)
                                return fog;
                        }
                    }
                }
            }
            string[] guids = AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets/Settings" });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (renderer == null) continue;
                foreach (var feature in renderer.rendererFeatures)
                {
                    if (feature is FogSimulationFeature fog)
                        return fog;
                }
            }

            return null;
        }
        private static void AutoFitToTerrain(FogSimulationFeature feature)
        {
            var terrain = Object.FindFirstObjectByType<Terrain>();
            if (terrain == null)
            {
                EditorUtility.DisplayDialog("Fog Simulation",
                    "No Terrain found in the active scene.", "OK");
                return;
            }

            TerrainData td = terrain.terrainData;
            Vector3 pos = terrain.GetPosition();
            feature.settings.fogWorldMin = new Vector2(pos.x, pos.z);
            feature.settings.fogWorldMax = new Vector2(pos.x + td.size.x, pos.z + td.size.z);
            feature.settings.fogFloorY = pos.y;

            EditorUtility.SetDirty(feature);
            Debug.Log($"[FogSimulation] Bounds set to {feature.settings.fogWorldMin} → {feature.settings.fogWorldMax}");
        }

        private static void AddFogControllerToScene()
        {
            var existing = Object.FindFirstObjectByType<FogController>();
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                Debug.Log("[FogSimulation] FogController already in scene.");
                return;
            }

            var go = new GameObject("FogController");
            go.AddComponent<FogController>();
            Undo.RegisterCreatedObjectUndo(go, "Add FogController");
            Selection.activeGameObject = go;
            Debug.Log("[FogSimulation] FogController added to scene.");
        }
        private static void DrawBufferPreview(FogSimulationFeature feature, FogSimulationSettings s)
        {
            if (feature.HasPlayer)
                EditorGUILayout.HelpBox(
                    $"Player: {feature.PlayerName}  |  UV: ({feature.LastPlayerUV.x:F3}, {feature.LastPlayerUV.y:F3})  |  Speed: {feature.LastPlayerSpeed:F2}",
                    MessageType.None);
            else
                EditorGUILayout.HelpBox("No Player detected! Tag your character as \"Player\".", MessageType.Warning);

            Texture tex = feature.DensityPreviewTexture;
            if (tex == null)
            {
                EditorGUILayout.HelpBox("Density buffer not ready (enter Play mode).", MessageType.Info);
                return;
            }

            _previewZoom = EditorGUILayout.Slider("Zoom (area player)", _previewZoom, 0.05f, 1f);

            float size = Mathf.Min(EditorGUIUtility.currentViewWidth - 50f, 260f);
            Rect rect = GUILayoutUtility.GetRect(size, size, GUILayout.ExpandWidth(false));
            rect.x += (EditorGUIUtility.currentViewWidth - size) * 0.5f - 10f;

            Vector2 pUV = feature.HasPlayer ? feature.LastPlayerUV : new Vector2(0.5f, 0.5f);
            float span = Mathf.Clamp(_previewZoom, 0.05f, 1f);
            Rect texRect = new Rect(pUV.x - span * 0.5f, pUV.y - span * 0.5f, span, span);
            GUI.DrawTextureWithTexCoords(rect, tex, texRect, false);

            Vector2 center = rect.center;
            float radiusUV = Mathf.Clamp(s.playerRadiusUV, 0.004f, 0.25f);
            float radiusPx = Mathf.Max((radiusUV / span) * rect.width, 2f);
            Handles.BeginGUI();
            Color prev = Handles.color;
            Handles.color = new Color(0.1f, 1f, 0.4f, 0.95f);
            Handles.DrawWireDisc(center, Vector3.forward, radiusPx);
            Handles.DrawSolidDisc(center, Vector3.forward, 2.5f);
            Handles.color = prev;
            Handles.EndGUI();

            EditorGUILayout.HelpBox("Zoom al área del player. Azul = niebla, negro = hueco/trail.", MessageType.None);
        }
        private void OnEnable() => RefreshPresets();
        private void OnFocus() => RefreshPresets();

        private void DrawPresetsSection(FogSimulationFeature feature, FogSimulationSettings s)
        {
            if (_presets.Count > 0)
            {
                _selectedPresetIndex = Mathf.Clamp(_selectedPresetIndex, 0, _presets.Count - 1);
                using (new EditorGUILayout.HorizontalScope())
                {
                    _selectedPresetIndex = EditorGUILayout.Popup("Preset", _selectedPresetIndex, _presetNames);
                    if (GUILayout.Button("Load", GUILayout.Width(48)))
                    {
                        if (_presets[_selectedPresetIndex] != null)
                        {
                            Undo.RecordObject(feature, "Apply Fog Preset");
                            _presets[_selectedPresetIndex].ApplyTo(s);
                            EditorUtility.SetDirty(feature);
                            GUI.changed = true;
                        }
                    }
                    if (GUILayout.Button("Update", GUILayout.Width(56)))
                    {
                        var targetPreset = _presets[_selectedPresetIndex];
                        if (targetPreset != null)
                        {
                            Undo.RecordObject(targetPreset, "Update Fog Preset");
                            targetPreset.CaptureFrom(s);
                            EditorUtility.SetDirty(targetPreset);
                            AssetDatabase.SaveAssets();
                        }
                    }
                    if (GUILayout.Button("↻", GUILayout.Width(24)))
                        RefreshPresets();
                }
            }
            else
            {
                EditorGUILayout.HelpBox("No presets saved yet. Name your current look below and click Save.", MessageType.Info);
            }

            EditorGUILayout.Space(3);
            using (new EditorGUILayout.HorizontalScope())
            {
                _newPresetName = EditorGUILayout.TextField("New Name", _newPresetName);
                if (GUILayout.Button("Save New", GUILayout.Width(80)))
                    SaveNewPreset(s);
            }
        }

        private void RefreshPresets()
        {
            _presets.Clear();
            string[] guids = AssetDatabase.FindAssets("t:FogSimulationPreset");
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var preset = AssetDatabase.LoadAssetAtPath<FogSimulationPreset>(path);
                if (preset != null)
                    _presets.Add(preset);
            }

            _presetNames = new string[_presets.Count];
            for (int i = 0; i < _presets.Count; i++)
                _presetNames[i] = _presets[i].name;
        }

        private void SaveNewPreset(FogSimulationSettings s)
        {
            string cleanName = string.IsNullOrWhiteSpace(_newPresetName) ? "FogPreset" : _newPresetName.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
                cleanName = cleanName.Replace(c, '_');

            EnsureFolderExists(PresetsFolder);
            string assetPath = AssetDatabase.GenerateUniqueAssetPath($"{PresetsFolder}/{cleanName}.asset");

            var preset = ScriptableObject.CreateInstance<FogSimulationPreset>();
            preset.CaptureFrom(s);
            AssetDatabase.CreateAsset(preset, assetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            RefreshPresets();
            _selectedPresetIndex = Mathf.Max(0, _presets.IndexOf(preset));
            Debug.Log($"[FogSimulation] Saved preset to {assetPath}");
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

        private static void InitStyles()
        {
            if (_headerStyle == null)
            {
                _headerStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 11,
                    padding = new RectOffset(2, 2, 4, 4)
                };
            }
        }
        private void OnInspectorUpdate() => Repaint();
    }
}