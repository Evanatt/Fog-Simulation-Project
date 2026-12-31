using UnityEngine;

namespace FogSimulation
{
    [CreateAssetMenu(fileName = "NewFogPreset", menuName = "Fog Simulation/Preset", order = 100)]
    public class FogSimulationPreset : ScriptableObject
    {
        [TextArea(1, 3)]
        public string description;

        public Texture2D thumbnail;

        public FogSimulationSettings settings = new FogSimulationSettings();

        public void ApplyTo(FogSimulationSettings target)
        {
            if (target == null || settings == null) return;
            bool enabled = target.enabled;
            bool simulateInEditMode = target.simulateInEditMode;
            var scene = new FogSceneData();
            scene.CaptureFrom(target);

            CopySettings(settings, target);

            scene.ApplyTo(target);
            target.enabled = enabled;
            target.simulateInEditMode = simulateInEditMode;
        }

        public void CaptureFrom(FogSimulationSettings source)
        {
            if (source == null) return;
            if (settings == null) settings = new FogSimulationSettings();
            CopySettings(source, settings);
            new FogSceneData().ApplyTo(settings);
        }

        public static void CopySettings(FogSimulationSettings src, FogSimulationSettings dst)
        {
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(src), dst);
            dst.noiseTexture = src.noiseTexture;
            dst.PaintLayers = FogPaintLayer.CloneAll(src.PaintLayers);
            dst.reliefMapAsset = src.reliefMapAsset;
            dst.wallMapAsset = src.wallMapAsset;
            if (src.fogDensityCurve != null)
                dst.fogDensityCurve = new AnimationCurve(src.fogDensityCurve.keys);
        }
    }
}
