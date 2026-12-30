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
        #endregion

        #region PublicAccessors
        public static FogSimulationFeature Instance { get; private set; }

        public Texture DensityPreviewTexture => _pass?.DensityTexture;
        public Texture ZoneMapPreviewTexture => _pass?.ZoneMapTexture;
        public Texture BoundaryMaskPreviewTexture => _pass?.BoundaryMaskTexture;
        public Texture PaintMaskPreviewTexture => _pass?.PaintPreviewTexture;
        public Vector2 LastPlayerUV => _pass != null ? _pass.LastPlayerUV : Vector2.one * 0.5f;
        public float LastPlayerSpeed => _pass != null ? _pass.LastPlayerSpeed : 0f;
        public bool HasPlayer => _pass != null && _pass.PlayerTransform != null;
        public string PlayerName => _pass != null && _pass.PlayerTransform != null ? _pass.PlayerTransform.name : string.Empty;
        public int ActiveZoneCount => _pass != null ? _pass.ActiveZoneCount : 0;
        public int ActiveBoundaryCount => _pass != null ? _pass.ActiveBoundaryCount : 0;
        public bool IsBoundaryLayerMissing => _pass != null && _pass.IsBoundaryLayerMissing;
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

            _pass = new FogSimulationPass();
            _pass.Setup(_material);
            _pass.Settings = settings;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (_pass == null || _material == null) return;
            if (!settings.enabled) return;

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

        protected override void Dispose(bool disposing)
        {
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
