// =============================================================================
// FogSimulationFeature.cs
// URP Scriptable Renderer Feature – Fog Simulation
// Unity 6 / URP 17
//
// Setup:
//   1. Add this feature to your URP Renderer asset (PC_Renderer / Universal Renderer)
//   2. Assign the FogSimulation/FlatFogNS shader material
//   3. Add FogController.cs to any scene GameObject
// =============================================================================
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FogSimulation
{
    [DisallowMultipleRendererFeature("Fog Simulation")]
    public class FogSimulationFeature : ScriptableRendererFeature
    {
        // ----------------------------------------------------------------
        // Inspector
        // ----------------------------------------------------------------
        [Tooltip("Settings – also editable from the Fog Simulation window (Window > Fog Simulation)")]
        public FogSimulationSettings settings = new FogSimulationSettings();

        [Tooltip("Shader: FogSimulation/FlatFogNS  (auto-assigned if null)")]
        public Shader fogShader;

        // ----------------------------------------------------------------
        // Internal
        // ----------------------------------------------------------------
        private FogSimulationPass _pass;
        private Material          _material;

        // Static reference so FogController can reach settings at runtime
        public static FogSimulationFeature Instance { get; private set; }

        // Preview accessors for EditorWindow
        public Texture DensityPreviewTexture => _pass?.DensityTexture;
        public Vector2 LastPlayerUV          => _pass != null ? _pass.LastPlayerUV : Vector2.one * 0.5f;
        public float   LastPlayerSpeed       => _pass != null ? _pass.LastPlayerSpeed : 0f;
        public bool    HasPlayer             => _pass != null && _pass.PlayerTransform != null;
        public string  PlayerName            => _pass != null && _pass.PlayerTransform != null ? _pass.PlayerTransform.name : string.Empty;

        // ----------------------------------------------------------------
        // ScriptableRendererFeature
        // ----------------------------------------------------------------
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

            // ⭐ SIEMPRE recrear el material: así nunca queda cacheado en un shader viejo
            if (_material != null) CoreUtils.Destroy(_material);
            _material = CoreUtils.CreateEngineMaterial(fogShader);

            _pass = new FogSimulationPass();
            _pass.Setup(_material);
            _pass.Settings = settings;
        }
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (_pass == null || _material == null) return;
            if (!settings.enabled)                 return;

            if (renderingData.cameraData.cameraType == CameraType.Preview ||
                renderingData.cameraData.cameraType == CameraType.Reflection ||
                UniversalRenderer.IsOffscreenDepthTexture(ref renderingData.cameraData))
                return;

            // Request depth texture so FogComposite can reconstruct world position
            _pass.ConfigureInput(ScriptableRenderPassInput.Depth);

            // Inject player from FogController (no parameter overrides)
            _pass.PlayerTransform     = FogController.PlayerTransform;
            _pass.DensityMultiplier   = 1f;
            _pass.WindSpeedMultiplier = 1f;
            _pass.WindOverride        = Vector2.zero;
            _pass.Settings            = settings;

            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            _pass?.ReleaseRenderTextures();
            CoreUtils.Destroy(_material);
        }

        // ----------------------------------------------------------------
        // Editor helpers (called by FogSimulationEditorWindow)
        // ----------------------------------------------------------------
#if UNITY_EDITOR
        public void ForceRebuildPass()
        {
            _pass?.ReleaseRenderTextures();
            Create();
        }
#endif
    }
}
