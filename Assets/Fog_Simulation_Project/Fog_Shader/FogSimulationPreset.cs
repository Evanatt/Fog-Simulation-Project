// =============================================================================
// FogSimulationPreset.cs
// ScriptableObject preset storing a full snapshot of FogSimulationSettings.
// Stored inside Assets/Fog_Simulation_Project/Fog_Shader/Presets/ so presets
// ship with the project / package for the community.
// =============================================================================
using UnityEngine;

namespace FogSimulation
{
    [CreateAssetMenu(fileName = "NewFogPreset", menuName = "Fog Simulation/Preset", order = 100)]
    public class FogSimulationPreset : ScriptableObject
    {
        [TextArea(1, 3)]
        public string description;

        public FogSimulationSettings settings = new FogSimulationSettings();

        /// <summary>Copies all settings from this preset into target.</summary>
        public void ApplyTo(FogSimulationSettings target)
        {
            if (target == null || settings == null) return;
            CopySettings(settings, target);
        }

        /// <summary>Captures all settings from source into this preset.</summary>
        public void CaptureFrom(FogSimulationSettings source)
        {
            if (source == null) return;
            if (settings == null) settings = new FogSimulationSettings();
            CopySettings(source, settings);
        }

        public static void CopySettings(FogSimulationSettings src, FogSimulationSettings dst)
        {
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(src), dst);
            // Explicitly copy Object / AnimationCurve references so they are never lost
            dst.noiseTexture = src.noiseTexture;
            if (src.fogDensityCurve != null)
                dst.fogDensityCurve = new AnimationCurve(src.fogDensityCurve.keys);
        }
    }
}
