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
            bool useZones = target.useZones;
            bool enablePaintMask = target.enablePaintMask;
            Texture2D paintMask = target.paintMaskAsset;
            string paintTag = target.paintTargetTag;
            int paintResolution = target.paintResolution;
            Vector2 paintMin = target.paintWorldMin;
            Vector2 paintMax = target.paintWorldMax;

            CopySettings(settings, target);

            target.useZones = useZones;
            target.enablePaintMask = enablePaintMask;
            target.paintMaskAsset = paintMask;
            target.paintTargetTag = paintTag;
            target.paintResolution = paintResolution;
            target.paintWorldMin = paintMin;
            target.paintWorldMax = paintMax;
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
