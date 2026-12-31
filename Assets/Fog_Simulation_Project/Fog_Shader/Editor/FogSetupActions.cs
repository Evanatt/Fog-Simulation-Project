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
            if (Pipeline != null) return new FogSetupResult(FogSetupState.Done, $"Using {Pipeline.name}.");
            UniversalRenderPipelineAsset found = FindPipelineAsset();
            return found != null
                ? new FogSetupResult(FogSetupState.Missing, "The project is not using URP. This changes how every scene is drawn.", $"Use {found.name}")
                : new FogSetupResult(FogSetupState.Missing, "Create a URP Asset with Assets > Create > Rendering, then come back.");
        }

        public static void FixPipeline()
        {
            UniversalRenderPipelineAsset found = FindPipelineAsset();
            if (found == null) return;
            bool accepted = EditorUtility.DisplayDialog("Fog Simulation",
                $"The project will use \"{found.name}\" to draw every scene. Materials made for another pipeline can turn pink.", "Use It", "Cancel");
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
            if (settings == null) return new FogSetupResult(FogSetupState.Missing, "Needs URP first.");
            return settings.enableRenderCompatibilityMode
                ? new FogSetupResult(FogSetupState.Missing, "Compatibility Mode is on, so the fog cannot draw.", "Turn It Off")
                : new FogSetupResult(FogSetupState.Done, "On.");
        }

        public static void FixRenderGraph()
        {
            RenderGraphSettings settings = GraphSettings;
            if (settings == null) return;
            bool accepted = EditorUtility.DisplayDialog("Fog Simulation",
                "Compatibility Mode will be turned off for the whole project. Older custom render passes can stop working.", "Turn It Off", "Cancel");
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
            return new FogSetupResult(FogSetupState.Done, "On.");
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
            if (renderer == null) return new FogSetupResult(FogSetupState.Missing, "Needs URP first.");
            FogSimulationFeature feature = FindFeature(renderer);
            if (feature == null) return new FogSetupResult(FogSetupState.Missing, $"{renderer.name} does not draw the fog yet.", "Add Fog");
            if (!feature.isActive || !feature.settings.enabled) return new FogSetupResult(FogSetupState.Missing, $"The fog is turned off in {renderer.name}.", "Turn It On");

            string without = QualityLevelsWithoutFog();
            return string.IsNullOrEmpty(without)
                ? new FogSetupResult(FogSetupState.Done, $"Ready in {renderer.name}.")
                : new FogSetupResult(FogSetupState.Done, $"Ready in {renderer.name}. These quality levels draw no fog: {without}.");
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
                ? new FogSetupResult(FogSetupState.Done, $"\"{GroundTag}\" exists.")
                : new FogSetupResult(FogSetupState.Missing, $"\"{GroundTag}\" marks the floor: you can paint fog on it and it never counts as a wall.", "Create Tag");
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
                    ? new FogSetupResult(FogSetupState.Missing, $"Objects on \"{IgnoreLayer}\" never stop the fog, such as props or invisible triggers.", "Create Layer")
                    : new FogSetupResult(FogSetupState.Suggested, $"All 32 layers are in use, so \"{IgnoreLayer}\" cannot be created. The fog works without it.");
            }
            FogSimulationFeature feature = Feature;
            if (feature != null && (feature.settings.wallMask.value & (1 << layer)) != 0)
                return new FogSetupResult(FogSetupState.Suggested, $"\"{IgnoreLayer}\" exists, but the wall detection still includes it.", "Leave It Out");
            return new FogSetupResult(FogSetupState.Done, $"\"{IgnoreLayer}\" exists. Objects on it never stop the fog.");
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
                ? new FogSetupResult(FogSetupState.Done, "It is in the scene.")
                : new FogSetupResult(FogSetupState.Missing, "One per scene. It tells the fog where the player is.", "Add");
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
                    ? new FogSetupResult(FogSetupState.Done, $"{player.name} moves the fog.")
                    : new FogSetupResult(FogSetupState.Suggested, $"{player.name} has no Collider, so landings and hits are less precise.");
            }

            GameObject candidate = PlayerCandidate();
            return candidate != null
                ? new FogSetupResult(FogSetupState.Missing, "The fog follows the object tagged \"Player\".", $"Use {candidate.name}")
                : new FogSetupResult(FogSetupState.Missing, "Select your character in the Hierarchy and a button will appear here.");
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
            if (ground != null) return new FogSetupResult(FogSetupState.Done, $"{ground.name} is tagged \"{GroundTag}\".");
            GameObject candidate = GroundCandidate();
            return candidate != null
                ? new FogSetupResult(FogSetupState.Missing, "Tag the floor so you can paint on it.", $"Tag {candidate.name}")
                : new FogSetupResult(FogSetupState.Missing, "Select the floor in the Hierarchy and a button will appear here.");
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
            if (feature == null) return new FogSetupResult(FogSetupState.Missing, "Needs the fog in the renderer first.");
            FogSimulationSettings s = feature.settings;
            if (s.useZones && FogZone.Active.Count > 0)
                return new FogSetupResult(FogSetupState.Done, FogZone.Active.Count == 1 ? "1 Fog Zone in the scene." : $"{FogZone.Active.Count} Fog Zones in the scene.");
            if (s.useZones)
                return new FogSetupResult(FogSetupState.Missing, "Fog Zones are on, but the scene has none, so there is no fog.", "Add Fog Zone");
            if (s.enablePaintMask && s.paintMaskAsset != null)
                return new FogSetupResult(FogSetupState.Done, "Using the painted area.");
            return FogZone.Active.Count > 0
                ? new FogSetupResult(FogSetupState.Missing, "The scene has Fog Zones, but they are turned off.", "Turn Them On")
                : new FogSetupResult(FogSetupState.Suggested, "The fog covers everything. A Fog Zone keeps it in one place.", "Add Fog Zone");
        }

        public static void FixArea()
        {
            FogSimulationFeature feature = Feature;
            if (feature == null) return;
            if (FogZone.Active.Count == 0) CreateZone(feature.settings);
            Undo.RecordObject(feature, "Use Fog Zones");
            feature.settings.useZones = true;
            EditorUtility.SetDirty(feature);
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
            if (feature == null) return new FogSetupResult(FogSetupState.Suggested, "Needs the fog in the renderer first.");
            FogSimulationSettings s = feature.settings;
            if (!s.enableWalls || s.wallMapAsset == null)
                return new FogSetupResult(FogSetupState.Suggested, "Optional. The fog stops at walls and splashes against them.", FogWallBaker.TryGetArea(s, out _, out _) ? "Detect Walls" : null);
            return FogWallBaker.CoversArea(s)
                ? new FogSetupResult(FogSetupState.Done, "Walls detected.")
                : new FogSetupResult(FogSetupState.Suggested, "A Fog Zone is outside the detected area.", "Detect Again");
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

        #region AllAtOnce
        public static void SetUpEverything()
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Fog Simulation Setup");
            int group = Undo.GetCurrentGroup();
            FixIfMissing(CheckFeature, FixFeature);
            FixIfMissing(CheckTag, FixTag);
            FixIfMissing(CheckLayer, FixLayer);
            FixIfMissing(CheckController, FixController);
            var character = Object.FindFirstObjectByType<CharacterController>();
            if (character != null) TagPlayer(character.gameObject);
            if (Object.FindFirstObjectByType<Terrain>() != null) FixIfMissing(CheckGround, FixGround);
            if (CheckArea().Button != null) FixArea();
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
