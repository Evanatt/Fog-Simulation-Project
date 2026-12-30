using UnityEngine;

namespace FogSimulation
{
    [CreateAssetMenu(fileName = "NewFogPreset", menuName = "Fog Simulation/Preset", order = 100)]
    public class FogSimulationPreset : ScriptableObject
    {
        [TextArea(1, 3)]
        public string description;

        public FogSimulationSettings settings = new FogSimulationSettings();

        public void ApplyTo(FogSimulationSettings target)
        {
            if (target == null || settings == null) return;
            CopySettings(settings, target);
        }

        public void CaptureFrom(FogSimulationSettings source)
        {
            if (source == null) return;
            if (settings == null) settings = new FogSimulationSettings();
            CopySettings(source, settings);
        }

        public static void CopySettings(FogSimulationSettings src, FogSimulationSettings dst)
        {
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(src), dst);
            dst.noiseTexture = src.noiseTexture;
            dst.paintMaskAsset = src.paintMaskAsset;
            if (src.fogDensityCurve != null)
                dst.fogDensityCurve = new AnimationCurve(src.fogDensityCurve.keys);
        }
    }
}
