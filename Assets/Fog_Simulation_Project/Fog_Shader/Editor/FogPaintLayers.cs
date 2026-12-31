using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FogSimulation.Editor
{
    public static class FogPaintLayers
    {
        #region Queries
        public static Texture2D AnyMask(FogSimulationSettings s)
        {
            if (s.ActivePaintMask != null) return s.ActivePaintMask;
            List<FogPaintLayer> layers = s.PaintLayers;
            for (int i = 0; i < layers.Count; i++)
                if (layers[i].mask != null) return layers[i].mask;
            return null;
        }

        public static bool HasTextures(FogSimulationSettings s)
        {
            List<FogPaintLayer> layers = s.PaintLayers;
            for (int i = 0; i < layers.Count; i++)
                if (layers[i].mask != null || layers[i].color != null || layers[i].zoneColor != null) return true;
            return false;
        }

        public static string[] Names(FogSimulationSettings s)
        {
            List<FogPaintLayer> layers = s.PaintLayers;
            var names = new string[layers.Count];
            for (int i = 0; i < names.Length; i++)
                names[i] = $"{i + 1}. {layers[i].name}";
            return names;
        }
        #endregion

        #region Edit
        public static void Add(FogSimulationFeature feature)
        {
            FogSimulationSettings s = feature.settings;
            if (s.PaintLayers.Count >= FogPaintLayer.MaxLayers) return;
            Undo.RecordObject(feature, "Add Fog Paint Layer");
            s.PaintLayers.Add(new FogPaintLayer { name = $"Layer {s.PaintLayers.Count + 1}" });
            Select(feature, s.PaintLayers.Count - 1);
        }

        private static void Duplicate(FogSimulationFeature feature)
        {
            FogSimulationSettings s = feature.settings;
            FogPaintLayer source = s.ActiveLayer;
            if (source == null || s.PaintLayers.Count >= FogPaintLayer.MaxLayers) return;
            Undo.RecordObject(feature, "Duplicate Fog Paint Layer");
            FogPaintLayer copy = source.Clone();
            copy.name = $"{source.name} Copy";
            copy.mask = CopyTexture(source.mask);
            copy.color = CopyTexture(source.color);
            copy.zoneColor = CopyTexture(source.zoneColor);
            copy.fromLights = false;
            copy.bakedLights = new Vector4[0];
            int index = Mathf.Clamp(s.activePaintLayer, 0, s.PaintLayers.Count - 1) + 1;
            s.PaintLayers.Insert(index, copy);
            Select(feature, index);
        }

        private static void Remove(FogSimulationFeature feature)
        {
            FogSimulationSettings s = feature.settings;
            if (s.PaintLayers.Count == 0) return;
            Undo.RecordObject(feature, "Remove Fog Paint Layer");
            int index = Mathf.Clamp(s.activePaintLayer, 0, s.PaintLayers.Count - 1);
            s.PaintLayers.RemoveAt(index);
            Select(feature, Mathf.Max(index - 1, 0));
        }

        private static void Move(FogSimulationFeature feature, int offset)
        {
            FogSimulationSettings s = feature.settings;
            int from = Mathf.Clamp(s.activePaintLayer, 0, s.PaintLayers.Count - 1);
            int to = from + offset;
            if (to < 0 || to >= s.PaintLayers.Count) return;
            Undo.RecordObject(feature, "Move Fog Paint Layer");
            (s.PaintLayers[from], s.PaintLayers[to]) = (s.PaintLayers[to], s.PaintLayers[from]);
            Select(feature, to);
        }

        public static void Select(FogSimulationFeature feature, int index)
        {
            feature.settings.activePaintLayer = index;
            GUIUtility.keyboardControl = 0;
            MarkChanged(feature);
        }

        public static void MarkChanged(FogSimulationFeature feature)
        {
            EditorUtility.SetDirty(feature);
            FogSimulationPass.MarkPaintMaskDirty();
            FogPaintOverlay.Invalidate();
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }

        private static Texture2D CopyTexture(Texture2D source)
        {
            if (source == null) return null;
            string from = AssetDatabase.GetAssetPath(source);
            if (string.IsNullOrEmpty(from) || !AssetDatabase.IsMainAsset(source)) return source;
            AssetDatabase.SaveAssetIfDirty(source);
            string to = AssetDatabase.GenerateUniqueAssetPath($"{Path.GetDirectoryName(from).Replace('\\', '/')}/{source.name}_Copy.asset");
            return AssetDatabase.CopyAsset(from, to) ? AssetDatabase.LoadAssetAtPath<Texture2D>(to) : source;
        }
        #endregion

        #region Gui
        public static void Draw(FogSimulationFeature feature)
        {
            FogSimulationSettings s = feature.settings;
            List<FogPaintLayer> layers = s.PaintLayers;
            int indent = EditorGUI.indentLevel;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(new GUIContent("Layers", "The brush paints on the selected layer. Turn layers on and off to compare versions of the fog."), EditorStyles.boldLabel);
                EditorGUI.indentLevel = 0;
                if (layers.Count == 0)
                    EditorGUILayout.LabelField("The first layer is created when you start to paint.", EditorStyles.wordWrappedMiniLabel);

                int active = Mathf.Clamp(s.activePaintLayer, 0, Mathf.Max(layers.Count - 1, 0));
                for (int i = layers.Count - 1; i >= 0; i--)
                    DrawRow(feature, layers[i], i, i == active);

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(layers.Count >= FogPaintLayer.MaxLayers))
                    {
                        if (GUILayout.Button("Add Layer", EditorStyles.miniButton)) Add(feature);
                        using (new EditorGUI.DisabledScope(layers.Count == 0))
                            if (GUILayout.Button("Duplicate", EditorStyles.miniButton)) Duplicate(feature);
                    }
                    using (new EditorGUI.DisabledScope(active >= layers.Count - 1))
                        if (GUILayout.Button(new GUIContent("Up", "Colors on upper layers cover the ones below."), EditorStyles.miniButton, GUILayout.Width(42f))) Move(feature, 1);
                    using (new EditorGUI.DisabledScope(active <= 0 || layers.Count == 0))
                        if (GUILayout.Button(new GUIContent("Down", "Colors on upper layers cover the ones below."), EditorStyles.miniButton, GUILayout.Width(46f))) Move(feature, -1);
                    using (new EditorGUI.DisabledScope(layers.Count == 0))
                        if (GUILayout.Button(new GUIContent("Remove", "Takes the layer out of the list. Its texture files stay in the project."), EditorStyles.miniButton)) Remove(feature);
                }
            }
            EditorGUI.indentLevel = indent;
        }

        private static void DrawRow(FogSimulationFeature feature, FogPaintLayer layer, int index, bool active)
        {
            using (new EditorGUILayout.HorizontalScope(active ? EditorStyles.helpBox : GUIStyle.none))
            {
                EditorGUI.BeginChangeCheck();
                bool on = GUILayout.Toggle(layer.enabled, new GUIContent(string.Empty, "Show or hide this layer."), GUILayout.Width(16f));
                string name = layer.name;
                if (active)
                    name = EditorGUILayout.TextField(layer.name, GUILayout.MinWidth(70f));
                else if (GUILayout.Button(new GUIContent(layer.name, "Paint on this layer."), EditorStyles.label, GUILayout.MinWidth(70f)))
                    Select(feature, index);

                GUILayout.Label(Contents(layer), EditorStyles.miniLabel, GUILayout.Width(66f));
                float strength = layer.strength;
                using (new EditorGUI.DisabledScope(!on))
                    strength = EditorGUILayout.Slider(layer.strength, 0f, 1f, GUILayout.MinWidth(90f));

                if (!EditorGUI.EndChangeCheck()) return;
                Undo.RecordObject(feature, "Edit Fog Paint Layer");
                layer.enabled = on;
                layer.name = name;
                layer.strength = strength;
                MarkChanged(feature);
            }
        }

        private static string Contents(FogPaintLayer layer)
        {
            if (layer.fromLights) return "Lights";
            bool color = layer.color != null || (layer.useZoneColors && layer.zoneColor != null);
            if (layer.mask != null) return color ? "Fog, color" : "Fog";
            return color ? "Color" : "Empty";
        }
        #endregion
    }
}
