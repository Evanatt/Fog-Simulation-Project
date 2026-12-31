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
            bool useTerrainFog = target.useTerrainFog;
            Texture2D reliefMap = target.reliefMapAsset;
            Vector2 reliefMin = target.reliefWorldMin;
            Vector2 reliefMax = target.reliefWorldMax;
            float reliefMinY = target.reliefMinY;
            float reliefMaxY = target.reliefMaxY;

            bool enableWalls = target.enableWalls;
            FogWallFilter wallFilter = target.wallFilter;
            LayerMask wallMask = target.wallMask;
            string[] wallTags = target.wallTags != null ? (string[])target.wallTags.Clone() : new string[0];
            float wallMinHeight = target.wallMinHeight;
            float wallDetail = target.wallDetail;
            float wallImpactSpeed = target.wallImpactSpeed;
            Texture2D wallMap = target.wallMapAsset;
            Vector2 wallMin = target.wallWorldMin;
            Vector2 wallMax = target.wallWorldMax;
            float wallCoverage = target.wallCoverage;

            CopySettings(settings, target);

            target.enableWalls = enableWalls;
            target.wallFilter = wallFilter;
            target.wallMask = wallMask;
            target.wallTags = wallTags;
            target.wallMinHeight = wallMinHeight;
            target.wallDetail = wallDetail;
            target.wallImpactSpeed = wallImpactSpeed;
            target.wallMapAsset = wallMap;
            target.wallWorldMin = wallMin;
            target.wallWorldMax = wallMax;
            target.wallCoverage = wallCoverage;

            target.useZones = useZones;
            target.enablePaintMask = enablePaintMask;
            target.paintMaskAsset = paintMask;
            target.paintTargetTag = paintTag;
            target.paintResolution = paintResolution;
            target.paintWorldMin = paintMin;
            target.paintWorldMax = paintMax;
            target.useTerrainFog = useTerrainFog;
            target.reliefMapAsset = reliefMap;
            target.reliefWorldMin = reliefMin;
            target.reliefWorldMax = reliefMax;
            target.reliefMinY = reliefMinY;
            target.reliefMaxY = reliefMaxY;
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
            dst.reliefMapAsset = src.reliefMapAsset;
            dst.wallMapAsset = src.wallMapAsset;
            if (src.fogDensityCurve != null)
                dst.fogDensityCurve = new AnimationCurve(src.fogDensityCurve.keys);
        }
    }
}
