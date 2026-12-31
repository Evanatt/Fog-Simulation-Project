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
        private bool _goToScene;
        private string _newProfileName = string.Empty;
        private string _profileSceneName;
        private bool _profileOwnMaps = true;
        private bool _showZones = true;
        private bool _showPaint = false;
        private bool _showWalls = true;
        private bool _showLight = true;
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

        private static GUIStyle _headerStyle;
        private static float _previewZoom = 0.25f;

        private const string PresetsFolder = "Assets/Fog_Simulation_Project/Fog_Shader/Presets";
        private string _newPresetName = "MyFogPreset";
        private string _newPaintMaskName = "FogPaintMask";
        private FogZoneShape _newZoneShape = FogZoneShape.Cylinder;
        private int _selectedPresetIndex = 0;
        private readonly List<FogSimulationPreset> _presets = new List<FogSimulationPreset>();
        private string[] _presetScenes = new string[0];
        private DefaultAsset _presetFolder;
        #endregion

        #region WindowLifecycle
        [MenuItem("Window/Fog Simulation")]
        public static void Open()
        {
            var w = GetWindow<FogSimulationEditorWindow>("Fog Simulation");
            w.minSize = new Vector2(360, 520);
            w.Show();
        }

        public static void OpenPaint()
        {
            Open();
            var window = GetWindow<FogSimulationEditorWindow>();
            window._showPaint = true;
            window._goToScene = true;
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

            DrawSection("Look Presets", ref _showPresets, () =>
            {
                DrawPresetsSection(feature, s);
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

            DrawSection("Light Reaction", ref _showLight, () =>
            {
                DrawLightSection(s);
            }, feature);

            DrawSection("Height Fog", ref _showHeight, () =>
            {
                using (new EditorGUI.DisabledScope(s.UsesAreas))
                {
                    s.fogNearDistance = EditorGUILayout.FloatField("Near Fade (m)", s.fogNearDistance);
                    s.fogFarDistance = EditorGUILayout.FloatField("Far Cutoff (m)", s.fogFarDistance);
                }
                if (s.UsesAreas)
                    EditorGUILayout.LabelField("Fog Zones and painted fog use View Distance, in Paint Mask.", EditorStyles.wordWrappedMiniLabel);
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
            if (GUILayout.Button("Open Quick Setup and Guide"))
                FogSetupWindow.Open();

            EditorGUILayout.Space(14);
            Rect sceneStart = EditorGUILayout.GetControlRect(false, 1f);
            EditorGUI.DrawRect(sceneStart, new Color(0.5f, 0.5f, 0.5f, 0.5f));
            EditorGUILayout.LabelField("This Scene", _headerStyle);
            EditorGUILayout.LabelField("Zones, walls and paint belong to each scene, so presets do not change them.", EditorStyles.wordWrappedMiniLabel);
            DrawSceneProfile(feature);

            DrawSection("Fog Zones", ref _showZones, () =>
            {
                DrawZonesSection(feature, s);
            }, feature);

            DrawSection("Walls & Collisions", ref _showWalls, () =>
            {
                DrawWallsSection(feature, s);
            }, feature);

            DrawSection("Paint Mask", ref _showPaint, () =>
            {
                DrawPaintControls(feature, s);
            }, feature);

            EditorGUILayout.EndScrollView();
            if (_goToScene && Event.current.type == EventType.Repaint)
            {
                _scroll.y = sceneStart.y;
                _goToScene = false;
                Repaint();
            }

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
                if (GUILayout.Button("Go to This Scene", EditorStyles.miniButton, GUILayout.Width(110)))
                    _goToScene = true;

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
            bool useZones = EditorGUILayout.Toggle(new GUIContent("Use Fog Zones", "Turning this off also turns off the zone objects in the scene. Turning it on brings back the ones it turned off."), s.useZones);
            if (useZones != s.useZones)
            {
                FogZoneActions.SetEnabled(feature, useZones);
                GUIUtility.ExitGUI();
            }

            int paused = FogZoneActions.PausedCount;
            s.zoneBlendDistance = EditorGUILayout.Slider(new GUIContent("Blend Distance (m)", "Where zones or painted fog overlap, their height and density change gradually over this distance."), s.zoneBlendDistance, 0f, 10f);
            if (!s.useZones && paused > 0)
                EditorGUILayout.HelpBox($"{paused} zone objects are off. They come back when you turn on Use Fog Zones.", MessageType.None);
            if (!s.useZones && FogZone.Active.Count > 0)
            {
                EditorGUILayout.HelpBox("Use Fog Zones is off, but some zone objects are still on. They have no effect.", MessageType.Warning);
                if (GUILayout.Button("Turn Off Zone Objects")) FogZoneActions.SetEnabled(feature, false);
            }
            if (s.useZones && paused > 0)
            {
                EditorGUILayout.HelpBox($"{paused} zone objects are still off in this scene.", MessageType.Warning);
                if (GUILayout.Button("Turn On Zone Objects")) FogZoneActions.SetEnabled(feature, true);
            }

            int mixedWind = s.useZones ? FogZoneActions.CountMixedWind(s) : 0;
            if (mixedWind > 0)
            {
                EditorGUILayout.HelpBox($"{mixedWind} zones touch other fog but do not use the global wind, so the join will be visible.", MessageType.Warning);
                if (GUILayout.Button("Use Global Wind Where Fog Joins")) FogZoneActions.UseGlobalWind(s);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                _newZoneShape = (FogZoneShape)EditorGUILayout.EnumPopup(_newZoneShape);
                if (GUILayout.Button("Add Fog Zone"))
                {
                    if (!s.useZones) FogZoneActions.SetEnabled(feature, true);
                    AddFogZoneToScene(s, _newZoneShape);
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
                DrawSmallPreview("Zone Map (R=Density G=Top B=Base A=Mask)", feature.ZoneMapPreviewTexture);
            }
        }

        private static readonly GUIContent[] s_PaintBlendLabels =
        {
            new GUIContent("Merge with Zones"), new GUIContent("Only Inside Zones"), new GUIContent("Cut Out of Zones")
        };

        private static void DrawViewDistance(FogSimulationSettings s)
        {
            s.viewDistance = EditorGUILayout.Slider(
                new GUIContent("View Distance (m)", "How far zones and painted fog are drawn. They fade out over the last part of it."), s.viewDistance, 20f, 1000f);
        }

        private static void DrawPaintBlend(FogSimulationFeature feature, FogSimulationSettings s)
        {
            if (!s.useZones) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                s.paintBlend = (FogPaintBlend)EditorGUILayout.Popup(
                    new GUIContent("With Fog Zones", "How the paint and the Fog Zones share the scene."), (int)s.paintBlend, s_PaintBlendLabels);
                string help = s.paintBlend == FogPaintBlend.Merge ? "There is fog in the zones and also where you paint. Painted density changes both."
                    : s.paintBlend == FogPaintBlend.OnlyInsideZones ? "There is fog only where a zone and the paint overlap."
                    : "The paint removes fog from the zones, for example to open a path.";
                EditorGUILayout.LabelField(help, EditorStyles.wordWrappedMiniLabel);
                if (s.paintBlend == FogPaintBlend.Merge)
                    s.zoneBlendDistance = EditorGUILayout.Slider(new GUIContent("Blend Distance (m)", "Where the paint meets a zone, height and density change gradually over this distance."), s.zoneBlendDistance, 0f, 10f);

                FogPaintTool.LimitToZones = EditorGUILayout.Toggle(new GUIContent("Paint Only in Zones", "The brush does not go past the edges of the Fog Zones. Useful to paint density inside them."), FogPaintTool.LimitToZones);
                if (FogPaintLayers.HasTextures(s) && !FogZoneActions.PaintCoversZones(s))
                {
                    EditorGUILayout.HelpBox("Part of a zone is outside the paint area, so the brush cannot reach it.", MessageType.Warning);
                    if (GUILayout.Button("Grow Paint Area to Cover the Zones"))
                    {
                        Undo.RecordObject(feature, "Grow Fog Paint Area");
                        FogPaintTool.GrowPaintAreaToZones(s);
                        EditorUtility.SetDirty(feature);
                        EditorApplication.delayCall += () => FogReliefBaker.BakeIfNeeded(feature);
                    }
                }
            }
        }

        private void DrawSceneProfile(FogSimulationFeature feature)
        {
            FogController controller = FogSceneProfiles.FindController(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            FogSceneProfile current = controller != null ? controller.sceneProfile : null;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var picked = (FogSceneProfile)EditorGUILayout.ObjectField(
                    new GUIContent("Scene Profile", "Stores Fog Zones, walls and paint settings. It loads with the scene, also in the build."), current, typeof(FogSceneProfile), false);
                if (picked != current)
                {
                    EditorApplication.delayCall += () =>
                    {
                        if (picked != null) FogSceneProfiles.Load(picked, feature);
                        else FogSceneProfiles.Unlink();
                        Repaint();
                    };
                }

                if (current != null)
                {
                    EditorGUILayout.LabelField("This profile updates when you save the scene.", EditorStyles.wordWrappedMiniLabel);
                    if (GUILayout.Button("Save Profile Now")) FogSceneProfiles.Save(current, feature);
                }
                else
                {
                    EditorGUILayout.LabelField("Without a profile, all your scenes share the same zones, walls and paint settings.", EditorStyles.wordWrappedMiniLabel);
                }

                string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                if (_profileSceneName != sceneName)
                {
                    _profileSceneName = sceneName;
                    _newProfileName = $"{sceneName}_Fog";
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    _newProfileName = EditorGUILayout.TextField("New Profile", _newProfileName);
                    if (GUILayout.Button("Save New", GUILayout.Width(80)))
                    {
                        string profileName = _newProfileName;
                        bool ownMaps = _profileOwnMaps;
                        EditorApplication.delayCall += () => FogSceneProfiles.SaveNew(profileName, feature, ownMaps);
                    }
                }
                _profileOwnMaps = EditorGUILayout.Toggle(new GUIContent("Copy Paint and Walls", "The new profile gets its own copy of the paint and the detected walls. If off, it shares them with the current one."), _profileOwnMaps);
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

            FogPaintLayers.Draw(feature);
            DrawViewDistance(s);
            DrawPaintBlend(feature, s);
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

            if (FogPaintTool.Mode == FogPaintMode.Color)
            {
                FogPaintTool.BrushColor = EditorGUILayout.ColorField(new GUIContent("Brush Color"), FogPaintTool.BrushColor, true, false, false);
                EditorGUILayout.HelpBox("Changes the color of the fog that is already there. If the stroke starts where there is none, it also adds fog. Press C in the Scene view to pick the color under the brush.", MessageType.Info);
            }

            if (FogPaintTool.Mode == FogPaintMode.Erase)
            {
                FogPaintTool.EraseTarget = (FogEraseTarget)EditorGUILayout.EnumPopup(new GUIContent("Erases", "Only Color keeps the fog and brings back its natural color."), FogPaintTool.EraseTarget);
                if (FogPaintTool.EraseTarget == FogEraseTarget.OnlyColor)
                    EditorGUILayout.HelpBox("The fog stays. A Fog Zone that is turned on still shows its own color.", MessageType.Info);
            }

            if (FogPaintTool.Mode == FogPaintMode.Smooth)
                FogPaintTool.SmoothColor = EditorGUILayout.Toggle(new GUIContent("Smooth Color Too", "The Smooth brush also mixes the painted colors, and the Fog Zone colors if the layer includes them."), FogPaintTool.SmoothColor);

            if (FogPaintTool.Mode == FogPaintMode.Add && FogPaintTool.IsMaskFull(s.ActivePaintMask))
            {
                EditorGUILayout.HelpBox("The mask is already full, so Add changes nothing. Empty it to paint fog from zero, or use Erase.", MessageType.Warning);
                if (GUILayout.Button("Empty Mask and Paint from Zero"))
                    FogPaintTool.FillPaintMask(s.ActivePaintMask, 0f);
            }

            EditorGUILayout.Space(3);
            DrawLayerTextures(feature, s);
            DrawLayerColors(feature, s);

            s.paintResolution = EditorGUILayout.IntPopup("Asset Resolution", s.paintResolution >= 768 ? 1024 : 512, new[] { "512", "1024" }, new[] { 512, 1024 });

            using (new EditorGUILayout.HorizontalScope())
            {
                _newPaintMaskName = EditorGUILayout.TextField("New Asset", _newPaintMaskName);
                if (GUILayout.Button("Create", GUILayout.Width(64)))
                {
                    Undo.RecordObject(feature, "Create Fog Paint Mask");
                    s.ActivePaintMask = FogPaintTool.CreatePaintMaskAsset(s, s.paintResolution, _newPaintMaskName, 0f);
                    s.enablePaintMask = true;
                    EditorUtility.SetDirty(feature);
                }
            }

            s.paintWorldMin = EditorGUILayout.Vector2Field("Paint Min (XZ)", s.paintWorldMin);
            s.paintWorldMax = EditorGUILayout.Vector2Field("Paint Max (XZ)", s.paintWorldMax);

            float paintTexel = (s.paintWorldMax.x - s.paintWorldMin.x) / (s.ActivePaintMask != null ? s.ActivePaintMask.width : s.paintResolution);
            EditorGUILayout.LabelField($"Detail: {paintTexel:F2} m per texel", EditorStyles.miniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Fit to Ground"))
                {
                    Undo.RecordObject(feature, "Fit Fog Paint Area");
                    Vector2 oldMin = s.paintWorldMin;
                    Vector2 oldMax = s.paintWorldMax;
                    FogPaintTool.FitPaintBoundsToTargets(s);
                    Vector2 newMin = s.paintWorldMin;
                    Vector2 newMax = s.paintWorldMax;
                    s.paintWorldMin = oldMin;
                    s.paintWorldMax = oldMax;
                    FogPaintTool.MovePaintArea(s, newMin, newMax);
                    EditorUtility.SetDirty(feature);
                    EditorApplication.delayCall += () => FogReliefBaker.BakeIfNeeded(feature);
                }
                if (GUILayout.Button("Fit to Zones") && FogPaintTool.FitPaintBoundsToZones(s))
                {
                    EditorUtility.SetDirty(feature);
                    EditorApplication.delayCall += () => FogReliefBaker.BakeIfNeeded(feature);
                }
                if (GUILayout.Button("Fill 1"))
                    FogPaintTool.FillPaintMask(s.ActivePaintMask, 1f);
                if (GUILayout.Button("Clear 0"))
                    FogPaintTool.FillPaintMask(s.ActivePaintMask, 0f);
            }

            if (s.HasPaintedColor)
            {
                s.paintColorSoftness = EditorGUILayout.Slider(new GUIContent("Color Softness (m)", "How gradually painted colors mix with each other and with the fog around them."), s.paintColorSoftness, 0f, 5f);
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

            if (s.ActivePaintMask != null)
            {
                EditorGUILayout.Space(4);
                DrawSmallPreview($"Mask of \"{s.ActiveLayer.name}\"", s.ActivePaintMask);
            }
            DrawLightBake(feature, s);
        }

        private static void DrawLayerTextures(FogSimulationFeature feature, FogSimulationSettings s)
        {
            FogPaintLayer layer = s.ActiveLayer;
            EditorGUI.BeginChangeCheck();
            var mask = (Texture2D)EditorGUILayout.ObjectField(new GUIContent("Layer Mask", "Where this layer adds fog, and how dense it is."), layer?.mask, typeof(Texture2D), false);
            var color = (Texture2D)EditorGUILayout.ObjectField(new GUIContent("Layer Color", "Created the first time you use the Color brush."), layer?.color, typeof(Texture2D), false);
            if (!EditorGUI.EndChangeCheck()) return;
            Undo.RecordObject(feature, "Change Fog Paint Textures");
            layer = s.EnsureActiveLayer();
            layer.mask = mask;
            layer.color = color;
            FogPaintLayers.MarkChanged(feature);
        }

        private static void DrawLayerColors(FogSimulationFeature feature, FogSimulationSettings s)
        {
            FogPaintLayer layer = s.ActiveLayer;
            bool includes = layer != null && layer.useZoneColors;
            if (layer == null || !layer.fromLights)
            {
                EditorGUI.BeginChangeCheck();
                bool wanted = EditorGUILayout.Toggle(new GUIContent("Include Fog Zone Colors",
                    "Copies the Own Color of the Fog Zones into this layer, under the painted color. It stays when the zones are turned off."), includes);
                float reach = layer != null ? layer.zoneColorReach : 3f;
                if (wanted)
                    reach = EditorGUILayout.Slider(new GUIContent("Zone Color Reach (m)", "How far the color of a zone spreads into the painted fog around it."), reach, 0.5f, 20f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(feature, "Fog Zone Colors in Layer");
                    layer = s.EnsureActiveLayer();
                    layer.zoneColorReach = reach;
                    if (wanted != includes) FogPaintColors.SetZoneColors(feature, wanted);
                    EditorUtility.SetDirty(feature);
                }
                if (wanted && !FogPaintColors.HasColoredZone())
                    EditorGUILayout.HelpBox(layer.zoneKeys.Length > 0
                        ? "The zones are off. This layer keeps their colors until you press Clear Color."
                        : "No Fog Zone has its own color. Turn on Own Color in a zone to see it here.", MessageType.Info);
            }

            bool hasZoneColor = layer != null && layer.useZoneColors && layer.zoneColor != null;
            if (layer == null || (layer.color == null && !hasZoneColor)) return;
            DrawColorPreview(s, layer, hasZoneColor);
            if (GUILayout.Button(new GUIContent("Clear Color of This Layer", "Removes the painted color and the colors taken from zones or lights. The fog stays.")))
                EditorApplication.delayCall += () => FogPaintTool.ClearPaintColor(feature, layer);
        }

        private static void DrawColorPreview(FogSimulationSettings s, FogPaintLayer layer, bool hasZoneColor)
        {
            EditorGUILayout.LabelField(hasZoneColor ? "Layer Color (paint over Fog Zones)" : "Layer Color", EditorStyles.miniLabel);
            Rect rect = PreviewRect();
            if (Event.current.type != EventType.Repaint) return;
            Color fog = s.fogColor;
            EditorGUI.DrawRect(rect, new Color(fog.r * 0.5f, fog.g * 0.5f, fog.b * 0.5f, 1f));
            if (hasZoneColor) GUI.DrawTexture(rect, layer.zoneColor, ScaleMode.StretchToFill, true);
            if (layer.color != null) GUI.DrawTexture(rect, layer.color, ScaleMode.StretchToFill, true);
        }

        private static Rect PreviewRect()
        {
            float size = Mathf.Min(EditorGUIUtility.currentViewWidth - 70f, 150f);
            Rect rect = GUILayoutUtility.GetRect(size, size, GUILayout.ExpandWidth(false));
            rect.x += (EditorGUIUtility.currentViewWidth - size) * 0.5f - 12f;
            return rect;
        }

        private static readonly GUIContent[] s_WallDetailLabels =
        {
            new GUIContent("Fine (0.12 m)"), new GUIContent("Normal (0.25 m)"), new GUIContent("Coarse (0.5 m)"), new GUIContent("Very Coarse (1 m)")
        };
        private static readonly GUIContent[] s_WallFilterLabels =
        {
            new GUIContent("On These Layers"), new GUIContent("With These Tags"), new GUIContent("On These Layers or With These Tags")
        };
        private static readonly float[] s_WallDetailValues = { 0.125f, 0.25f, 0.5f, 1f };

        private static void DrawLightSection(FogSimulationSettings s)
        {
            DrawLightReaction(s);
            EditorGUILayout.Space(4f);
            s.lightTint = EditorGUILayout.ToggleLeft(
                new GUIContent("Color from Point and Spot Lights", "The top of the fog takes the color of each light within its range."),
                s.lightTint, EditorStyles.boldLabel);
            if (s.lightTint)
            {
                s.lightTintStrength = EditorGUILayout.Slider(
                    new GUIContent("Color Strength", "How strongly the lights color the fog. Density and brightness stay the same."), s.lightTintStrength, 0f, 3f);
                EditorGUILayout.HelpBox("Uses the color, intensity and range of each Point and Spot light. The fog keeps its own color where they do not reach.", MessageType.Info);
            }
        }

        private static void DrawLightBake(FogSimulationFeature feature, FogSimulationSettings s)
        {
            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField(new GUIContent("Bake Light Colors", "Optional. Saves the color of the static Point and Spot lights in a paint layer, so it is not calculated while the game runs."), EditorStyles.boldLabel);
            if (!s.enablePaintMask)
            {
                EditorGUILayout.HelpBox("Turn on Use Paint Mask to bake light colors. They are saved in a paint layer.", MessageType.Info);
                return;
            }

            FogPaintLayer baked = FogPaintColors.FindBakedLayer(s);
            FogPaintColors.LightSummary lights = FogPaintColors.Summarize(s);
            bool anyStatic = lights.baked + lights.pending > 0;
            if (!anyStatic)
            {
                EditorGUILayout.HelpBox("There is no static Point or Spot light in this scene, so there is nothing to bake. Select the lights that never move and turn on Static at the top of the Inspector. It is not the Mode setting of the light. Lights with a cookie are not baked.", MessageType.Warning);
                using (new EditorGUI.DisabledScope(lights.moving == 0))
                    if (GUILayout.Button($"Select Lights That Are Not Static ({lights.moving})"))
                        FogPaintColors.SelectMovingLights();
            }

            s.bakedLightStrength = EditorGUILayout.Slider(new GUIContent("Baked Color Strength", "How strongly the baked lights color the fog. Rebake to see the change."), s.bakedLightStrength, 0.1f, 3f);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!anyStatic))
                    if (GUILayout.Button(baked != null ? "Rebake Light Colors" : "Bake Light Colors"))
                        EditorApplication.delayCall += () => FogPaintColors.BakeLights(feature);
                using (new EditorGUI.DisabledScope(baked == null))
                    if (GUILayout.Button("Remove Bake"))
                        EditorApplication.delayCall += () => FogPaintColors.RemoveBakedLights(feature);
            }

            EditorGUILayout.LabelField($"Baked: {lights.baked}   Static, not baked: {lights.pending}   Not static: {lights.moving}   With cookie: {lights.cookies}", EditorStyles.miniLabel);
            EditorGUILayout.HelpBox(baked == null
                ? "With only a few lights, the real-time color costs very little and you do not need this."
                : $"The layer \"{baked.name}\" holds the baked colors. Rebake if you move a light or change its color. Rebaking replaces anything painted on that layer.", MessageType.Info);
        }

        private static void DrawLightReaction(FogSimulationSettings s)
        {
            s.enableLightReaction = EditorGUILayout.ToggleLeft(
                new GUIContent("React to Light", "The amount of fog changes with the light it receives."),
                s.enableLightReaction, EditorStyles.boldLabel);

            if (!s.enableLightReaction)
            {
                EditorGUILayout.HelpBox("Off: light does not change the amount of fog.", MessageType.None);
                return;
            }

            s.lightMode = (FogLightMode)EditorGUILayout.EnumPopup(
                new GUIContent("Where There Is Light", "Thin clears the fog in bright areas. Thicken keeps it in bright areas and clears it in the dark."), s.lightMode);
            s.lightInfluence = EditorGUILayout.Slider(
                new GUIContent("Strength", "How much fog the light can remove. At 1 it removes all of it."), s.lightInfluence, 0f, 1f);
            s.lightThreshold = EditorGUILayout.Slider(
                new GUIContent("Starts At", "Light below this level does not change the fog."), s.lightThreshold, 0f, 5f);
            s.lightFull = Mathf.Max(EditorGUILayout.Slider(
                new GUIContent("Full Effect At", "Light level where the effect reaches its full strength."), s.lightFull, 0.05f, 10f), s.lightThreshold + 0.05f);

            EditorGUILayout.Space(2f);
            s.lightUseDirectional = EditorGUILayout.Toggle(
                new GUIContent("Directional Lights", "Includes the sun. Turn it off so that only Point and Spot lights change the fog."), s.lightUseDirectional);
            if (s.lightUseDirectional)
                s.lightUseShadows = EditorGUILayout.Toggle(
                    new GUIContent("Sun Shadows", "Fog in the shadow of an object is not affected by the sun."), s.lightUseShadows);

            EditorGUILayout.HelpBox("Uses Directional, Point and Spot lights with their cookies, up to 32 at a time. Shadows only work for the main Directional light.", MessageType.Info);
        }

        private static void DrawWallsSection(FogSimulationFeature feature, FogSimulationSettings s)
        {
            s.enableWalls = EditorGUILayout.ToggleLeft(
                new GUIContent("Collide with Walls", "The fog stops at walls, flows around them and splashes when something pushes it against them."),
                s.enableWalls, EditorStyles.boldLabel);

            if (!s.enableWalls)
            {
                EditorGUILayout.HelpBox("Off: the fog passes through walls. Turn this on to make it hit them, pile up and climb.", MessageType.None);
                return;
            }

            DrawWallDetection(feature, s);
            DrawWallReaction(s);
            DrawWallClimb(s);
            DrawZoneEdges();
            DrawMovingWalls(feature, s);
        }

        private static void DrawWallDetection(FogSimulationFeature feature, FogSimulationSettings s)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("1. Find the walls", EditorStyles.boldLabel);
                DrawWallStatus(s);

                DrawWallFilter(s);

                s.wallMinHeight = EditorGUILayout.Slider(
                    new GUIContent("Ignore Below (m)", "Objects lower than this do not stop the fog, such as steps or small rocks."),
                    s.wallMinHeight, 0.1f, 3f);

                int detail = 0;
                for (int i = 1; i < s_WallDetailValues.Length; i++)
                {
                    if (Mathf.Abs(s_WallDetailValues[i] - s.wallDetail) < Mathf.Abs(s_WallDetailValues[detail] - s.wallDetail)) detail = i;
                }
                detail = EditorGUILayout.Popup(new GUIContent("Detail", "Finer detail follows thin walls better and takes longer to detect. It does not make the game slower."), detail, s_WallDetailLabels);
                s.wallDetail = s_WallDetailValues[detail];

                if (GUILayout.Button(s.wallMapAsset == null ? "Detect Walls" : "Detect Walls Again", GUILayout.Height(28)))
                {
                    EditorApplication.delayCall += () =>
                    {
                        if (FogWallBaker.Bake(feature)) FogWallOverlay.Visible = true;
                        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                    };
                }

                using (new EditorGUI.DisabledScope(s.wallMapAsset == null))
                    FogWallOverlay.Visible = EditorGUILayout.Toggle(new GUIContent("Show in Scene View", "Draws the detected walls in orange."), FogWallOverlay.Visible);
            }
        }

        private static void DrawWallFilter(FogSimulationSettings s)
        {
            s.wallFilter = (FogWallFilter)EditorGUILayout.Popup(
                new GUIContent("Walls Are", "How your project tells walls apart from other objects."), (int)s.wallFilter, s_WallFilterLabels);

            using (new EditorGUI.IndentLevelScope())
            {
                if (s.wallFilter != FogWallFilter.Tags)
                {
                    int layers = EditorGUILayout.MaskField(
                        new GUIContent("Layers", "Objects with a Collider on these layers count as walls. Everything means every object with a Collider."),
                        UnityEditorInternal.InternalEditorUtility.LayerMaskToConcatenatedLayersMask(s.wallMask),
                        UnityEditorInternal.InternalEditorUtility.layers);
                    s.wallMask = UnityEditorInternal.InternalEditorUtility.ConcatenatedLayersMaskToLayerMask(layers);
                    if (s.wallFilter == FogWallFilter.LayersOrTags && s.wallMask.value == ~0)
                        EditorGUILayout.HelpBox("Every layer is selected, so the tags change nothing. Choose fewer layers.", MessageType.Warning);
                }
                if (s.wallFilter != FogWallFilter.Layers) DrawWallTags(s);
            }
        }

        private static void DrawWallTags(FogSimulationSettings s)
        {
            if (s.wallTags == null) s.wallTags = new string[0];
            int remove = -1;
            for (int i = 0; i < s.wallTags.Length; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    s.wallTags[i] = EditorGUILayout.TagField(new GUIContent(i == 0 ? "Tags" : " ", "Objects with one of these tags, and everything inside them, count as walls if they have a Collider."), s.wallTags[i]);
                    if (GUILayout.Button("Remove", EditorStyles.miniButton, GUILayout.Width(60))) remove = i;
                }
            }

            if (remove >= 0) ArrayUtility.RemoveAt(ref s.wallTags, remove);
            if (s.wallTags.Length == 0) EditorGUILayout.HelpBox("Add at least one tag.", MessageType.Warning);
            if (GUILayout.Button("Add Tag", EditorStyles.miniButton)) ArrayUtility.Add(ref s.wallTags, "Untagged");
        }

        private static void DrawWallStatus(FogSimulationSettings s)
        {
            if (!FogWallBaker.TryGetArea(s, out Vector2 min, out Vector2 max))
            {
                EditorGUILayout.HelpBox("Add a Fog Zone first: walls are detected only where there are zones.", MessageType.Warning);
                return;
            }

            float size = max.x - min.x;
            float texel = size / FogWallBaker.ResolutionFor(s, size);
            if (texel > s.wallDetail * 1.1f)
                EditorGUILayout.HelpBox($"The fog area is {size:F0} m wide, so the finest detail possible is {texel:F2} m. Walls look thicker than they are.", MessageType.Info);

            if (s.wallMapAsset == null)
            {
                EditorGUILayout.HelpBox("No walls detected yet. Press Detect Walls. Objects need a Collider to be found.", MessageType.Warning);
                return;
            }

            if (!FogWallBaker.CoversArea(s))
                EditorGUILayout.HelpBox("A zone is outside the detected area. Detect the walls again.", MessageType.Warning);
            else if (s.wallCoverage <= 0f)
                EditorGUILayout.HelpBox($"No walls found. Check that they have a Collider, that they match Walls Are, that they are not tagged \"{s.paintTargetTag}\", and that they are taller than Ignore Below.", MessageType.Warning);
            else if (s.wallCoverage > 0.6f)
                EditorGUILayout.HelpBox($"{s.wallCoverage * 100f:F0}% of the area counts as wall. The floor is probably being detected: tag it \"{s.paintTargetTag}\" or raise Ignore Below.", MessageType.Warning);
            else
                EditorGUILayout.HelpBox($"Walls ready: {s.wallCoverage * 100f:F1}% of a {s.wallWorldMax.x - s.wallWorldMin.x:F0} m area. Detect again after changing these options or moving fixed walls. Doors do not need it: see step 5.", MessageType.Info);
        }

        private static void DrawWallReaction(FogSimulationSettings s)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("2. How the fog reacts", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Soft", EditorStyles.miniButtonLeft)) ApplyWallStyle(s, 0.15f, 0.5f, 1.2f, 0.8f, 0.7f);
                    if (GUILayout.Button("Natural", EditorStyles.miniButtonMid)) ApplyWallStyle(s, 0.35f, 1f, 2.5f, 1f, 1f);
                    if (GUILayout.Button("Dramatic", EditorStyles.miniButtonRight)) ApplyWallStyle(s, 0.7f, 2f, 4.5f, 1.4f, 1.3f);
                }
                s.wallBounce = EditorGUILayout.Slider(new GUIContent("Splash", "How strongly the fog bounces and bursts when it is pushed against a wall."), s.wallBounce, 0f, 1f);
                s.wallImpactSpeed = EditorGUILayout.Slider(new GUIContent("Full Splash Speed (m/s)", "How fast the player must run into a wall to get the full splash. Slower hits, and walking beside a wall, get a softer one. Set it a little below the running speed."), s.wallImpactSpeed, 1f, 20f);
                s.wallPileUp = EditorGUILayout.Slider(new GUIContent("Pile Up", "How much fog gathers on the side the wind hits, and how much it clears on the sheltered side."), s.wallPileUp, 0f, 3f);
            }
        }

        private static void ApplyWallStyle(FogSimulationSettings s, float bounce, float pileUp, float height, float width, float speed)
        {
            s.wallBounce = bounce;
            s.wallPileUp = pileUp;
            s.wallClimbHeight = height;
            s.wallClimbWidth = width;
            s.wallClimbSpeed = speed;
            GUI.changed = true;
        }

        private static void DrawWallClimb(FogSimulationSettings s)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                s.enableWallClimb = EditorGUILayout.ToggleLeft(
                    new GUIContent("3. Wall Climbing", "The fog bursts up a wall only where something pushes it, such as the player, a landing or a strong wind, and then it falls and fades."),
                    s.enableWallClimb, EditorStyles.boldLabel);
                if (!s.enableWallClimb) return;

                s.wallClimbHeight = EditorGUILayout.Slider(new GUIContent("Wall Climb Height (m)", "How high the strongest splash can reach. It does not change the rest of the fog, and it never goes over the top of the wall."), s.wallClimbHeight, 0.1f, 6f);
                s.wallClimbWidth = EditorGUILayout.Slider(new GUIContent("Thickness (m)", "How far the splash spreads away from the wall."), s.wallClimbWidth, 0.2f, 4f);
                s.wallClimbSpeed = EditorGUILayout.Slider(new GUIContent("Motion", "How fast the splash rises, falls and fades."), s.wallClimbSpeed, 0f, 3f);
            }
        }

        private static void DrawZoneEdges()
        {
            if (FogZone.Active.Count == 0) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(new GUIContent("4. Solid Fog Zone edges", "A solid edge holds the fog inside the zone, like an invisible wall."), EditorStyles.boldLabel);
                    if (GUILayout.Button("All", EditorStyles.miniButtonLeft, GUILayout.Width(40))) SetZoneEdges(true);
                    if (GUILayout.Button("None", EditorStyles.miniButtonRight, GUILayout.Width(44))) SetZoneEdges(false);
                }

                for (int i = 0; i < FogZone.Active.Count; i++)
                {
                    FogZone zone = FogZone.Active[i];
                    if (zone == null) continue;
                    bool solid = EditorGUILayout.Toggle(zone.name, zone.useBoundsAsCollider);
                    if (solid != zone.useBoundsAsCollider) SetZoneEdge(zone, solid);
                }
            }
        }

        private static void DrawMovingWalls(FogSimulationFeature feature, FogSimulationSettings s)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(new GUIContent("5. Doors and moving walls", "These walls can move, open or disappear while playing."), EditorStyles.boldLabel);

                for (int i = 0; i < FogCollider.Active.Count; i++)
                {
                    FogCollider item = FogCollider.Active[i];
                    if (item == null || item.type != FogColliderType.MovingWall) continue;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(item.HasWallShape ? item.name : $"{item.name} (needs a Collider)");
                        DrawTestDoor(item);
                        if (GUILayout.Button("Select", EditorStyles.miniButton, GUILayout.Width(56)))
                            Selection.activeGameObject = item.gameObject;
                    }
                }

                int ready = CountMovingWallTargets();
                using (new EditorGUI.DisabledScope(ready == 0))
                {
                    if (GUILayout.Button(ready > 1 ? $"Make {ready} Selected Objects Moving Walls" : "Make Selected Object a Moving Wall"))
                        EditorApplication.delayCall += () => AddMovingWalls(feature, s);
                }
                if (ready == 0)
                    EditorGUILayout.LabelField("Select the part of the door that moves. It needs a Collider.", EditorStyles.wordWrappedMiniLabel);
            }
        }

        private static void DrawTestDoor(FogCollider item)
        {
            System.Type doorType = TestDoorType;
            if (doorType == null || Application.isPlaying) return;
            Component door = item.GetComponent(doorType);
            if (door == null)
            {
                if (GUILayout.Button(new GUIContent("Add Test Door", "Adds FogDemoDoor, a demo script that opens and closes this object in Play mode with E."), EditorStyles.miniButton, GUILayout.Width(100)))
                {
                    GameObject go = item.gameObject;
                    EditorApplication.delayCall += () => AddTestDoor(go, doorType);
                }
            }
            else if (GUILayout.Button(new GUIContent("Remove Test Door", "Removes FogDemoDoor. The object stays a Moving Wall."), EditorStyles.miniButton, GUILayout.Width(120)))
            {
                EditorApplication.delayCall += () => Undo.DestroyObjectImmediate(door);
            }
        }

        private static void AddTestDoor(GameObject go, System.Type doorType)
        {
            Undo.AddComponent(go, doorType);
            foreach (Transform part in go.GetComponentsInChildren<Transform>(true))
            {
                StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(part.gameObject);
                if ((flags & StaticEditorFlags.BatchingStatic) == 0) continue;
                Undo.RecordObject(part.gameObject, "Add Test Door");
                GameObjectUtility.SetStaticEditorFlags(part.gameObject, flags & ~StaticEditorFlags.BatchingStatic);
            }
        }

        private static System.Type TestDoorType
        {
            get
            {
                if (s_TestDoorSearched) return s_TestDoorType;
                s_TestDoorSearched = true;
                foreach (System.Type type in TypeCache.GetTypesDerivedFrom<MonoBehaviour>())
                    if (type.Name == "FogDemoDoor") s_TestDoorType = type;
                return s_TestDoorType;
            }
        }

        private static System.Type s_TestDoorType;
        private static bool s_TestDoorSearched;

        private static bool CanBeMovingWall(GameObject go)
        {
            if (EditorUtility.IsPersistent(go) || FogCollider.FindSolidCollider(go) == null) return false;
            return !go.TryGetComponent(out FogCollider item) || item.type != FogColliderType.MovingWall;
        }

        private static int CountMovingWallTargets()
        {
            int count = 0;
            foreach (GameObject go in Selection.gameObjects)
                if (CanBeMovingWall(go)) count++;
            return count;
        }

        private static void AddMovingWalls(FogSimulationFeature feature, FogSimulationSettings s)
        {
            foreach (GameObject go in Selection.gameObjects)
            {
                if (!CanBeMovingWall(go)) continue;
                if (!go.TryGetComponent(out FogCollider item))
                    item = Undo.AddComponent<FogCollider>(go);
                Undo.RecordObject(item, "Make Moving Wall");
                item.type = FogColliderType.MovingWall;
                EditorUtility.SetDirty(item);
                PrefabUtility.RecordPrefabInstancePropertyModifications(item);
            }
            if (s.wallMapAsset != null) FogWallBaker.Bake(feature);
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        private static void SetZoneEdges(bool solid)
        {
            for (int i = 0; i < FogZone.Active.Count; i++)
            {
                if (FogZone.Active[i] != null) SetZoneEdge(FogZone.Active[i], solid);
            }
        }

        private static void SetZoneEdge(FogZone zone, bool solid)
        {
            Undo.RecordObject(zone, "Solid Fog Zone Edge");
            zone.useBoundsAsCollider = solid;
            EditorUtility.SetDirty(zone);
        }

        private static void DrawFollowTerrain(FogSimulationFeature feature, FogSimulationSettings s)
        {
            bool follow = EditorGUILayout.Toggle(new GUIContent("Follow Terrain", "Warps the fog so it rests on the relief of the painted ground."), s.useTerrainFog);
            if (follow != s.useTerrainFog)
                FogPaintTool.SetFollowTerrain(feature, follow);
            if (!s.useTerrainFog || FogPaintLayers.AnyMask(s) == null) return;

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
            EditorGUI.DrawPreviewTexture(PreviewRect(), tex, null, ScaleMode.ScaleToFit);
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
                "The fog is not in the renderer yet. Quick Setup adds it for you.",
                MessageType.Warning);

            if (GUILayout.Button("Open Quick Setup", GUILayout.Height(28)))
                FogSetupWindow.Open();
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

            string[] guids = AssetDatabase.FindAssets("t:UniversalRendererData");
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
                int clicked = FogLookGallery.Draw(_presets, _selectedPresetIndex);
                if (clicked >= 0) ApplyPreset(feature, clicked);
                DrawSelectedPreset(feature, s, _presets[_selectedPresetIndex]);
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
            _presetFolder = (DefaultAsset)EditorGUILayout.ObjectField(
                new GUIContent("Save In", "Folder for new looks. Each folder is a group in the gallery. Leave it empty to use Presets."), _presetFolder, typeof(DefaultAsset), false);
        }

        private void ApplyPreset(FogSimulationFeature feature, int index)
        {
            _selectedPresetIndex = index;
            if (_presets[index] == null) return;
            Undo.RecordObject(feature, "Apply Fog Look");
            _presets[index].ApplyTo(feature.settings);
            FogSimulationPass.MarkPaintMaskDirty();
            EditorUtility.SetDirty(feature);
            EditorApplication.QueuePlayerLoopUpdate();
            GUI.changed = true;
        }

        private void DrawSelectedPreset(FogSimulationFeature feature, FogSimulationSettings s, FogSimulationPreset preset)
        {
            if (preset == null) return;
            if (!string.IsNullOrWhiteSpace(preset.description))
                EditorGUILayout.LabelField(preset.description, EditorStyles.wordWrappedMiniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Update", $"Saves the current look in \"{preset.name}\".")))
                {
                    Undo.RecordObject(preset, "Update Fog Look");
                    preset.CaptureFrom(s);
                    EditorUtility.SetDirty(preset);
                    AssetDatabase.SaveAssets();
                }
                bool fogIsVisible = Application.isPlaying || s.simulateInEditMode;
                using (new EditorGUI.DisabledScope(!fogIsVisible))
                {
                    string tip = fogIsVisible ? "Takes a picture of the current view and uses it as the thumbnail." : "Press Play or turn on Simulate in Edit Mode, so the fog shows in the picture.";
                    if (GUILayout.Button(new GUIContent("Capture Thumbnail", tip)))
                        EditorApplication.delayCall += () => FogLookGallery.CaptureThumbnail(preset);
                }
                if (GUILayout.Button(new GUIContent("Show File", "Selects the preset in the Project window, where you can write its description.")))
                {
                    Selection.activeObject = preset;
                    EditorGUIUtility.PingObject(preset);
                }
            }

            string scene = _presetScenes[_selectedPresetIndex];
            if (string.IsNullOrEmpty(scene)) return;
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                if (GUILayout.Button(new GUIContent($"Open Scene \"{Path.GetFileNameWithoutExtension(scene)}\"", "Opens the sample scene of this look.")))
                    EditorApplication.delayCall += () => FogLookGallery.OpenScene(scene);
            }
        }

        private void RefreshPresets()
        {
            FogSimulationPreset selected = _selectedPresetIndex < _presets.Count ? _presets[_selectedPresetIndex] : null;
            _presets.Clear();
            string[] guids = AssetDatabase.FindAssets("t:FogSimulationPreset");
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var preset = AssetDatabase.LoadAssetAtPath<FogSimulationPreset>(path);
                if (preset != null)
                    _presets.Add(preset);
            }

            _presets.Sort(FogLookGallery.Compare);
            _presetScenes = new string[_presets.Count];
            for (int i = 0; i < _presets.Count; i++)
                _presetScenes[i] = FogLookGallery.FindDemoScene(_presets[i]);
            _selectedPresetIndex = Mathf.Max(selected != null ? _presets.IndexOf(selected) : 0, 0);
        }

        private void SaveNewPreset(FogSimulationSettings s)
        {
            string cleanName = string.IsNullOrWhiteSpace(_newPresetName) ? "FogPreset" : _newPresetName.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
                cleanName = cleanName.Replace(c, '_');

            string folder = _presetFolder != null ? AssetDatabase.GetAssetPath(_presetFolder) : PresetsFolder;
            if (!AssetDatabase.IsValidFolder(folder))
            {
                folder = PresetsFolder;
                EnsureFolderExists(folder);
            }
            string assetPath = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{cleanName}.asset");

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
