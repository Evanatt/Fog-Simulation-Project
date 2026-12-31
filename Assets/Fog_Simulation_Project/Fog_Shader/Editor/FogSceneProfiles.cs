using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FogSimulation.Editor
{
    [InitializeOnLoad]
    public static class FogSceneProfiles
    {
        #region Constants
        public const string Folder = "Assets/Fog_Simulation_Project/Fog_Shader/SceneProfiles";
        #endregion

        #region Hooks
        static FogSceneProfiles()
        {
            EditorSceneManager.sceneSaving += (scene, path) => Store(scene, true);
            EditorSceneManager.sceneClosing += (scene, removing) =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode) Store(scene, false);
            };
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (mode != OpenSceneMode.Single) return;
            FogController controller = FindController(scene);
            if (controller != null && controller.sceneProfile != null) Use(controller.sceneProfile);
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                Store(SceneManager.GetActiveScene(), false);
                return;
            }
            if (change != PlayModeStateChange.EnteredEditMode) return;
            FogController controller = FindController(SceneManager.GetActiveScene());
            FogSceneProfile own = controller != null ? controller.sceneProfile : null;
            if (own != null && FogController.LoadedProfile != null && FogController.LoadedProfile != own) Use(own);
        }

        private static void Store(Scene scene, bool withZones)
        {
            if (EditorApplication.isPlaying || scene != SceneManager.GetActiveScene()) return;
            FogController controller = FindController(scene);
            FogSimulationFeature feature = FogSetupActions.Feature;
            if (feature == null || controller == null || controller.sceneProfile == null) return;
            Write(controller.sceneProfile, feature.settings, withZones ? scene : default);
        }

        private static void Use(FogSceneProfile profile)
        {
            FogSimulationFeature feature = FogSetupActions.Feature;
            if (feature == null) return;
            profile.ApplyTo(feature.settings);
            EditorUtility.SetDirty(feature);
            FogPaintOverlay.Invalidate();
            FogWallOverlay.Invalidate();
            SceneView.RepaintAll();
        }
        #endregion

        #region Api
        public static FogController FindController(Scene scene)
        {
            foreach (FogController controller in Resources.FindObjectsOfTypeAll<FogController>())
                if (controller.gameObject.scene == scene && scene.IsValid()) return controller;
            return null;
        }

        public static void Save(FogSceneProfile profile, FogSimulationFeature feature)
        {
            if (profile == null || feature == null) return;
            Undo.RecordObject(profile, "Save Fog Scene Profile");
            Write(profile, feature.settings, SceneManager.GetActiveScene());
        }

        public static FogSceneProfile SaveNew(string name, FogSimulationFeature feature, bool ownMaps)
        {
            string cleanName = string.IsNullOrWhiteSpace(name) ? "FogScene" : name.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
                cleanName = cleanName.Replace(c, '_');

            FogController controller = EnsureController();
            Store(SceneManager.GetActiveScene(), false);
            EnsureFolder();
            string path = AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{cleanName}.asset");
            var profile = ScriptableObject.CreateInstance<FogSceneProfile>();
            AssetDatabase.CreateAsset(profile, path);

            FogSimulationSettings s = feature.settings;
            Undo.RecordObject(feature, "Save Fog Scene Profile");
            if (ownMaps)
            {
                string folder = Path.GetDirectoryName(path).Replace('\\', '/');
                string file = Path.GetFileNameWithoutExtension(path);
                for (int i = 0; i < s.PaintLayers.Count; i++)
                {
                    FogPaintLayer layer = s.PaintLayers[i];
                    string suffix = i == 0 ? string.Empty : (i + 1).ToString();
                    layer.mask = CopyMap(layer.mask, $"{folder}/{file}_Paint{suffix}.asset");
                    layer.color = CopyMap(layer.color, $"{folder}/{file}_Color{suffix}.asset");
                    layer.zoneColor = CopyMap(layer.zoneColor, $"{folder}/{file}_ZoneColor{suffix}.asset");
                }
                s.reliefMapAsset = CopyMap(s.reliefMapAsset, $"{folder}/{file}_Relief.asset");
                s.wallMapAsset = CopyMap(s.wallMapAsset, $"{folder}/{file}_Walls.asset");
                FogSimulationPass.MarkPaintMaskDirty();
                FogSimulationPass.MarkWallMapDirty();
                EditorUtility.SetDirty(feature);
            }

            Write(profile, s, SceneManager.GetActiveScene());
            Link(controller, profile);
            return profile;
        }

        public static void Load(FogSceneProfile profile, FogSimulationFeature feature)
        {
            if (profile == null || feature == null) return;
            bool replaceZones = false;
            if (profile.zones.Count > 0)
            {
                int current = FogZoneActions.FindAll().Count;
                int choice = current == 0 ? 0 : EditorUtility.DisplayDialogComplex("Fog Simulation",
                    $"\"{profile.name}\" has {profile.zones.Count} saved Fog Zones and this scene has {current}. Which ones do you want to use?",
                    "Use the Saved Zones", "Cancel", "Keep the Scene Zones");
                if (choice == 1) return;
                replaceZones = choice == 0;
            }

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Load Fog Scene Profile");
            int group = Undo.GetCurrentGroup();
            Store(SceneManager.GetActiveScene(), true);
            Undo.RecordObject(feature, "Load Fog Scene Profile");
            Use(profile);
            if (replaceZones) RestoreZones(profile);
            Link(EnsureController(), profile);
            Undo.CollapseUndoOperations(group);
        }

        public static void Unlink()
        {
            Store(SceneManager.GetActiveScene(), true);
            FogController controller = FindController(SceneManager.GetActiveScene());
            if (controller != null) Link(controller, null);
        }
        #endregion

        #region Internal
        private static void Write(FogSceneProfile profile, FogSimulationSettings s, Scene zonesFrom)
        {
            string before = EditorJsonUtility.ToJson(profile);
            profile.CaptureFrom(s);
            if (zonesFrom.IsValid())
            {
                profile.zones.Clear();
                foreach (FogZone zone in FogZoneActions.FindAll())
                {
                    if (zone.gameObject.scene != zonesFrom) continue;
                    profile.zones.Add(new FogSceneProfile.SavedZone
                    {
                        name = zone.name,
                        active = zone.gameObject.activeSelf,
                        position = zone.transform.position,
                        rotation = zone.transform.rotation,
                        values = JsonUtility.ToJson(zone)
                    });
                }
            }
            if (EditorJsonUtility.ToJson(profile) != before) EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
        }

        private static void RestoreZones(FogSceneProfile profile)
        {
            Scene scene = SceneManager.GetActiveScene();
            foreach (FogZone zone in FogZoneActions.FindAll())
            {
                if (zone.gameObject.scene != scene) continue;
                bool onlyZone = zone.GetComponents<Component>().Length == 2 && !HasOwnChildren(zone.transform);
                if (onlyZone && !PrefabUtility.IsPartOfPrefabInstance(zone)) Undo.DestroyObjectImmediate(zone.gameObject);
                else Undo.DestroyObjectImmediate(zone);
            }

            foreach (FogSceneProfile.SavedZone saved in profile.zones)
            {
                var go = new GameObject(saved.name);
                go.transform.SetPositionAndRotation(saved.position, saved.rotation);
                var zone = go.AddComponent<FogZone>();
                JsonUtility.FromJsonOverwrite(saved.values, zone);
                go.SetActive(saved.active);
                Undo.RegisterCreatedObjectUndo(go, "Restore Fog Zones");
            }
        }

        private static bool HasOwnChildren(Transform root)
        {
            foreach (Transform child in root)
                if ((child.gameObject.hideFlags & HideFlags.DontSaveInEditor) == 0) return true;
            return false;
        }

        private static FogController EnsureController()
        {
            FogController controller = FindController(SceneManager.GetActiveScene());
            if (controller != null) return controller;
            var go = new GameObject("FogController");
            controller = go.AddComponent<FogController>();
            Undo.RegisterCreatedObjectUndo(go, "Add FogController");
            return controller;
        }

        private static void Link(FogController controller, FogSceneProfile profile)
        {
            Undo.RecordObject(controller, "Link Fog Scene Profile");
            controller.sceneProfile = profile;
            EditorUtility.SetDirty(controller);
            PrefabUtility.RecordPrefabInstancePropertyModifications(controller);
            EditorSceneManager.MarkSceneDirty(controller.gameObject.scene);
        }

        private static Texture2D CopyMap(Texture2D source, string path)
        {
            if (source == null) return null;
            string from = AssetDatabase.GetAssetPath(source);
            if (string.IsNullOrEmpty(from) || !AssetDatabase.IsMainAsset(source)) return source;
            AssetDatabase.SaveAssetIfDirty(source);
            string to = AssetDatabase.GenerateUniqueAssetPath(path);
            return AssetDatabase.CopyAsset(from, to) ? AssetDatabase.LoadAssetAtPath<Texture2D>(to) : source;
        }

        private static void EnsureFolder()
        {
            if (AssetDatabase.IsValidFolder(Folder)) return;
            string parent = Path.GetDirectoryName(Folder).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent))
            {
                Directory.CreateDirectory(parent);
                AssetDatabase.Refresh();
            }
            AssetDatabase.CreateFolder(parent, Path.GetFileName(Folder));
        }
        #endregion
    }
}
