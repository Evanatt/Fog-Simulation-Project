using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FogSimulation.Editor
{
    public static class FogLookGallery
    {
        #region State
        private const float CardWidth = 104f;
        private const float ImageHeight = 65f;
        private const float LabelHeight = 18f;
        private const float Gap = 6f;
        private const int ThumbnailWidth = 512;
        private const int ThumbnailHeight = 256;
        private static GUIStyle _nameStyle;
        #endregion

        #region Grid
        public static int Draw(List<FogSimulationPreset> presets, int selected)
        {
            _nameStyle ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };

            int clicked = -1;
            int start = 0;
            while (start < presets.Count)
            {
                string folder = FolderOf(presets[start]);
                int end = start + 1;
                while (end < presets.Count && FolderOf(presets[end]) == folder) end++;
                EditorGUILayout.LabelField(Path.GetFileName(folder), EditorStyles.boldLabel);
                int hit = DrawGroup(presets, start, end, selected);
                if (hit >= 0) clicked = hit;
                start = end;
            }
            return clicked;
        }

        private static int DrawGroup(List<FogSimulationPreset> presets, int start, int end, int selected)
        {
            float width = EditorGUIUtility.currentViewWidth - 48f;
            int columns = Mathf.Max(Mathf.FloorToInt((width + Gap) / (CardWidth + Gap)), 1);
            int rows = (end - start + columns - 1) / columns;
            float cardHeight = ImageHeight + LabelHeight;
            Rect area = GUILayoutUtility.GetRect(width, rows * (cardHeight + Gap), GUILayout.ExpandWidth(true));
            int clicked = -1;
            for (int i = start; i < end; i++)
            {
                int slot = i - start;
                var card = new Rect(area.x + 14f + slot % columns * (CardWidth + Gap), area.y + slot / columns * (cardHeight + Gap), CardWidth, cardHeight);
                if (DrawCard(card, presets[i], i == selected)) clicked = i;
            }
            return clicked;
        }

        private static bool DrawCard(Rect card, FogSimulationPreset preset, bool selected)
        {
            if (preset == null) return false;
            bool hover = card.Contains(Event.current.mousePosition);
            if (Event.current.type == EventType.Repaint)
            {
                Color frame = selected ? new Color(0.24f, 0.62f, 0.95f) : hover ? new Color(0.55f, 0.55f, 0.55f) : new Color(0f, 0f, 0f, 0.35f);
                EditorGUI.DrawRect(card, frame);
                var image = new Rect(card.x + 2f, card.y + 2f, card.width - 4f, ImageHeight - 2f);
                if (preset.thumbnail != null) GUI.DrawTexture(image, preset.thumbnail, ScaleMode.ScaleAndCrop);
                else DrawSwatch(image, preset.settings.fogColor);
                var label = new Rect(card.x + 2f, card.y + ImageHeight, card.width - 4f, LabelHeight - 2f);
                EditorGUI.DrawRect(label, EditorGUIUtility.isProSkin ? new Color(0.18f, 0.18f, 0.18f) : new Color(0.85f, 0.85f, 0.85f));
                _nameStyle.Draw(label, preset.name, false, false, false, false);
            }
            return GUI.Button(card, new GUIContent(string.Empty, Tooltip(preset)), GUIStyle.none);
        }

        private static string Tooltip(FogSimulationPreset preset)
        {
            return string.IsNullOrWhiteSpace(preset.description) ? preset.name : preset.description;
        }

        private static void DrawSwatch(Rect rect, Color fog)
        {
            fog.a = 1f;
            const int bands = 6;
            for (int i = 0; i < bands; i++)
            {
                float t = i / (bands - 1f);
                float height = rect.height / bands;
                EditorGUI.DrawRect(new Rect(rect.x, rect.y + i * height, rect.width, height + 1f), Color.Lerp(new Color(0.12f, 0.15f, 0.18f), fog, t));
            }
        }
        #endregion

        #region Folders
        public static string FolderOf(FogSimulationPreset preset)
        {
            string path = preset != null ? AssetDatabase.GetAssetPath(preset) : string.Empty;
            return string.IsNullOrEmpty(path) ? string.Empty : Path.GetDirectoryName(path).Replace('\\', '/');
        }

        public static int Compare(FogSimulationPreset a, FogSimulationPreset b)
        {
            int folder = string.CompareOrdinal(FolderOf(a), FolderOf(b));
            return folder != 0 ? folder : string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase);
        }

        public static string FindDemoScene(FogSimulationPreset preset)
        {
            string folder = FolderOf(preset);
            if (string.IsNullOrEmpty(folder)) return null;
            string first = null;
            foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == preset.name) return path;
                if (first == null && Path.GetDirectoryName(path).Replace('\\', '/') == folder) first = path;
            }
            return first;
        }

        public static void OpenScene(string path)
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(path);
        }
        #endregion

        #region Thumbnail
        public static Camera ThumbnailCamera
        {
            get
            {
                if (Application.isPlaying && Camera.main != null) return Camera.main;
                return SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera : null;
            }
        }

        public static void CaptureThumbnail(FogSimulationPreset preset)
        {
            Camera camera = ThumbnailCamera;
            string folder = FolderOf(preset);
            if (camera == null || string.IsNullOrEmpty(folder)) return;

            RenderTexture target = RenderTexture.GetTemporary(ThumbnailWidth, ThumbnailHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previousTarget = camera.targetTexture;
            RenderTexture previousActive = RenderTexture.active;
            var picture = new Texture2D(ThumbnailWidth, ThumbnailHeight, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0f, 0f, ThumbnailWidth, ThumbnailHeight), 0, 0);
                picture.Apply(false, false);
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
            }

            string existing = preset.thumbnail != null ? AssetDatabase.GetAssetPath(preset.thumbnail) : string.Empty;
            string path = existing == $"{folder}/{preset.name}_Preview.png"
                ? existing
                : AssetDatabase.GenerateUniqueAssetPath($"{folder}/{preset.name}_Preview.png");
            File.WriteAllBytes(path, picture.EncodeToPNG());
            Object.DestroyImmediate(picture);
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.mipmapEnabled = false;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }

            Undo.RecordObject(preset, "Capture Look Thumbnail");
            preset.thumbnail = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            EditorUtility.SetDirty(preset);
            AssetDatabase.SaveAssetIfDirty(preset);
        }
        #endregion
    }
}
