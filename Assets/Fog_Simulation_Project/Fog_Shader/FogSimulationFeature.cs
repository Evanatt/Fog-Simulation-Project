using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FogSimulation
{
    [DisallowMultipleRendererFeature("Fog Simulation")]
    public class FogSimulationFeature : ScriptableRendererFeature
    {
        #region Config
        public FogSimulationSettings settings = new FogSimulationSettings();
        public Shader fogShader;
        #endregion

        #region Internal
        private FogSimulationPass _pass;
        private Material _material;
        private static int s_AppliedFrameLimit;
        #endregion

        #region PublicAccessors
        public static FogSimulationFeature Instance { get; private set; }

        public Texture DensityPreviewTexture => _pass?.DensityTexture;
        public Texture ZoneMapPreviewTexture => _pass?.ZoneMapTexture;
        public Texture PaintMaskPreviewTexture => _pass?.PaintPreviewTexture;
        public Vector2 LastPlayerUV => _pass != null ? _pass.LastPlayerUV : Vector2.one * 0.5f;
        public float LastPlayerSpeed => _pass != null ? _pass.LastPlayerSpeed : 0f;
        public bool HasPlayer => _pass != null && _pass.PlayerTransform != null;
        public string PlayerName => _pass != null && _pass.PlayerTransform != null ? _pass.PlayerTransform.name : string.Empty;
        public int ActiveZoneCount => _pass != null ? _pass.ActiveZoneCount : 0;
        public FogSimulationPass ActivePass => _pass;
        #endregion

        #region Lifecycle
        public override void Create()
        {
            Instance = this;
            if (fogShader == null)
                fogShader = Shader.Find("FogSimulation/FlatFogNS");
            if (fogShader == null)
            {
                Debug.LogError("[FogSimulation] Shader 'FogSimulation/FlatFogNS' not found.");
                return;
            }

            if (_material != null) CoreUtils.Destroy(_material);
            _material = CoreUtils.CreateEngineMaterial(fogShader);

            _pass?.ReleaseRenderTextures();
            _pass = new FogSimulationPass();
            _pass.Setup(_material);
            _pass.Settings = settings;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            UpdateFrameLimit();
            if (_pass == null || _material == null) return;
            if (!settings.enabled) return;
            if (!Application.isPlaying && !settings.simulateInEditMode) return;

            if (renderingData.cameraData.cameraType == CameraType.Preview ||
                renderingData.cameraData.cameraType == CameraType.Reflection ||
                UniversalRenderer.IsOffscreenDepthTexture(ref renderingData.cameraData))
                return;

            _pass.ConfigureInput(ScriptableRenderPassInput.Depth);

            _pass.PlayerTransform = FogController.PlayerTransform;
            _pass.DensityMultiplier = 1f;
            _pass.WindSpeedMultiplier = 1f;
            _pass.WindOverride = Vector2.zero;
            _pass.Settings = settings;

            renderer.EnqueuePass(_pass);
        }

        private void UpdateFrameLimit()
        {
            int limit = Application.isPlaying && settings.enabled ? settings.playModeFrameLimit : 0;
            if (limit == s_AppliedFrameLimit) return;

            bool ownsLimit = s_AppliedFrameLimit > 0 && Application.targetFrameRate == s_AppliedFrameLimit;
            if (Application.targetFrameRate > 0 && !ownsLimit)
            {
                s_AppliedFrameLimit = limit;
                return;
            }

            Application.targetFrameRate = limit > 0 ? limit : -1;
            s_AppliedFrameLimit = limit;
        }

        protected override void Dispose(bool disposing)
        {
            if (s_AppliedFrameLimit > 0 && Application.targetFrameRate == s_AppliedFrameLimit)
                Application.targetFrameRate = -1;
            s_AppliedFrameLimit = 0;
            _pass?.ReleaseRenderTextures();
            CoreUtils.Destroy(_material);
        }
        #endregion

        #region EditorHelpers
#if UNITY_EDITOR
        public void ForceRebuildPass()
        {
            _pass?.ReleaseRenderTextures();
            Create();
        }
#endif
        #endregion
    }
}
