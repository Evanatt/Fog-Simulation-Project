using UnityEngine;

namespace FogSimulation.Demo
{
    public class FogDemoPresets : MonoBehaviour
    {
        [Header("Presets")]
        [Tooltip("Element 0 is key 1, element 1 is key 2, and so on up to key 9.")]
        public FogSimulationPreset[] presets = new FogSimulationPreset[5];

        private const int MaxKeys = 9;

        private FogSimulationFeature _feature;
        private FogSimulationPreset _originalLook;

        void Update()
        {
            int count = Mathf.Min(presets.Length, MaxKeys);
            for (int i = 0; i < count; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))
                {
                    Apply(presets[i]);
                    return;
                }
            }
        }

        void OnDisable()
        {
            if (_originalLook == null) return;
            if (_feature != null)
            {
                _originalLook.ApplyTo(_feature.settings);
                FogSimulationPass.MarkPaintMaskDirty();
            }
            Destroy(_originalLook);
            _originalLook = null;
            _feature = null;
        }

        private void Apply(FogSimulationPreset preset)
        {
            if (preset == null) return;
            if (_originalLook == null && !SaveOriginalLook()) return;
            preset.ApplyTo(_feature.settings);
            FogSimulationPass.MarkPaintMaskDirty();
        }

        private bool SaveOriginalLook()
        {
            _feature = FogSimulationFeature.Instance;
            if (_feature == null) return false;
            _originalLook = ScriptableObject.CreateInstance<FogSimulationPreset>();
            _originalLook.CaptureFrom(_feature.settings);
            return true;
        }
    }
}
