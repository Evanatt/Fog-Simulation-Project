using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FogSimulation.Editor
{
    public enum FogSetupState
    {
        Done,
        Missing,
        Suggested
    }

    public readonly struct FogSetupResult
    {
        public readonly FogSetupState State;
        public readonly string Message;
        public readonly string Button;

        public FogSetupResult(FogSetupState state, string message, string button = null)
        {
            State = state;
            Message = message;
            Button = button;
        }
    }

    public static class FogSetupActions
    {
        #region Constants
        public const string IgnoreLayer = "FogIgnore";
        public const string PlayerTag = "Player";
        private const string DefaultGroundTag = "ground";
        private const string DemoSceneName = "Fog_Simulation-Test_Scene";
        private const float NewZoneSize = 24f;
        private const int FirstUserLayer = 8;
        #endregion

        #region Lookup
        public static UniversalRenderPipelineAsset Pipeline => GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

        public static FogSimulationFeature Feature => FindFeature(RendererOf(Pipeline));

        private static string GroundTag
        {
            get
            {
                FogSimulationFeature feature = Feature;
                return feature != null && !string.IsNullOrWhiteSpace(feature.settings.paintTargetTag) ? feature.settings.paintTargetTag : DefaultGroundTag;
            }
        }

        private static ScriptableRendererData RendererOf(RenderPipelineAsset asset)
        {
            if (!(asset is UniversalRenderPipelineAsset)) return null;
            var serialized = new SerializedObject(asset);
            SerializedProperty list = serialized.FindProperty("m_RendererDataList");
            SerializedProperty index = serialized.FindProperty("m_DefaultRendererIndex");
            if (list == null || list.arraySize == 0) return null;
            int i = index != null ? Mathf.Clamp(index.intValue, 0, list.arraySize - 1) : 0;
            return list.GetArrayElementAtIndex(i).objectReferenceValue as ScriptableRendererData;
        }

        private static FogSimulationFeature FindFeature(ScriptableRendererData renderer)
        {
            if (renderer == null) return null;
            foreach (ScriptableRendererFeature item in renderer.rendererFeatures)
                if (item is FogSimulationFeature fog) return fog;
            return null;
        }

        private static GameObject SelectedInScene
        {
            get
            {
                GameObject go = Selection.activeGameObject;
                return go != null && !EditorUtility.IsPersistent(go) ? go : null;
            }
        }

        private static GameObject FindTagged(string tag)
        {
            return FogPaintTool.TagExists(tag) ? GameObject.FindWithTag(tag) : null;
        }

        private static GameObject FindPlayer()
        {
            var controller = Object.FindFirstObjectByType<FogController>();
            if (controller != null && controller.playerOverride != null) return controller.playerOverride.gameObject;
            return FindTagged(PlayerTag);
        }
        #endregion

        #region Pipeline
        public static FogSetupResult CheckPipeline()
        {
            if (Pipeline != null) return new FogSetupResult(FogSetupState.Done, FogSetupText.T("Using {0}.", Pipeline.name));
            UniversalRenderPipelineAsset found = FindPipelineAsset();
            return found != null
                ? new FogSetupResult(FogSetupState.Missing, FogSetupText.T("The project is not using URP. This changes how every scene is drawn."), FogSetupText.T("Use {0}", found.name))
                : new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Create a URP Asset with Assets > Create > Rendering, then come back."));
        }

        public static void FixPipeline()
        {
            UniversalRenderPipelineAsset found = FindPipelineAsset();
            if (found == null) return;
            bool accepted = EditorUtility.DisplayDialog("Fog Simulation",
                FogSetupText.T("The project will use \"{0}\" to draw every scene. Materials made for another pipeline can turn pink.", found.name), FogSetupText.T("Use It"), FogSetupText.T("Cancel"));
            if (!accepted) return;
            GraphicsSettings.defaultRenderPipeline = found;
            if (GraphicsSettings.currentRenderPipeline != found) QualitySettings.renderPipeline = found;
        }

        private static UniversalRenderPipelineAsset FindPipelineAsset()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null) return asset;
            }
            return null;
        }

