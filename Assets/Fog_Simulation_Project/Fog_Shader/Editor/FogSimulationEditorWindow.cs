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
        #region State
        private Vector2 _scroll;
        private bool _showPresets = true;
        private bool _showZones = true;
        private bool _showPaint = false;
        private bool _showSimulation = true;
        private bool _showNoise = true;
        private bool _showWind = true;
        private bool _showAppearance = true;
        private bool _showHeight = true;
        private bool _showWorld = true;
        private bool _showPlayer = true;
        private bool _showBufferPreview = true;
        private bool _showPhysics = true;
        private bool _showDualLayer = true;
        private bool _showOptimization = true;
        private bool _showHelp = false;

        private static GUIStyle _headerStyle;
        private static float _previewZoom = 0.25f;

        private const string PresetsFolder = "Assets/Fog_Simulation_Project/Fog_Shader/Presets";
        private string _newPresetName = "MyFogPreset";
        private string _newPaintMaskName = "FogPaintMask";
        private FogZoneShape _newZoneShape = FogZoneShape.Cylinder;
        private int _selectedPresetIndex = 0;
        private readonly List<FogSimulationPreset> _presets = new List<FogSimulationPreset>();
        private string[] _presetNames = new string[0];
        #endregion

        #region WindowLifecycle
        [MenuItem("Window/Fog Simulation")]
        public static void Open()
        {
            var w = GetWindow<FogSimulationEditorWindow>("Fog Simulation");
            w.minSize = new Vector2(360, 520);
            w.Show();
        }

        private void OnEnable()
        {
            RefreshPresets();
        }

        private void OnFocus()
        {
            RefreshPresets();
        }

        private void OnDisable()
        {
            FogPaintTool.EnsureUnhooked();
        }

        private void OnInspectorUpdate() => Repaint();
        #endregion

        #region MainGui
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

            DrawTopToggles(feature, s);

            DrawSection("Presets", ref _showPresets, () =>
            {
                DrawPresetsSection(feature, s);
            }, feature);

            DrawSection("Fog Zones", ref _showZones, () =>
            {
                DrawZonesSection(feature, s);
            }, feature);

            DrawSection("Paint Mask", ref _showPaint, () =>
            {
                DrawPaintControls(feature, s);
            }, feature);

            DrawSection("Simulation", ref _showSimulation, () =>
            {
                s.curlStrength = EditorGUILayout.Slider("Curl Strength", s.curlStrength, 0f, 3f);
                s.trailRecoveryRate = EditorGUILayout.Slider("Trail Recovery", s.trailRecoveryRate, 0.02f, 2f);
                s.noiseDistortion = EditorGUILayout.Slider("Fluid Distortion", s.noiseDistortion, 0f, 1f);
                s.fluidPersistence = EditorGUILayout.Slider("Fluid Persistence", s.fluidPersistence, 0f, 1f);
                s.ambientEddies = EditorGUILayout.Slider("Ambient Eddies", s.ambientEddies, 0f, 3f);
            }, feature);

            DrawSection("Noise Texture", ref _showNoise, () =>
            {
                s.noiseTexture = (Texture2D)EditorGUILayout.ObjectField("Seamless Noise Tex", s.noiseTexture, typeof(Texture2D), false);
                s.noiseScale = EditorGUILayout.Slider("Noise Scale", s.noiseScale, 0.5f, 10f);
                s.noiseTiling = EditorGUILayout.Slider("Noise Tiling", s.noiseTiling, 0.5f, 10f);
                s.billowStrength = EditorGUILayout.Slider("Billow Strength", s.billowStrength, 0f, 1f);
                s.turbulenceSpeed = EditorGUILayout.Slider("Turbulence Speed", s.turbulenceSpeed, 0f, 3f);
                EditorGUILayout.HelpBox("No texture? The system uses procedural FBM automatically.", MessageType.Info);
            }, feature);

            DrawSection("Wind", ref _showWind, () =>
            {
                s.windDirection = EditorGUILayout.Vector2Field("Direction (XZ)", s.windDirection);
                s.windSpeed = EditorGUILayout.Slider("Speed", s.windSpeed, 0f, 5f);
            }, feature);

            DrawSection("Fog Appearance", ref _showAppearance, () =>
            {
                s.fogColor = EditorGUILayout.ColorField(new GUIContent("Fog Color (HDR)"), s.fogColor, true, false, true);
                s.fogDensity = EditorGUILayout.Slider("Density", s.fogDensity, 0f, 2.5f);
                s.fogThreshold = EditorGUILayout.Slider("Clearings (Threshold)", s.fogThreshold, 0f, 0.9f);
                s.fogContrast = EditorGUILayout.Slider("Contrast", s.fogContrast, 0.1f, 10f);
                s.windowFadeContrast = EditorGUILayout.Slider("Window Fade Contrast", s.windowFadeContrast, 0.1f, 10f);
                s.fogSoftEdge = EditorGUILayout.Slider("Soft Edge", s.fogSoftEdge, 0.05f, 1f);
                s.wakeRimStrength = EditorGUILayout.Slider("Wake Rim Pileup", s.wakeRimStrength, 0f, 2f);
            }, feature);

            DrawSection("Height Fog", ref _showHeight, () =>
            {
                s.fogNearDistance = EditorGUILayout.FloatField("Near Fade (m)", s.fogNearDistance);
                s.fogFarDistance = EditorGUILayout.FloatField("Far Cutoff (m)", s.fogFarDistance);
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
                    s.fogDensityCurve = EditorGUILayout.CurveField("Density Curve", s.fogDensityCurve);
                    s.useSimulationBoundsForFog = EditorGUILayout.Toggle("Use Sim Bounds for Fog Range", s.useSimulationBoundsForFog);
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
                EditorGUILayout.HelpBox("Player is auto-detected by tag \"Player\".", MessageType.Info);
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
                }
            }, feature);

            DrawSection("Optimization", ref _showOptimization, () =>
            {
                s.playModeFrameLimit = EditorGUILayout.IntSlider("Play Mode FPS Limit (0 = off)", s.playModeFrameLimit, 0, 240);
                s.simulationRate = EditorGUILayout.IntSlider("Simulation Rate (Hz)", s.simulationRate, 20, 120);
                s.velocityResolution = EditorGUILayout.IntSlider("Vel/Pressure Res", s.velocityResolution, 64, 256);
                s.viewportLookAhead = EditorGUILayout.Slider("Viewport Look-Ahead", s.viewportLookAhead, 0f, 0.5f);
                s.useDistanceSampleLOD = EditorGUILayout.Toggle("Distance Sample LOD", s.useDistanceSampleLOD);
                s.halfResComposite = EditorGUILayout.Toggle("Half-Res Composite (4x)", s.halfResComposite);
                s.adaptiveSimulation = EditorGUILayout.Toggle("Adaptive Frame Skip", s.adaptiveSimulation);
                if (s.adaptiveSimulation)
                    s.frameBudgetMs = EditorGUILayout.Slider("Frame Budget (ms)", s.frameBudgetMs, 8f, 33f);
                s.debugMode = EditorGUILayout.IntSlider("Debug View", s.debugMode, 0, 5);
            }, feature);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Quick Actions", _headerStyle);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add FogController"))
                    AddFogControllerToScene();
                if (GUILayout.Button("Rebuild Buffers"))
                    feature.ForceRebuildPass();
            }

            EditorGUILayout.Space(6);
            _showHelp = EditorGUILayout.Foldout(_showHelp, "Setup Guide", true);
            if (_showHelp)
            {
                EditorGUILayout.HelpBox(
                    "1. Open your URP Renderer asset and add Renderer Feature: Fog Simulation\n" +
                    "2. Add FogController.cs to any scene GameObject\n" +
                    "3. Tag your character as 'Player'\n" +
                    "4. Use Fog Zones, Paint Mode, to control fog areas.\n" +
                    "5. Enable Use Bounds as Collider on a zone to hold its fog inside.",
                    MessageType.Info);
            }

            EditorGUILayout.EndScrollView();

            if (GUI.changed && feature != null)
                EditorUtility.SetDirty(feature);
        }

        private void DrawTopToggles(FogSimulationFeature feature, FogSimulationSettings s)
        {
            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Fog Enabled", GUILayout.Width(110));
                bool newEnabled = EditorGUILayout.Toggle(s.enabled, GUILayout.Width(28));
                if (newEnabled != s.enabled)
                {
                    Undo.RecordObject(feature, "Toggle Fog");
                    s.enabled = newEnabled;
                    EditorUtility.SetDirty(feature);
                }

                GUILayout.FlexibleSpace();

                bool newPaint = GUILayout.Toggle(FogPaintTool.Enabled, "Enable Paint Mode", EditorStyles.miniButton, GUILayout.Width(140));
                if (newPaint != FogPaintTool.Enabled)
                {
                    FogPaintTool.SetEnabled(newPaint, feature);
                    if (newPaint)
                    {
                        _showPaint = true;
                        s.enablePaintMask = true;
                        EditorUtility.SetDirty(feature);
                    }
                }
            }

            bool editSim = EditorGUILayout.Toggle("Simulate in Edit Mode", s.simulateInEditMode);
            if (editSim != s.simulateInEditMode)
            {
                Undo.RecordObject(feature, "Toggle Edit Mode Fog");
                s.simulateInEditMode = editSim;
                EditorUtility.SetDirty(feature);
                SceneView.RepaintAll();
            }
            EditorGUILayout.Space(6);
        }
        #endregion

        #region Fase1Sections
        private void DrawZonesSection(FogSimulationFeature feature, FogSimulationSettings s)
        {
            s.useZones = EditorGUILayout.Toggle("Use Fog Zones", s.useZones);
            s.zoneViewDistance = EditorGUILayout.Slider("Zone View Distance (m)", s.zoneViewDistance, 20f, 1000f);
            if (!s.useZones && FogZone.Active.Count > 0)
                EditorGUILayout.HelpBox("The scene has zones but Use Fog Zones is off.", MessageType.Warning);

            using (new EditorGUILayout.HorizontalScope())
            {
                _newZoneShape = (FogZoneShape)EditorGUILayout.EnumPopup(_newZoneShape);
                if (GUILayout.Button("Add Fog Zone"))
                {
                    AddFogZoneToScene(s, _newZoneShape);
                    s.useZones = true;
                    EditorUtility.SetDirty(feature);
                }
                if (GUILayout.Button("Select All", GUILayout.Width(80)) && FogZone.Active.Count > 0)
                {
                    var arr = new Object[FogZone.Active.Count];
                    for (int i = 0; i < FogZone.Active.Count; i++)
                        arr[i] = FogZone.Active[i].gameObject;
                    Selection.objects = arr;
                }
            }

            FogZone toRemove = null;
            for (int i = 0; i < FogZone.Active.Count; i++)
            {
                FogZone z = FogZone.Active[i];
                if (z == null) continue;

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(z.name, EditorStyles.boldLabel);
                        if (GUILayout.Button("Focus", GUILayout.Width(48)))
                        {
                            Selection.activeGameObject = z.gameObject;
                            if (SceneView.lastActiveSceneView != null)
                                SceneView.lastActiveSceneView.Frame(z.GetWorldBounds(), false);
                        }
                        if (GUILayout.Button("X", GUILayout.Width(24)))
                            toRemove = z;
                    }
                    FogZoneEditor.DrawZoneFields(z, false);
                }
            }

            if (toRemove != null)
            {
                Undo.DestroyObjectImmediate(toRemove.gameObject);
                GUIUtility.ExitGUI();
            }

            if (s.useZones && feature.ZoneMapPreviewTexture != null)
            {
                EditorGUILayout.Space(4);
                DrawSmallPreview("Zone Map (R=Dens G=H B=ID A=Mask)", feature.ZoneMapPreviewTexture);
            }
        }

        private void DrawPaintControls(FogSimulationFeature feature, FogSimulationSettings s)
        {
            s.enablePaintMask = EditorGUILayout.Toggle("Use Paint Mask", s.enablePaintMask);

            bool paintToggle = EditorGUILayout.Toggle("Paint Mode Active", FogPaintTool.Enabled);
            if (paintToggle != FogPaintTool.Enabled)
            {
                FogPaintTool.SetEnabled(paintToggle, feature);
                if (paintToggle) s.enablePaintMask = true;
            }

            DrawFollowTerrain(feature, s);

            s.paintTargetTag = EditorGUILayout.TextField("Paint Target Tag", s.paintTargetTag);
            if (!string.IsNullOrWhiteSpace(s.paintTargetTag) && !FogPaintTool.TagExists(s.paintTargetTag))
            {
                EditorGUILayout.HelpBox($"Tag \"{s.paintTargetTag}\" does not exist in Project Settings.", MessageType.Warning);
                if (GUILayout.Button($"Create Tag \"{s.paintTargetTag}\""))
                    FogPaintTool.EnsureTag(s.paintTargetTag);
            }

            else if (!string.IsNullOrWhiteSpace(s.paintTargetTag) && GameObject.FindWithTag(s.paintTargetTag) == null)
            {
                Terrain terrain = Object.FindFirstObjectByType<Terrain>();
                EditorGUILayout.HelpBox($"No object in the scene is tagged \"{s.paintTargetTag}\", so the brush has nothing to paint on.", MessageType.Warning);
                if (terrain != null && GUILayout.Button($"Tag \"{terrain.name}\" as \"{s.paintTargetTag}\""))
                    FogPaintTool.AssignTag(terrain.gameObject, s.paintTargetTag);
            }

            FogPaintTool.Mode = (FogPaintMode)EditorGUILayout.EnumPopup("Brush Mode", FogPaintTool.Mode);
            FogPaintTool.BrushSizeMeters = EditorGUILayout.Slider("Brush Size (m)", FogPaintTool.BrushSizeMeters, 0.5f, 40f);
            FogPaintTool.BrushOpacity = EditorGUILayout.Slider("Brush Opacity", FogPaintTool.BrushOpacity, 0.05f, 1f);
            FogPaintTool.BrushHardness = EditorGUILayout.Slider("Brush Hardness", FogPaintTool.BrushHardness, 0f, 0.99f);
            if (FogPaintTool.Mode == FogPaintMode.Density)
            {
                FogPaintTool.BrushDensity = EditorGUILayout.Slider("Density Multiplier", FogPaintTool.BrushDensity, 0f, FogPaintTool.MaxDensity);
                EditorGUILayout.HelpBox("1 is the normal density. Above 1 thickens the fog under the brush, below 1 thins it.", MessageType.Info);
            }

            if (FogPaintTool.Mode == FogPaintMode.Add && FogPaintTool.IsMaskFull(s.paintMaskAsset))
            {
                EditorGUILayout.HelpBox("The mask is already full, so Add changes nothing. Empty it to paint fog from zero, or use Erase.", MessageType.Warning);
                if (GUILayout.Button("Empty Mask and Paint from Zero"))
                    FogPaintTool.FillPaintMask(s.paintMaskAsset, 0f);
            }

            EditorGUILayout.Space(3);
            Texture2D prevAsset = s.paintMaskAsset;
            s.paintMaskAsset = (Texture2D)EditorGUILayout.ObjectField("Paint Mask Asset", s.paintMaskAsset, typeof(Texture2D), false);
            if (prevAsset != s.paintMaskAsset)
                FogSimulationPass.MarkPaintMaskDirty();

            s.paintResolution = EditorGUILayout.IntPopup("Asset Resolution", s.paintResolution >= 768 ? 1024 : 512, new[] { "512", "1024" }, new[] { 512, 1024 });

            using (new EditorGUILayout.HorizontalScope())
            {
                _newPaintMaskName = EditorGUILayout.TextField("New Asset", _newPaintMaskName);
                if (GUILayout.Button("Create", GUILayout.Width(64)))
                {
                    s.paintMaskAsset = FogPaintTool.CreatePaintMaskAsset(s, s.paintResolution, _newPaintMaskName, 0f);
                    s.enablePaintMask = true;
                    EditorUtility.SetDirty(feature);
                }
            }

            s.paintWorldMin = EditorGUILayout.Vector2Field("Paint Min (XZ)", s.paintWorldMin);
            s.paintWorldMax = EditorGUILayout.Vector2Field("Paint Max (XZ)", s.paintWorldMax);

            float paintTexel = (s.paintWorldMax.x - s.paintWorldMin.x) / (s.paintMaskAsset != null ? s.paintMaskAsset.width : s.paintResolution);
            EditorGUILayout.LabelField($"Detail: {paintTexel:F2} m per texel", EditorStyles.miniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Fit to Ground"))
                {
                    FogPaintTool.FitPaintBoundsToTargets(s);
                    EditorUtility.SetDirty(feature);
                    EditorApplication.delayCall += () => FogReliefBaker.BakeIfNeeded(feature);
                }
                if (GUILayout.Button("Fit to Zones") && FogPaintTool.FitPaintBoundsToZones(s))
                {
                    EditorUtility.SetDirty(feature);
                    EditorApplication.delayCall += () => FogReliefBaker.BakeIfNeeded(feature);
                }
                if (GUILayout.Button("Fill 1"))
                    FogPaintTool.FillPaintMask(s.paintMaskAsset, 1f);
                if (GUILayout.Button("Clear 0"))
                    FogPaintTool.FillPaintMask(s.paintMaskAsset, 0f);
            }

            bool prevSmooth = s.smoothPaintEdges;
            s.smoothPaintEdges = EditorGUILayout.Toggle("Smooth Edges (Gaussian)", s.smoothPaintEdges);
            if (s.smoothPaintEdges)
            {
                float prevRad = s.paintSmoothRadius;
                s.paintSmoothRadius = EditorGUILayout.Slider("Smooth Radius", s.paintSmoothRadius, 0.5f, 4f);
                if (!Mathf.Approximately(prevRad, s.paintSmoothRadius) || prevSmooth != s.smoothPaintEdges)
                    FogSimulationPass.MarkPaintMaskDirty();
            }

            if (s.paintMaskAsset != null)
            {
                EditorGUILayout.Space(4);
                Texture preview = feature.PaintMaskPreviewTexture != null ? feature.PaintMaskPreviewTexture : s.paintMaskAsset;
                DrawSmallPreview("Paint Mask Preview", preview);
            }
        }

        private static void DrawFollowTerrain(FogSimulationFeature feature, FogSimulationSettings s)
        {
            bool follow = EditorGUILayout.Toggle(new GUIContent("Follow Terrain", "Warps the fog so it rests on the relief of the painted ground."), s.useTerrainFog);
            if (follow != s.useTerrainFog)
                FogPaintTool.SetFollowTerrain(feature, follow);
            if (!s.useTerrainFog || s.paintMaskAsset == null) return;

            bool current = FogReliefBaker.IsCurrent(s);
            if (!current)
                EditorGUILayout.HelpBox("The relief does not match this paint area yet. Bake it to warp the fog over the ground.", MessageType.Warning);
            else if (s.reliefMaxY - s.reliefMinY < 0.01f)
                EditorGUILayout.HelpBox($"No relief was found on objects tagged \"{s.paintTargetTag}\".", MessageType.Warning);
            else
                EditorGUILayout.LabelField($"Relief: {s.reliefMinY:F1} m to {s.reliefMaxY:F1} m", EditorStyles.miniLabel);

            if (GUILayout.Button(current ? "Rebake Relief" : "Bake Relief"))
                EditorApplication.delayCall += () => FogReliefBaker.Bake(feature);
        }

        private static void DrawSmallPreview(string label, Texture tex)
        {
            EditorGUILayout.LabelField(label, EditorStyles.miniLabel);
            float size = Mathf.Min(EditorGUIUtility.currentViewWidth - 70f, 150f);
            Rect rect = GUILayoutUtility.GetRect(size, size, GUILayout.ExpandWidth(false));
            rect.x += (EditorGUIUtility.currentViewWidth - size) * 0.5f - 12f;
            EditorGUI.DrawPreviewTexture(rect, tex, null, ScaleMode.ScaleToFit);
        }

        private static void AddFogZoneToScene(FogSimulationSettings s, FogZoneShape shape)
        {
            Vector3 spawnPos = new Vector3(0f, s.fogFloorY, 0f);
            SceneView view = SceneView.lastActiveSceneView;
            if (view != null)
            {
                Transform cam = view.camera.transform;
                if (Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, 2000f, ~0, QueryTriggerInteraction.Ignore))
                    spawnPos = hit.point;
                else
                    spawnPos = new Vector3(view.pivot.x, s.fogFloorY, view.pivot.z);
            }

            var go = new GameObject($"FogZone_{FogZone.Active.Count + 1}");
            go.transform.position = spawnPos;
            var zone = go.AddComponent<FogZone>();
            zone.minHeight = 0f;
            zone.maxHeight = Mathf.Max(s.fogHeight, 2f);
            zone.SetShape(shape);

            Undo.RegisterCreatedObjectUndo(go, "Add Fog Zone");
            Selection.activeGameObject = go;
        }
        #endregion

        #region Helpers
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
                    string label = on ? "ON" : "OFF";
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
                "FogSimulationFeature not found in any active URP Renderer.\n" +
                "Open your URP Renderer asset and add Renderer Features -> Fog Simulation.",
                MessageType.Warning);

            if (GUILayout.Button("Open PC_Renderer asset"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/PC_Renderer.asset");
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
            if (pipelineAsset != null && pipelineAsset.rendererDataList != null)
            {
                foreach (var renderer in pipelineAsset.rendererDataList)
                {
                    if (renderer == null) continue;
                    foreach (var feature in renderer.rendererFeatures)
                    {
                        if (feature is FogSimulationFeature fog)
                            return fog;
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
                EditorUtility.DisplayDialog("Fog Simulation", "No Terrain found in the active scene.", "OK");
                return;
            }

            TerrainData td = terrain.terrainData;
            Vector3 pos = terrain.GetPosition();
            feature.settings.fogWorldMin = new Vector2(pos.x, pos.z);
            feature.settings.fogWorldMax = new Vector2(pos.x + td.size.x, pos.z + td.size.z);
            feature.settings.fogFloorY = pos.y;
            EditorUtility.SetDirty(feature);
        }

        private static void AddFogControllerToScene()
        {
            var existing = Object.FindFirstObjectByType<FogController>();
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                return;
            }

            var go = new GameObject("FogController");
            go.AddComponent<FogController>();
            Undo.RegisterCreatedObjectUndo(go, "Add FogController");
            Selection.activeGameObject = go;
        }

        private static void DrawBufferPreview(FogSimulationFeature feature, FogSimulationSettings s)
        {
            if (feature.HasPlayer)
                EditorGUILayout.HelpBox(
                    $"Player: {feature.PlayerName} | UV: ({feature.LastPlayerUV.x:F3}, {feature.LastPlayerUV.y:F3}) | Speed: {feature.LastPlayerSpeed:F2}",
                    MessageType.None);
            else
                EditorGUILayout.HelpBox("No Player detected. The fog runs without interaction. Tag your character as \"Player\" to push it.", MessageType.Info);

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
        }
        #endregion

        #region Presets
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
                            FogSimulationPass.MarkPaintMaskDirty();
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
                    if (GUILayout.Button("R", GUILayout.Width(24)))
                        RefreshPresets();
                }
            }
            else
            {
                EditorGUILayout.HelpBox("No presets saved yet.", MessageType.Info);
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
        #endregion
    }
}