#if !UNITY_6000_3_OR_NEWER
        private static RenderGraphSettings GraphSettings => Pipeline != null ? GraphicsSettings.GetRenderPipelineSettings<RenderGraphSettings>() : null;

        public static FogSetupResult CheckRenderGraph()
        {
            RenderGraphSettings settings = GraphSettings;
            if (settings == null) return new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Needs URP first."));
            return settings.enableRenderCompatibilityMode
                ? new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Compatibility Mode is on, so the fog cannot draw."), FogSetupText.T("Turn It Off"))
                : new FogSetupResult(FogSetupState.Done, FogSetupText.T("On."));
        }

        public static void FixRenderGraph()
        {
            RenderGraphSettings settings = GraphSettings;
            if (settings == null) return;
            bool accepted = EditorUtility.DisplayDialog("Fog Simulation",
                FogSetupText.T("Compatibility Mode will be turned off for the whole project. Older custom render passes can stop working."), FogSetupText.T("Turn It Off"), FogSetupText.T("Cancel"));
            if (!accepted) return;
            settings.enableRenderCompatibilityMode = false;
            foreach (string guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineGlobalSettings"))
            {
                Object global = AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                if (global != null) EditorUtility.SetDirty(global);
            }
            AssetDatabase.SaveAssets();
        }
#else
        public static FogSetupResult CheckRenderGraph()
        {
            return new FogSetupResult(FogSetupState.Done, FogSetupText.T("On."));
        }

        public static void FixRenderGraph()
        {
        }
#endif
        #endregion

        #region Feature
        public static FogSetupResult CheckFeature()
        {
            ScriptableRendererData renderer = RendererOf(Pipeline);
            if (renderer == null) return new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Needs URP first."));
            FogSimulationFeature feature = FindFeature(renderer);
            if (feature == null) return new FogSetupResult(FogSetupState.Missing, FogSetupText.T("{0} does not draw the fog yet.", renderer.name), FogSetupText.T("Add Fog"));
            if (!feature.isActive || !feature.settings.enabled) return new FogSetupResult(FogSetupState.Missing, FogSetupText.T("The fog is turned off in {0}.", renderer.name), FogSetupText.T("Turn It On"));

            string without = QualityLevelsWithoutFog();
            return string.IsNullOrEmpty(without)
                ? new FogSetupResult(FogSetupState.Done, FogSetupText.T("Ready in {0}.", renderer.name))
                : new FogSetupResult(FogSetupState.Done, FogSetupText.T("Ready in {0}. These quality levels draw no fog: {1}.", renderer.name, without));
        }

        public static void FixFeature()
        {
            ScriptableRendererData renderer = RendererOf(Pipeline);
            if (renderer == null) return;
            FogSimulationFeature feature = FindFeature(renderer);
            if (feature == null)
            {
                AddFeature(renderer);
                return;
            }
            Undo.RecordObject(feature, "Turn On Fog");
            feature.SetActive(true);
            feature.settings.enabled = true;
            EditorUtility.SetDirty(feature);
        }

        private static void AddFeature(ScriptableRendererData renderer)
        {
            var feature = ScriptableObject.CreateInstance<FogSimulationFeature>();
            feature.name = "Fog Simulation";
            feature.fogShader = Shader.Find("FogSimulation/FlatFogNS");
            FogSimulationPreset look = FindDefaultPreset();
            if (look != null) look.ApplyTo(feature.settings);
            if (LayerMask.NameToLayer(IgnoreLayer) >= 0) feature.settings.wallMask &= ~(1 << LayerMask.NameToLayer(IgnoreLayer));

            Undo.RegisterCreatedObjectUndo(feature, "Add Fog Simulation");
            AssetDatabase.AddObjectToAsset(feature, renderer);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);

            var serialized = new SerializedObject(renderer);
            SerializedProperty features = serialized.FindProperty("m_RendererFeatures");
            SerializedProperty map = serialized.FindProperty("m_RendererFeatureMap");
            features.arraySize++;
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            serialized.ApplyModifiedProperties();

            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(renderer);
            AssetDatabase.SaveAssets();
        }

        private static FogSimulationPreset FindDefaultPreset()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:FogSimulationPreset"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.IndexOf("Default", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return AssetDatabase.LoadAssetAtPath<FogSimulationPreset>(path);
            }
            return null;
        }

        private static string QualityLevelsWithoutFog()
        {
            var missing = new List<string>();
            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++)
            {
                RenderPipelineAsset asset = QualitySettings.GetRenderPipelineAssetAt(i);
                if (asset == null) asset = GraphicsSettings.defaultRenderPipeline;
                if (FindFeature(RendererOf(asset)) == null) missing.Add(names[i]);
            }
            return string.Join(", ", missing);
        }
        #endregion

        #region TagsAndLayers
        public static FogSetupResult CheckTag()
        {
            return FogPaintTool.TagExists(GroundTag)
                ? new FogSetupResult(FogSetupState.Done, FogSetupText.T("\"{0}\" exists.", GroundTag))
                : new FogSetupResult(FogSetupState.Missing, FogSetupText.T("\"{0}\" marks the floor: you can paint fog on it and it never counts as a wall.", GroundTag), FogSetupText.T("Create Tag"));
        }

        public static void FixTag()
        {
            FogPaintTool.EnsureTag(GroundTag);
        }

        public static FogSetupResult CheckLayer()
        {
            int layer = LayerMask.NameToLayer(IgnoreLayer);
            if (layer < 0)
            {
                return FreeLayer() >= 0
                    ? new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Objects on \"{0}\" never stop the fog, such as props or invisible triggers.", IgnoreLayer), FogSetupText.T("Create Layer"))
                    : new FogSetupResult(FogSetupState.Suggested, FogSetupText.T("All 32 layers are in use, so \"{0}\" cannot be created. The fog works without it.", IgnoreLayer));
            }
            FogSimulationFeature feature = Feature;
            if (feature != null && (feature.settings.wallMask.value & (1 << layer)) != 0)
                return new FogSetupResult(FogSetupState.Suggested, FogSetupText.T("\"{0}\" exists, but the wall detection still includes it.", IgnoreLayer), FogSetupText.T("Leave It Out"));
            return new FogSetupResult(FogSetupState.Done, FogSetupText.T("\"{0}\" exists. Objects on it never stop the fog.", IgnoreLayer));
        }

        public static void FixLayer()
        {
            if (LayerMask.NameToLayer(IgnoreLayer) < 0) CreateLayer();
            int layer = LayerMask.NameToLayer(IgnoreLayer);
            FogSimulationFeature feature = Feature;
            if (layer < 0 || feature == null) return;
            Undo.RecordObject(feature, "Ignore Fog Layer");
            feature.settings.wallMask &= ~(1 << layer);
            EditorUtility.SetDirty(feature);
        }

        private static int FreeLayer()
        {
            for (int i = FirstUserLayer; i < 32; i++)
                if (string.IsNullOrEmpty(LayerMask.LayerToName(i))) return i;
            return -1;
        }

        private static void CreateLayer()
        {
            int free = FreeLayer();
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (free < 0 || assets == null || assets.Length == 0) return;
            var manager = new SerializedObject(assets[0]);
            SerializedProperty layers = manager.FindProperty("layers");
            if (layers == null || free >= layers.arraySize) return;
            layers.GetArrayElementAtIndex(free).stringValue = IgnoreLayer;
            manager.ApplyModifiedProperties();
        }
        #endregion

        #region Scene
        public static FogSetupResult CheckController()
        {
            return Object.FindFirstObjectByType<FogController>() != null
                ? new FogSetupResult(FogSetupState.Done, FogSetupText.T("It is in the scene."))
                : new FogSetupResult(FogSetupState.Missing, FogSetupText.T("One per scene. It tells the fog where the player is."), FogSetupText.T("Add"));
        }

        public static void FixController()
        {
            if (Object.FindFirstObjectByType<FogController>() != null) return;
            var go = new GameObject("FogController");
            go.AddComponent<FogController>();
            Undo.RegisterCreatedObjectUndo(go, "Add FogController");
        }

        public static FogSetupResult CheckPlayer()
        {
            GameObject player = FindPlayer();
            if (player != null)
            {
                return player.GetComponentInChildren<Collider>() != null
                    ? new FogSetupResult(FogSetupState.Done, FogSetupText.T("{0} moves the fog.", player.name))
                    : new FogSetupResult(FogSetupState.Suggested, FogSetupText.T("{0} has no Collider, so landings and hits are less precise.", player.name));
            }

            GameObject candidate = PlayerCandidate();
            return candidate != null
                ? new FogSetupResult(FogSetupState.Missing, FogSetupText.T("The fog follows the object tagged \"Player\"."), FogSetupText.T("Use {0}", candidate.name))
                : new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Select your character in the Hierarchy and a button will appear here."));
        }

        public static void FixPlayer()
        {
            TagPlayer(PlayerCandidate());
        }

        private static void TagPlayer(GameObject candidate)
        {
            if (candidate == null || FindPlayer() != null) return;
            Undo.RecordObject(candidate, "Tag Player");
            candidate.tag = PlayerTag;
            EditorUtility.SetDirty(candidate);
        }

        private static GameObject PlayerCandidate()
        {
            GameObject selected = SelectedInScene;
            if (selected != null && !IsSceneryOrFog(selected)) return selected;
            var character = Object.FindFirstObjectByType<CharacterController>();
            return character != null ? character.gameObject : null;
        }

        private static bool IsSceneryOrFog(GameObject go)
        {
            return go.TryGetComponent(out Terrain _) || go.TryGetComponent(out Camera _) || go.TryGetComponent(out Light _)
                || go.TryGetComponent(out FogZone _) || go.TryGetComponent(out FogController _) || go.TryGetComponent(out FogCollider _)
                || go.CompareTag(GroundTagOrUntagged());
        }

        private static string GroundTagOrUntagged()
        {
            return FogPaintTool.TagExists(GroundTag) ? GroundTag : "EditorOnly";
        }

        public static FogSetupResult CheckGround()
        {
            GameObject ground = FindTagged(GroundTag);
            if (ground != null) return new FogSetupResult(FogSetupState.Done, FogSetupText.T("{0} is tagged \"{1}\".", ground.name, GroundTag));
            GameObject candidate = GroundCandidate();
            return candidate != null
                ? new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Tag the floor so you can paint on it."), FogSetupText.T("Tag {0}", candidate.name))
                : new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Select the floor in the Hierarchy and a button will appear here."));
        }

        public static void FixGround()
        {
            GameObject candidate = GroundCandidate();
            if (candidate != null && FindTagged(GroundTag) == null) FogPaintTool.AssignTag(candidate, GroundTag);
        }

        private static GameObject GroundCandidate()
        {
            var terrain = Object.FindFirstObjectByType<Terrain>();
            if (terrain != null) return terrain.gameObject;
            GameObject selected = SelectedInScene;
            return selected != null && !selected.CompareTag(PlayerTag) && selected.GetComponentInChildren<Collider>() != null ? selected : null;
        }

        public static FogSetupResult CheckArea()
        {
            FogSimulationFeature feature = Feature;
            if (feature == null) return new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Needs the fog in the renderer first."));
            FogSimulationSettings s = feature.settings;
            if (s.useZones && FogZone.Active.Count > 0)
                return new FogSetupResult(FogSetupState.Done, FogZone.Active.Count == 1 ? FogSetupText.T("1 Fog Zone in the scene.") : FogSetupText.T("{0} Fog Zones in the scene.", FogZone.Active.Count));
            if (s.PaintAddsFog && HasPaint(s))
                return new FogSetupResult(FogSetupState.Done, FogSetupText.T("Using the painted area."));
            if (FogZoneActions.PausedCount > 0 && (s.useZones || !s.PaintActive))
                return new FogSetupResult(FogSetupState.Missing, FogSetupText.T("The scene has Fog Zones, but they are turned off."), FogSetupText.T("Turn Them On"));
            if (s.useZones)
                return new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Fog Zones are on, but the scene has none, so there is no fog."), FogSetupText.T("Add Fog Zone"));
            if (s.PaintActive)
                return new FogSetupResult(FogSetupState.Done, FogSetupText.T("Using the painted area."));
            return FogZone.Active.Count > 0
                ? new FogSetupResult(FogSetupState.Missing, FogSetupText.T("The scene has Fog Zones, but they are turned off."), FogSetupText.T("Turn Them On"))
                : new FogSetupResult(FogSetupState.Suggested, FogSetupText.T("The fog covers everything. A Fog Zone keeps it in one place."), FogSetupText.T("Add Fog Zone"));
        }

        public static void FixArea()
        {
            FogSimulationFeature feature = Feature;
            if (feature == null) return;
            FogZoneActions.SetEnabled(feature, true);
            if (FogZone.Active.Count == 0) CreateZone(feature.settings);
        }

        private static void CreateZone(FogSimulationSettings s)
        {
            Vector3 position = new Vector3(0f, s.fogFloorY, 0f);
            GameObject player = FindPlayer();
            SceneView view = SceneView.lastActiveSceneView;
            if (player != null)
            {
                position = player.transform.position;
                var body = player.GetComponentInChildren<Collider>();
                if (body != null) position.y = body.bounds.min.y;
            }
            else if (view != null)
            {
                Transform cam = view.camera.transform;
                if (Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, 2000f, ~0, QueryTriggerInteraction.Ignore))
                    position = hit.point;
            }

            var go = new GameObject("FogZone_1");
            go.transform.position = position;
            var zone = go.AddComponent<FogZone>();
            zone.width = NewZoneSize;
            zone.depth = NewZoneSize;
            zone.minHeight = 0f;
            zone.maxHeight = Mathf.Max(s.fogHeight, 2f);
            zone.SetShape(FogZoneShape.Rectangle);
            Undo.RegisterCreatedObjectUndo(go, "Add Fog Zone");
            Selection.activeGameObject = go;
        }

        public static FogSetupResult CheckWalls()
        {
            FogSimulationFeature feature = Feature;
            if (feature == null) return new FogSetupResult(FogSetupState.Suggested, FogSetupText.T("Needs the fog in the renderer first."));
            FogSimulationSettings s = feature.settings;
            if (!s.enableWalls || s.wallMapAsset == null)
                return new FogSetupResult(FogSetupState.Suggested, FogSetupText.T("The fog stops at walls and splashes against them."), FogWallBaker.TryGetArea(s, out _, out _) ? FogSetupText.T("Detect Walls") : null);
            return FogWallBaker.CoversArea(s)
                ? new FogSetupResult(FogSetupState.Done, FogSetupText.T("Walls detected."))
                : new FogSetupResult(FogSetupState.Suggested, FogSetupText.T("A Fog Zone is outside the detected area."), FogSetupText.T("Detect Again"));
        }

        public static void FixWalls()
        {
            FogSimulationFeature feature = Feature;
            if (feature == null) return;
            Undo.RecordObject(feature, "Turn On Walls");
            feature.settings.enableWalls = true;
            EditorUtility.SetDirty(feature);
            FogWallBaker.Bake(feature);
        }
        #endregion

        #region Paint
        public static FogSetupResult CheckPaint()
        {
            FogSimulationFeature feature = Feature;
            if (feature == null) return new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Needs the fog in the renderer first."));
            FogSimulationSettings s = feature.settings;
            if (s.enablePaintMask && HasPaint(s)) return new FogSetupResult(FogSetupState.Done, FogSetupText.T("There is painted fog."));
            return FindTagged(GroundTag) != null
                ? new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Turn on the brush and draw on the floor in the Scene view."), FogSetupText.T("Start Painting"))
                : new FogSetupResult(FogSetupState.Missing, FogSetupText.T("Tag the floor first, so the brush has something to paint on."));
        }

        public static void FixPaint()
        {
            FogSimulationFeature feature = Feature;
            if (feature == null) return;
            FogSimulationSettings s = feature.settings;
            Undo.RecordObject(feature, "Start Painting Fog");
            if (s.ActivePaintMask == null)
                s.ActivePaintMask = FogPaintTool.CreatePaintMaskAsset(s, s.paintResolution, "FogPaintMask", 0f);
            s.enablePaintMask = true;
            EditorUtility.SetDirty(feature);
            FogSimulationEditorWindow.OpenPaint();
            FogPaintTool.Mode = FogPaintMode.Add;
            FogPaintTool.SetEnabled(true, feature);
        }

        private static bool HasPaint(FogSimulationSettings s)
        {
            for (int i = 0; i < s.PaintLayers.Count; i++)
                if (s.PaintLayers[i].AddsFog && HasPaint(s.PaintLayers[i].mask)) return true;
            return false;
        }

        private static bool HasPaint(Texture2D mask)
        {
            if (mask == null || !mask.isReadable || mask.format != TextureFormat.RGBA32) return mask != null;
            const int step = 97;
            var pixels = mask.GetPixelData<Color32>(0);
            for (int i = 0; i < pixels.Length; i += step)
                if (pixels[i].r > 8) return true;
            return false;
        }
        #endregion

        #region AllAtOnce
        public static void SetUp(FogSetupScenario scenario)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Fog Simulation Setup");
            int group = Undo.GetCurrentGroup();
            FixIfMissing(CheckFeature, FixFeature);
            if (FogSetupGuide.Needs(scenario, FogSetupTask.Tag)) FixIfMissing(CheckTag, FixTag);
            if (FogSetupGuide.Needs(scenario, FogSetupTask.Layer)) FixIfMissing(CheckLayer, FixLayer);
            if (FogSetupGuide.Needs(scenario, FogSetupTask.Controller)) FixIfMissing(CheckController, FixController);
            if (FogSetupGuide.Needs(scenario, FogSetupTask.Player))
            {
                var character = Object.FindFirstObjectByType<CharacterController>();
                if (character != null) TagPlayer(character.gameObject);
            }
            if (FogSetupGuide.Needs(scenario, FogSetupTask.Floor) && Object.FindFirstObjectByType<Terrain>() != null) FixIfMissing(CheckGround, FixGround);
            if (FogSetupGuide.Needs(scenario, FogSetupTask.Area) && CheckArea().Button != null) FixArea();
            if (FogSetupGuide.Needs(scenario, FogSetupTask.Paint)) FixIfMissing(CheckPaint, FixPaint);
            Undo.CollapseUndoOperations(group);
        }

        private static void FixIfMissing(System.Func<FogSetupResult> check, System.Action fix)
        {
            FogSetupResult result = check();
            if (result.State != FogSetupState.Done && result.Button != null) fix();
        }
        #endregion

        #region DemoScene
        public static bool HasDemoScene => DemoScenePath() != null;

        public static void OpenDemoScene()
        {
            string path = DemoScenePath();
            if (path == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(path);
        }

        private static string DemoScenePath()
        {
            string[] found = AssetDatabase.FindAssets($"{DemoSceneName} t:Scene");
            return found.Length > 0 ? AssetDatabase.GUIDToAssetPath(found[0]) : null;
        }
        #endregion
    }
}
