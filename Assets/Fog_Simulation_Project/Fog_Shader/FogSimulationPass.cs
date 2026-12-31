#pragma warning disable CS0672
#pragma warning disable CS0618
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace FogSimulation
{
    public partial class FogSimulationPass : ScriptableRenderPass
    {
        #region PublicConfig
        public FogSimulationSettings Settings;
        public Transform PlayerTransform;
        public float DensityMultiplier = 1f;
        public float WindSpeedMultiplier = 1f;
        public Vector2 WindOverride = Vector2.zero;
        #endregion

        #region ShaderIds
        private static readonly int s_DensityBuffer = Shader.PropertyToID("_DensityBuffer");
        private static readonly int s_VelocityBuffer = Shader.PropertyToID("_VelocityBuffer");
        private static readonly int s_DensityUpper = Shader.PropertyToID("_DensityUpper");
        private static readonly int s_ZoneMapTex = Shader.PropertyToID("_ZoneMapTex");
        private static readonly int s_ZoneFarTex = Shader.PropertyToID("_ZoneFarTex");
        private static readonly int s_ZoneIdTex = Shader.PropertyToID("_ZoneIdTex");
        private static readonly int s_ZoneIdFarTex = Shader.PropertyToID("_ZoneIdFarTex");
        private static readonly int s_ZoneFieldTex = Shader.PropertyToID("_ZoneFieldTex");
        private static readonly int s_PaintMaskTex = Shader.PropertyToID("_PaintMaskTex");
        private static readonly int s_FogHalfTex = Shader.PropertyToID("_FogHalfTex");
        private static readonly int s_FogNoiseTex = Shader.PropertyToID("_FogNoiseTex");
        private static readonly int s_FogCurveTex = Shader.PropertyToID("_FogCurveTex");
        private static readonly int s_UseWalls = Shader.PropertyToID("_UseWalls");
        private static readonly int s_WallTex = Shader.PropertyToID("_WallTex");
        private static readonly int s_WallRect = Shader.PropertyToID("_WallRect");
        private static readonly int s_WallDecode = Shader.PropertyToID("_WallDecode");
        private static readonly int s_WallBounce = Shader.PropertyToID("_WallBounce");
        private static readonly int s_WallPileUp = Shader.PropertyToID("_WallPileUp");
        private static readonly int s_WallImpactSpeed = Shader.PropertyToID("_WallImpactSpeed");
        private static readonly int s_WallBaseTex = Shader.PropertyToID("_WallBaseTex");
        private static readonly int s_WallBaseRect = Shader.PropertyToID("_WallBaseRect");
        private static readonly int s_UseWallBase = Shader.PropertyToID("_UseWallBase");
        private static readonly int s_MovingWallPos = Shader.PropertyToID("_MovingWallPos");
        private static readonly int s_MovingWallSize = Shader.PropertyToID("_MovingWallSize");
        private static readonly int s_MovingWallMotion = Shader.PropertyToID("_MovingWallMotion");
        private static readonly int s_MovingWallCount = Shader.PropertyToID("_MovingWallCount");
        private static readonly int s_WallClimbHeight = Shader.PropertyToID("_WallClimbHeight");
        private static readonly int s_SplashHeight = Shader.PropertyToID("_SplashHeight");
        private static readonly int s_WallClimbWidth = Shader.PropertyToID("_WallClimbWidth");
        private static readonly int s_SplashCellTex = Shader.PropertyToID("_SplashCellTex");
        private static readonly int s_SplashSkipTex = Shader.PropertyToID("_SplashSkipTex");
        private static readonly int s_WallClimbPrev = Shader.PropertyToID("_WallClimbPrev");
        private static readonly int s_WallClimbDelta = Shader.PropertyToID("_WallClimbDelta");
        private static readonly int s_WallClimbStep = Shader.PropertyToID("_WallClimbStep");
        private static readonly int s_WallClimbShift = Shader.PropertyToID("_WallClimbShift");
        private static readonly int s_WallClimbTime = Shader.PropertyToID("_WallClimbTime");
        private static readonly int s_WallClimbTex = Shader.PropertyToID("_WallClimbTex");
        private static readonly int s_DivergenceTex = Shader.PropertyToID("_DivergenceTex");
        private static readonly int s_ShapeNearTex = Shader.PropertyToID("_ShapeNearTex");
        private static readonly int s_ShapeFarTex = Shader.PropertyToID("_ShapeFarTex");
        private static readonly int s_ShapeFarRect = Shader.PropertyToID("_ShapeFarRect");
        private static readonly int s_ShapeUseSim = Shader.PropertyToID("_ShapeUseSim");
        private static readonly int s_PressureRetention = Shader.PropertyToID("_PressureRetention");
        private static readonly int s_WindToUV = Shader.PropertyToID("_WindToUV");
        private static readonly int s_FluidDamping = Shader.PropertyToID("_FluidDamping");
        private static readonly int s_AmbientEddies = Shader.PropertyToID("_AmbientEddies");
        private static readonly int s_EddyTime = Shader.PropertyToID("_EddyTime");
        private static readonly int s_TurbulenceScroll = Shader.PropertyToID("_TurbulenceScroll");
        private static readonly int s_BillowStrength = Shader.PropertyToID("_BillowStrength");
        private static readonly int s_DensityTexel = Shader.PropertyToID("_DensityTexel");
        private static readonly int s_UpperTexel = Shader.PropertyToID("_UpperTexel");
        private static readonly int s_SourcePressure = Shader.PropertyToID("_SourcePressure");

        private static readonly int s_WindDir = Shader.PropertyToID("_WindDir");
        private static readonly int s_WindSpeed = Shader.PropertyToID("_WindSpeed");
        private static readonly int s_RecoveryRate = Shader.PropertyToID("_RecoveryRate");
        private static readonly int s_NoiseScale = Shader.PropertyToID("_NoiseScale");
        private static readonly int s_NoiseTiling = Shader.PropertyToID("_NoiseTiling");
        private static readonly int s_NoiseDistortion = Shader.PropertyToID("_NoiseDistortion");
        private static readonly int s_CurlStrength = Shader.PropertyToID("_CurlStrength");
        private static readonly int s_DeltaTime = Shader.PropertyToID("_DeltaTime");
        private static readonly int s_SimDeltaUV = Shader.PropertyToID("_SimCenterDeltaUV");
        private static readonly int s_FogDensityGlobal = Shader.PropertyToID("_FogDensityGlobal");

        private static readonly int s_PlayerUV = Shader.PropertyToID("_PlayerUV");
        private static readonly int s_PlayerSpeed = Shader.PropertyToID("_PlayerSpeed");
        private static readonly int s_PlayerRadius = Shader.PropertyToID("_PlayerRadius");
        private static readonly int s_PlayerHeightFactor = Shader.PropertyToID("_PlayerHeightFactor");
        private static readonly int s_JumpShockwave = Shader.PropertyToID("_JumpShockwave");
        private static readonly int s_JumpWaveProgress = Shader.PropertyToID("_JumpWaveProgress");
        private static readonly int s_JumpWaveMaxRadius = Shader.PropertyToID("_JumpWaveMaxRadius");
        private static readonly int s_JumpOriginUV = Shader.PropertyToID("_JumpOriginUV");
        private static readonly int s_JumpInertiaVel = Shader.PropertyToID("_JumpInertiaVel");

        private static readonly int s_FogSrcBlend = Shader.PropertyToID("_FogSrcBlend");
        private static readonly int s_FogDstBlend = Shader.PropertyToID("_FogDstBlend");
        private static readonly int s_InvVelRes = Shader.PropertyToID("_InvVelRes");
        private static readonly int s_VorticityStrength = Shader.PropertyToID("_VorticityStrength");
        private static readonly int s_DivergenceStrength = Shader.PropertyToID("_DivergenceStrength");
        private static readonly int s_DebugMode = Shader.PropertyToID("_DebugMode");

        private static readonly int s_SplatCount = Shader.PropertyToID("_SplatCount");
        private static readonly int s_SplatPos = Shader.PropertyToID("_SplatPos");
        private static readonly int s_SplatVel = Shader.PropertyToID("_SplatVel");
        private static readonly int s_ObstacleCount = Shader.PropertyToID("_ObstacleCount");
        private static readonly int s_ObstaclePos = Shader.PropertyToID("_ObstaclePos");
        private static readonly int s_ForceCount = Shader.PropertyToID("_ForceCount");
        private static readonly int s_ForcePos = Shader.PropertyToID("_ForcePos");
        private static readonly int s_ForceShape = Shader.PropertyToID("_ForceShape");
        private static readonly int s_ForcePower = Shader.PropertyToID("_ForcePower");

        private static readonly int s_UseZones = Shader.PropertyToID("_UseZones");
        private static readonly int s_ZoneCount = Shader.PropertyToID("_ZoneCount");
        private static readonly int s_ZonesMaxY = Shader.PropertyToID("_ZonesMaxY");
        private static readonly int s_ZoneHeights = Shader.PropertyToID("_ZoneHeights");

        private static readonly int s_ZonesMinY = Shader.PropertyToID("_ZonesMinY");
        private static readonly int s_ZoneViewDistance = Shader.PropertyToID("_ZoneViewDistance");
        private static readonly int s_ZoneShape = Shader.PropertyToID("_ZoneShape");
        private static readonly int s_ZoneExtent = Shader.PropertyToID("_ZoneExtent");
        private static readonly int s_ZoneWind = Shader.PropertyToID("_ZoneWind");
        private static readonly int s_ZoneTint = Shader.PropertyToID("_ZoneTint");
        private static readonly int s_UseTint = Shader.PropertyToID("_UseTint");
        private static readonly int s_TintNearTex = Shader.PropertyToID("_TintNearTex");
        private static readonly int s_TintFarTex = Shader.PropertyToID("_TintFarTex");
        private static readonly int s_PaintColorTex = Shader.PropertyToID("_PaintColorTex");
        private static readonly int s_PaintLayerStrength = Shader.PropertyToID("_PaintLayerStrength");
        private static readonly int s_PaintColorSoftness = Shader.PropertyToID("_PaintColorSoftness");
        private static readonly int s_ZoneSegments = Shader.PropertyToID("_ZoneSegments");
        private static readonly int s_ZoneBoundsMin = Shader.PropertyToID("_ZoneBoundsMin");
        private static readonly int s_ZoneBoundsMax = Shader.PropertyToID("_ZoneBoundsMax");
        private static readonly int s_ZoneFarMin = Shader.PropertyToID("_ZoneFarMin");
        private static readonly int s_ZoneFarMax = Shader.PropertyToID("_ZoneFarMax");
        private static readonly int s_BakeWorldMin = Shader.PropertyToID("_BakeWorldMin");
        private static readonly int s_BakeWorldMax = Shader.PropertyToID("_BakeWorldMax");

        private static readonly int s_WindScroll = Shader.PropertyToID("_WindScroll");
        private static readonly int s_ZoneScroll = Shader.PropertyToID("_ZoneScroll");

        private static readonly int s_UseRelief = Shader.PropertyToID("_UseRelief");
        private static readonly int s_ReliefTex = Shader.PropertyToID("_ReliefTex");
        private static readonly int s_ReliefRect = Shader.PropertyToID("_ReliefRect");
        private static readonly int s_ReliefRange = Shader.PropertyToID("_ReliefRange");
        private static readonly int s_ReliefTolerance = Shader.PropertyToID("_ReliefTolerance");
        private static readonly int s_FixedZonesY = Shader.PropertyToID("_FixedZonesY");

        private static readonly int s_UsePaintMask = Shader.PropertyToID("_UsePaintMask");
        private static readonly int s_PaintBlend = Shader.PropertyToID("_PaintBlend");
        private static readonly int s_PaintZone = Shader.PropertyToID("_PaintZone");
        private static readonly int s_ZoneBlend = Shader.PropertyToID("_ZoneBlend");
        private static readonly int s_AreaCount = Shader.PropertyToID("_AreaCount");
        private static readonly int s_BakeZoneId = Shader.PropertyToID("_BakeZoneId");
        private static readonly int s_PaintWorldMin = Shader.PropertyToID("_PaintWorldMin");
        private static readonly int s_PaintWorldMax = Shader.PropertyToID("_PaintWorldMax");
        private static readonly int s_PaintTexelSize = Shader.PropertyToID("_PaintTexelSize");
        private static readonly int s_PaintSmoothRadius = Shader.PropertyToID("_PaintSmoothRadius");

        private static readonly int s_FogColor = Shader.PropertyToID("_FogColor");
        private static readonly int s_FogContrast = Shader.PropertyToID("_FogContrast");
        private static readonly int s_FogSoftEdge = Shader.PropertyToID("_FogSoftEdge");
        private static readonly int s_WakeRimStrength = Shader.PropertyToID("_WakeRimStrength");
        private static readonly int s_FogFloor = Shader.PropertyToID("_FogFloor");
        private static readonly int s_FogHeight = Shader.PropertyToID("_FogHeight");
        private static readonly int s_FogHeightFalloff = Shader.PropertyToID("_FogHeightFalloff");
        private static readonly int s_FogWorldMin = Shader.PropertyToID("_FogWorldMin");
        private static readonly int s_FogWorldMax = Shader.PropertyToID("_FogWorldMax");
        private static readonly int s_UseTerrainFog = Shader.PropertyToID("_UseTerrainFog");
        private static readonly int s_FogFarDistance = Shader.PropertyToID("_FogFarDistance");
        private static readonly int s_FogNearDistance = Shader.PropertyToID("_FogNearDistance");
        private static readonly int s_ResetFrame = Shader.PropertyToID("_ResetFrame");
        private static readonly int s_WindowFadeContrast = Shader.PropertyToID("_WindowFadeContrast");
        private static readonly int s_FogThreshold = Shader.PropertyToID("_FogThreshold");

        private static readonly int s_VolumeSamples = Shader.PropertyToID("_VolumeSamples");
        private static readonly int s_UseDistanceLOD = Shader.PropertyToID("_UseDistanceLOD");
        private static readonly int s_HeightFalloffMode = Shader.PropertyToID("_HeightFalloffMode");
        private static readonly int s_ParallaxStrength = Shader.PropertyToID("_ParallaxStrength");
        private static readonly int s_DepthSoftness = Shader.PropertyToID("_DepthSoftness");
        private static readonly int s_SoftShadowStrength = Shader.PropertyToID("_SoftShadowStrength");
        private static readonly int s_PremultiplyAlpha = Shader.PropertyToID("_PremultiplyAlpha");

        private static readonly int s_UpperLayerShear = Shader.PropertyToID("_UpperLayerShear");
        private static readonly int s_UpperRecoveryMul = Shader.PropertyToID("_UpperRecoveryMul");
        private static readonly int s_UpperLayerStrength = Shader.PropertyToID("_UpperLayerStrength");
        private static readonly int s_LayerBlendLow = Shader.PropertyToID("_LayerBlendLow");
        private static readonly int s_LayerBlendHigh = Shader.PropertyToID("_LayerBlendHigh");

        private static readonly int s_HeightFromDensity = Shader.PropertyToID("_HeightFromDensity");
        private static readonly int s_MaxFogStep = Shader.PropertyToID("_MaxFogStep");
        private static readonly int s_UseNoiseTex = Shader.PropertyToID("_UseNoiseTex");
        private static readonly int s_IsHalfRes = Shader.PropertyToID("_IsHalfRes");
        private static readonly int s_FogFullSize = Shader.PropertyToID("_FogFullSize");
        private static readonly int s_FogHalfSize = Shader.PropertyToID("_FogHalfSize");
        private static readonly int s_CameraDepthTexture = Shader.PropertyToID("_CameraDepthTexture");
        #endregion

        #region InternalFields
        private Material _material;
        private static readonly MaterialPropertyBlock s_SharedPropertyBlock = new MaterialPropertyBlock();
        private static readonly Vector4 s_NoPlayerUV = new Vector4(-10f, -10f, 0f, 0f);
        private bool _resetPending = true;
        #endregion

        #region PassData
        private class SimStepPassData
        {
            public Material material;
            public int iterations;
            public bool bakeZones;
            public bool bakeField;
            public bool bakePaint;
            public bool smoothPaint;
            public bool bakeTint;
            public bool useDualLayer;
            public TextureHandle vSrc;
            public TextureHandle vDst;
            public TextureHandle pIn;
            public TextureHandle pOut;
            public TextureHandle dSrc;
            public TextureHandle dDst;
            public TextureHandle uSrc;
            public TextureHandle uDst;
            public TextureHandle zoneMap;
            public TextureHandle zoneId;
            public TextureHandle fieldMap;
            public TextureHandle wallMerge;
            public bool mergeWalls;
            public TextureHandle wallClimb;
            public TextureHandle divergence;
            public Vector4 bakeMin;
            public Vector4 bakeMax;
            public Vector4 simDelta;
            public TextureHandle paintMerge;
            public TextureHandle paint;
            public bool usePaint;
            public TextureHandle tint;
            public PaintLayerSet layers;
        }

        private class CompositePassData
        {
            public Material material;
            public TextureHandle shapeNear;
            public TextureHandle shapeFar;
            public TextureHandle depthTex;
            public TextureHandle zoneMap;
            public TextureHandle zoneFar;
            public TextureHandle zoneId;
            public TextureHandle zoneIdFar;
            public TextureHandle wallClimb;
            public TextureHandle splashSkip;
            public TextureHandle lightMap;
            public TextureHandle lightFar;
            public TextureHandle tintNear;
            public TextureHandle tintFar;
            public TextureHandle paintTex;
            public bool usePaint;
        }

        private class ShapePassData
        {
            public Material material;
            public bool useSim;
            public TextureHandle densityTex;
            public TextureHandle upperTex;
            public TextureHandle zoneId;
            public TextureHandle fieldMap;
            public TextureHandle lightMap;
            public Vector4 bakeMin;
            public Vector4 bakeMax;
        }

        private class WallClimbPassData
        {
            public Material material;
            public TextureHandle previousTex;
            public TextureHandle velocityTex;
            public TextureHandle fieldMap;
            public float delta;
            public float step;
            public Vector4 shift;
        }

        private class SplashMapPassData
        {
            public Material material;
            public TextureHandle source;
        }

        private class ZoneFarPassData
        {
            public Material material;
            public TextureHandle paint;
            public bool usePaint;
            public float writeId;
            public Vector4 bakeMin;
            public Vector4 bakeMax;
        }

        private class TintPassData
        {
            public Material material;
            public TextureHandle paint;
            public bool usePaint;
            public PaintLayerSet layers;
            public Vector4 bakeMin;
            public Vector4 bakeMax;
        }

        private class UpscalePassData
        {
            public Material material;
            public Vector4 fullSize;
            public Vector4 halfSize;
            public TextureHandle halfTex;
            public TextureHandle depthTex;
        }
        #endregion

        #region Lifecycle
        public FogSimulationPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            profilingSampler = new ProfilingSampler("Fog Simulation");
        }

        public void Setup(Material mat)
        {
            _material = mat;
        }

        public void RequestReset()
        {
            _resetPending = true;
        }
        #endregion

        #region CompositeUniforms
        private void UpdateCompositeUniforms()
        {
            _material.SetColor(s_FogColor, Settings.fogColor);
            _material.SetFloat(s_FogContrast, Settings.fogContrast);
            _material.SetFloat(s_FogSoftEdge, Settings.fogSoftEdge);
            _material.SetFloat(s_WakeRimStrength, Settings.wakeRimStrength);
            _material.SetFloat(s_FogFloor, Settings.fogFloorY);
            _material.SetFloat(s_FogHeight, Settings.fogHeight);
            _material.SetFloat(s_FogHeightFalloff, Settings.fogHeightFalloff);
            _material.SetVector(s_FogWorldMin, new Vector4(_activeWorldMin.x, _activeWorldMin.y, 0f, 0f));
            _material.SetVector(s_FogWorldMax, new Vector4(_activeWorldMax.x, _activeWorldMax.y, 0f, 0f));
            _material.SetFloat(s_FogDensityGlobal, Settings.fogDensity * DensityMultiplier);
            _material.SetFloat(s_NoiseScale, Settings.noiseScale);
            _material.SetFloat(s_NoiseTiling, Settings.noiseTiling);
            _material.SetFloat(s_NoiseDistortion, Settings.noiseDistortion);
            _material.SetFloat(s_WindSpeed, Settings.windSpeed * WindSpeedMultiplier);
            Vector2 windDir = WindOverride.sqrMagnitude > 0.001f ? WindOverride.normalized : Settings.windDirection.normalized;
            _material.SetVector(s_WindDir, windDir);
            _material.SetVector(s_SimDeltaUV, _simDeltaUV);
            _material.SetFloat(s_FogFarDistance, Settings.fogFarDistance);
            _material.SetFloat(s_FogNearDistance, Settings.fogNearDistance);
            _material.SetFloat(s_WindowFadeContrast, Settings.windowFadeContrast);

            _material.SetInt(s_VolumeSamples, Mathf.Clamp(Settings.volumeSamples, 1, 16));
            _material.SetFloat(s_UseDistanceLOD, Settings.useDistanceSampleLOD ? 1f : 0f);
            _material.SetFloat(s_HeightFalloffMode, (float)Settings.heightFalloffMode);
            _material.SetFloat(s_ParallaxStrength, Settings.parallaxStrength);
            _material.SetFloat(s_DepthSoftness, Mathf.Max(Settings.depthSoftness, 0.01f));
            _material.SetFloat(s_SoftShadowStrength, Settings.enableSoftShadow ? Settings.softShadowStrength : 0f);
            _material.SetFloat(s_IsHalfRes, Settings.halfResComposite ? 1f : 0f);
            _material.SetFloat(s_PremultiplyAlpha, Settings.halfResComposite ? 1f : 0f);
            _material.SetInt(s_FogSrcBlend, Settings.halfResComposite ? (int)BlendMode.One : (int)BlendMode.SrcAlpha);
            _material.SetInt(s_FogDstBlend, Settings.halfResComposite ? (int)BlendMode.Zero : (int)BlendMode.OneMinusSrcAlpha);

            _material.SetVector(s_PlayerUV, PlayerTransform != null ? LastPlayerUV : s_NoPlayerUV);
            _material.SetFloat(s_PlayerRadius, Settings.playerRadiusUV);
            _material.SetFloat(s_PlayerHeightFactor, _lastPlayerHeightFactor);

            _material.SetFloat(s_UpperLayerShear, Settings.upperLayerShear);
            _material.SetFloat(s_UpperRecoveryMul, Settings.upperRecoveryMul);
            _material.SetFloat(s_UpperLayerStrength, Settings.useDualLayer ? Settings.upperLayerStrength : 0f);
            _material.SetFloat(s_LayerBlendLow, Settings.layerBlendLow);
            _material.SetFloat(s_LayerBlendHigh, Settings.layerBlendHigh);

            _material.SetFloat(s_HeightFromDensity, Settings.heightFromDensity);
            _material.SetFloat(s_MaxFogStep, Settings.maxFogStep);
            _material.SetFloat(s_BillowStrength, Settings.billowStrength);
            _material.SetFloat(s_FogThreshold, Settings.fogThreshold);
            _material.SetFloat(s_CurlStrength, Settings.curlStrength);
            _material.SetTexture(s_FogNoiseTex, Settings.noiseTexture != null ? Settings.noiseTexture : Texture2D.whiteTexture);
            _material.SetFloat(s_UseNoiseTex, Settings.noiseTexture != null ? 1f : 0f);
            _material.SetFloat(s_DivergenceStrength, Settings.divergenceStrength);
            _material.SetInt(s_DebugMode, Settings.debugMode);

            ApplyAreaMaskUniforms();
            ApplyReliefUniforms();
            ApplyWallUniforms();
            ApplyLightUniforms();
            AdvanceWindScroll();
            EnsureCurveLUT();
        }
        #endregion

        #region RenderGraph
        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null || Settings == null || !Settings.enabled) return;
            var resourcesData = frameData.Get<UniversalResourceData>();
            var cameraData = frameData.Get<UniversalCameraData>();
            if (!resourcesData.activeColorTexture.IsValid()) return;

#if UNITY_EDITOR
            FinishShaderCompilation();
#endif
            EnsureRenderTextures(Mathf.RoundToInt(Settings.simulationAreaSize));
            if (_densityHandleA == null || _velocityHandleA == null || _zoneMapHandle == null || _zoneFieldHandle == null || _zoneFarHandle == null || _zoneIdHandle == null || _zoneIdFarHandle == null || _shapeNearHandle == null || _shapeFarHandle == null || _wallClimbHandle == null || _wallMergeHandle == null || _splashCellHandle == null || _splashSkipHandle == null || _divergenceHandle == null || _lightNearHandle == null || _lightFarHandle == null) return;

            float minInterval = 0.92f / Mathf.Clamp(Settings.simulationRate, 20, 120);
            if (Settings.adaptiveSimulation)
            {
                float frameMs = Time.unscaledDeltaTime * 1000f;
                if (frameMs > Settings.frameBudgetMs * 1.6f) minInterval = Mathf.Max(minInterval, 0.030f);
                else if (frameMs > Settings.frameBudgetMs * 1.2f) minInterval = Mathf.Max(minInterval, 0.020f);
            }

            float now = Time.realtimeSinceStartup;
            bool shouldStep = ClaimSimulationDriver(cameraData.camera, now) && ((_lastSimRealtime < 0f) || (now - _lastSimRealtime >= minInterval));
            ConfirmBakes(now);
            bool needsPaintBake = EnsurePaintBuffers(shouldStep);

            TextureHandle zoneMapHandle = renderGraph.ImportTexture(_zoneMapHandle);
            TextureHandle fieldMapHandle = renderGraph.ImportTexture(_zoneFieldHandle);
            TextureHandle wallClimbHandle = renderGraph.ImportTexture(_wallClimbHandle);
            TextureHandle wallMergeHandle = renderGraph.ImportTexture(_wallMergeHandle);
            TextureHandle splashSkipHandle = renderGraph.ImportTexture(_splashSkipHandle);
            TextureHandle zoneFarHandle = renderGraph.ImportTexture(_zoneFarHandle);
            TextureHandle zoneIdHandle = renderGraph.ImportTexture(_zoneIdHandle);
            TextureHandle zoneIdFarHandle = renderGraph.ImportTexture(_zoneIdFarHandle);
            TextureHandle tintNearHandle = renderGraph.ImportTexture(_tintNearHandle);
            TextureHandle tintFarHandle = renderGraph.ImportTexture(_tintFarHandle);
            bool usePaint = _layers.maskCount > 0;
            bool smoothPaint = usePaint && Settings.smoothPaintEdges;
            TextureHandle paintMergeHandle = usePaint ? renderGraph.ImportTexture(_paintMergeHandle) : TextureHandle.nullHandle;
            TextureHandle paintHandle = smoothPaint ? renderGraph.ImportTexture(_paintSmoothHandle) : paintMergeHandle;
            TextureHandle densityForComposite;
            TextureHandle upperForComposite;

            if (shouldStep)
            {
                float dt = _lastSimRealtime < 0f ? 0.016f : Mathf.Clamp(now - _lastSimRealtime, 0.004f, 0.04f);
                _lastSimRealtime = now;
                StepSimulationState(cameraData.camera, dt);

                int iterations = Mathf.Clamp(Settings.pressureIterations, 0, 32);

                RTHandle vSrcRT = _velPingPong ? _velocityHandleB : _velocityHandleA;
                RTHandle vDstRT = _velPingPong ? _velocityHandleA : _velocityHandleB;
                _velPingPong = !_velPingPong;
                if (iterations > 0) _velPingPong = !_velPingPong;

                RTHandle pInRT = _pressurePingPong ? _pressureHandleB : _pressureHandleA;
                RTHandle pOutRT = _pressurePingPong ? _pressureHandleA : _pressureHandleB;
                if ((iterations & 1) == 1) _pressurePingPong = !_pressurePingPong;

                RTHandle dSrcRT = _densityPingPong ? _densityHandleB : _densityHandleA;
                RTHandle dDstRT = _densityPingPong ? _densityHandleA : _densityHandleB;
                _densityPingPong = !_densityPingPong;

                RTHandle uSrcRT = _upperPingPong ? _upperHandleB : _upperHandleA;
                RTHandle uDstRT = _upperPingPong ? _upperHandleA : _upperHandleB;
                _upperPingPong = !_upperPingPong;

                TextureHandle vSrc = renderGraph.ImportTexture(vSrcRT);
                TextureHandle vDst = renderGraph.ImportTexture(vDstRT);
                TextureHandle pIn = renderGraph.ImportTexture(pInRT);
                TextureHandle pOut = renderGraph.ImportTexture(pOutRT);
                TextureHandle dSrc = renderGraph.ImportTexture(dSrcRT);
                TextureHandle dDst = renderGraph.ImportTexture(dDstRT);
                TextureHandle uSrc = renderGraph.ImportTexture(uSrcRT);
                TextureHandle uDst = renderGraph.ImportTexture(uDstRT);
                TextureHandle divergence = renderGraph.ImportTexture(_divergenceHandle);
                bool zonesChanged = _zoneHash != _bakedZoneHash;
                _bakedZoneHash = _zoneHash;
                if (needsPaintBake) _bakedFarHash = 0;

                using (var b = renderGraph.AddUnsafePass<SimStepPassData>("Fog Simulation Step", out var pds, profilingSampler))
                {
                    pds.material = _material;
                    pds.iterations = iterations;
                    pds.bakeZones = Settings.UsesAreas && zonesChanged;
                    pds.bakeField = zonesChanged;
                    pds.divergence = divergence;
                    pds.bakePaint = needsPaintBake && usePaint;
                    pds.smoothPaint = smoothPaint;
                    pds.bakeTint = zonesChanged && _useTint;
                    pds.useDualLayer = Settings.useDualLayer;
                    pds.vSrc = vSrc;
                    pds.vDst = vDst;
                    pds.pIn = pIn;
                    pds.pOut = pOut;
                    pds.dSrc = dSrc;
                    pds.dDst = dDst;
                    pds.uSrc = uSrc;
                    pds.uDst = uDst;
                    pds.zoneMap = zoneMapHandle;
                    pds.zoneId = zoneIdHandle;
                    pds.fieldMap = fieldMapHandle;
                    pds.wallMerge = wallMergeHandle;
                    pds.mergeWalls = zonesChanged && _movingWallCount > 0;
                    pds.wallClimb = wallClimbHandle;
                    pds.bakeMin = _activeWorldMin;
                    pds.bakeMax = _activeWorldMax;
                    pds.simDelta = _simDeltaUV;
                    pds.paintMerge = paintMergeHandle;
                    pds.paint = paintHandle;
                    pds.usePaint = usePaint;
                    pds.tint = tintNearHandle;
                    pds.layers = _layers;

                    b.UseTexture(vSrc, AccessFlags.ReadWrite);
                    b.UseTexture(vDst, AccessFlags.ReadWrite);
                    if (iterations > 0)
                    {
                        b.UseTexture(pIn, AccessFlags.ReadWrite);
                        b.UseTexture(pOut, AccessFlags.ReadWrite);
                        b.UseTexture(divergence, AccessFlags.ReadWrite);
                    }
                    b.UseTexture(dSrc, AccessFlags.Read);
                    b.UseTexture(dDst, AccessFlags.Write);
                    b.UseTexture(uSrc, AccessFlags.Read);
                    b.UseTexture(uDst, AccessFlags.Write);
                    b.UseTexture(wallClimbHandle, AccessFlags.Read);
                    b.UseTexture(zoneMapHandle, AccessFlags.ReadWrite);
                    b.UseTexture(zoneIdHandle, AccessFlags.ReadWrite);
                    b.UseTexture(fieldMapHandle, AccessFlags.ReadWrite);
                    if (_movingWallCount > 0)
                        b.UseTexture(wallMergeHandle, AccessFlags.ReadWrite);
                    if (usePaint)
                        b.UseTexture(paintMergeHandle, pds.bakePaint ? AccessFlags.ReadWrite : AccessFlags.Read);
                    if (smoothPaint)
                        b.UseTexture(paintHandle, pds.bakePaint ? AccessFlags.ReadWrite : AccessFlags.Read);
                    if (pds.bakeTint)
                        b.UseTexture(tintNearHandle, AccessFlags.Write);
                    b.AllowPassCulling(false);

                    b.SetRenderFunc(static (SimStepPassData d, UnsafeGraphContext rg) =>
                    {
                        if (d.bakePaint)
                        {
                            rg.cmd.SetRenderTarget(d.paintMerge);
                            rg.cmd.ClearRenderTarget(false, true, Color.black);
                            for (int i = 0; i < d.layers.maskCount; i++)
                            {
                                s_SharedPropertyBlock.Clear();
                                s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, d.layers.masks[i]);
                                s_SharedPropertyBlock.SetFloat(s_PaintLayerStrength, d.layers.maskStrength[i]);
                                rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, PAINT_MERGE_PASS, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                            }
                        }

                        if (d.bakePaint && d.smoothPaint)
                        {
                            rg.cmd.SetRenderTarget(d.paint);
                            s_SharedPropertyBlock.Clear();
                            s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, d.paintMerge);
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 9, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                        }

                        if (d.bakeZones)
                        {
                            rg.cmd.SetRenderTarget(d.zoneMap);
                            s_SharedPropertyBlock.Clear();
                            s_SharedPropertyBlock.SetVector(s_BakeWorldMin, d.bakeMin);
                            s_SharedPropertyBlock.SetVector(s_BakeWorldMax, d.bakeMax);
                            BindPaint(d);
                            s_SharedPropertyBlock.SetFloat(s_BakeZoneId, 0f);
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 7, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                            rg.cmd.SetRenderTarget(d.zoneId);
                            s_SharedPropertyBlock.SetFloat(s_BakeZoneId, 1f);
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 7, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                        }

                        if (d.bakeTint)
                        {
                            rg.cmd.SetRenderTarget(d.tint);
                            s_SharedPropertyBlock.Clear();
                            s_SharedPropertyBlock.SetVector(s_BakeWorldMin, d.bakeMin);
                            s_SharedPropertyBlock.SetVector(s_BakeWorldMax, d.bakeMax);
                            BindPaint(d);
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, ZONE_TINT_PASS, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                            for (int i = 0; i < d.layers.colorCount; i++)
                            {
                                BindColorLayer(d.layers, i, d.bakeMin, d.bakeMax);
                                rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, PAINT_TINT_PASS, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                            }
                        }

                        if (d.mergeWalls)
                        {
                            rg.cmd.SetRenderTarget(d.wallMerge);
                            s_SharedPropertyBlock.Clear();
                            s_SharedPropertyBlock.SetVector(s_BakeWorldMin, d.bakeMin);
                            s_SharedPropertyBlock.SetVector(s_BakeWorldMax, d.bakeMax);
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 17, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                        }

                        if (d.bakeField)
                        {
                            rg.cmd.SetRenderTarget(d.fieldMap);
                            s_SharedPropertyBlock.Clear();
                            s_SharedPropertyBlock.SetVector(s_BakeWorldMin, d.bakeMin);
                            s_SharedPropertyBlock.SetVector(s_BakeWorldMax, d.bakeMax);
                            BindPaint(d);
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 8, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                        }

                        rg.cmd.SetRenderTarget(d.vDst);
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, d.vSrc);
                        s_SharedPropertyBlock.SetTexture(s_ZoneFieldTex, d.fieldMap);
                        s_SharedPropertyBlock.SetTexture(s_WallClimbTex, d.wallClimb);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 4, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);

                        TextureHandle finalVel = d.vDst;

                        if (d.iterations > 0)
                        {
                            rg.cmd.SetRenderTarget(d.divergence);
                            s_SharedPropertyBlock.Clear();
                            s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, d.vDst);
                            s_SharedPropertyBlock.SetTexture(s_ZoneFieldTex, d.fieldMap);
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 11, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);

                            TextureHandle curIn = d.pIn;
                            TextureHandle curOut = d.pOut;
                            for (int i = 0; i < d.iterations; i++)
                            {
                                rg.cmd.SetRenderTarget(curOut);
                                s_SharedPropertyBlock.Clear();
                                s_SharedPropertyBlock.SetTexture(s_DivergenceTex, d.divergence);
                                s_SharedPropertyBlock.SetTexture(s_SourcePressure, curIn);
                                s_SharedPropertyBlock.SetVector(s_SimDeltaUV, i == 0 ? d.simDelta : Vector4.zero);
                                s_SharedPropertyBlock.SetFloat(s_PressureRetention, i == 0 ? 0.8f : 1f);
                                rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 2, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                                (curIn, curOut) = (curOut, curIn);
                            }

                            rg.cmd.SetRenderTarget(d.vSrc);
                            s_SharedPropertyBlock.Clear();
                            s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, d.vDst);
                            s_SharedPropertyBlock.SetTexture(s_SourcePressure, curIn);
                            s_SharedPropertyBlock.SetTexture(s_DivergenceTex, d.divergence);
                            s_SharedPropertyBlock.SetTexture(s_ZoneFieldTex, d.fieldMap);
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 3, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                            finalVel = d.vSrc;
                        }

                        rg.cmd.SetRenderTarget(d.dDst);
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_DensityBuffer, d.dSrc);
                        s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, finalVel);
                        s_SharedPropertyBlock.SetTexture(s_ZoneFieldTex, d.fieldMap);
                        s_SharedPropertyBlock.SetTexture(s_WallClimbTex, d.wallClimb);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 0, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);

                        if (d.useDualLayer)
                        {
                            rg.cmd.SetRenderTarget(d.uDst);
                            s_SharedPropertyBlock.Clear();
                            s_SharedPropertyBlock.SetTexture(s_DensityUpper, d.uSrc);
                            s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, finalVel);
                            s_SharedPropertyBlock.SetTexture(s_ZoneFieldTex, d.fieldMap);
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 6, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                        }
                    });
                }

                _lastVelocityHandle = iterations > 0 ? vSrcRT : vDstRT;
                _lastPressureHandle = (iterations & 1) == 1 ? pOutRT : pInRT;
                _lastDensityHandle = dDstRT;
                _lastUpperHandle = uDstRT;
                densityForComposite = dDst;
                upperForComposite = uDst;
                _shapeDirty = true;
            }
            else
            {
                densityForComposite = renderGraph.ImportTexture(_lastDensityHandle ?? _densityHandleA);
                upperForComposite = renderGraph.ImportTexture(_lastUpperHandle ?? _upperHandleA);
            }

            UpdateCompositeUniforms();

            TextureHandle shapeNearHandle = renderGraph.ImportTexture(_shapeNearHandle);
            TextureHandle shapeFarHandle = renderGraph.ImportTexture(_shapeFarHandle);
            bool bakeFar = (_shapeDirty && ++_farBakeSteps >= FAR_BAKE_INTERVAL) || _farBakeCamera != cameraData.camera;

            TextureHandle lightNearHandle = renderGraph.ImportTexture(_lightNearHandle);
            TextureHandle lightFarHandle = renderGraph.ImportTexture(_lightFarHandle);
            TextureHandle sunShadowHandle = resourcesData.mainShadowsTexture;
            bool hasSunShadows = sunShadowHandle.IsValid();
            bool reactToLight = Settings.LightThinsFog || Settings.LightTintsFog;
            if (reactToLight && (_shapeDirty || bakeFar))
                CollectLights(frameData.Get<UniversalLightData>(), frameData.Get<UniversalShadowData>(), hasSunShadows);

            if (_shapeDirty)
            {
                if (reactToLight)
                    RecordLightBake(renderGraph, "Fog Light Near", lightNearHandle, zoneMapHandle, sunShadowHandle, hasSunShadows, _activeWorldMin, _activeWorldMax);

                using (var b = renderGraph.AddRasterRenderPass<ShapePassData>("Fog Shape Near", out var pdp, profilingSampler))
                {
                    pdp.material = _material;
                    pdp.useSim = true;
                    pdp.densityTex = densityForComposite;
                    pdp.upperTex = upperForComposite;
                    pdp.zoneId = zoneIdHandle;
                    pdp.lightMap = lightNearHandle;
                    b.UseTexture(lightNearHandle, AccessFlags.Read);
                    pdp.fieldMap = fieldMapHandle;
                    pdp.bakeMin = _activeWorldMin;
                    pdp.bakeMax = _activeWorldMax;
                    b.UseTexture(densityForComposite, AccessFlags.Read);
                    b.UseTexture(upperForComposite, AccessFlags.Read);
                    b.UseTexture(zoneIdHandle, AccessFlags.Read);
                    b.UseTexture(fieldMapHandle, AccessFlags.Read);
                    b.SetRenderAttachment(shapeNearHandle, 0, AccessFlags.Write);
                    b.SetRenderFunc(static (ShapePassData d, RasterGraphContext rg) => DrawShape(d, rg.cmd));
                }
            }

            if (_shapeDirty && SplashHeight > 0f)
            {
                TextureHandle climbPrevious = wallClimbHandle;
                (_wallClimbHandle, _wallClimbBackHandle) = (_wallClimbBackHandle, _wallClimbHandle);
                wallClimbHandle = renderGraph.ImportTexture(_wallClimbHandle);
                TextureHandle velocityForClimb = renderGraph.ImportTexture(_lastVelocityHandle ?? _velocityHandleA);
                using (var b = renderGraph.AddRasterRenderPass<WallClimbPassData>("Fog Wall Climb", out var pdw, profilingSampler))
                {
                    pdw.material = _material;
                    pdw.previousTex = climbPrevious;
                    pdw.delta = _wallClimbDelta;
                    pdw.step = _wallClimbStep;
                    pdw.shift = (_activeWorldMin - _wallClimbOrigin) / Mathf.Max(_activeWorldMax.x - _activeWorldMin.x, 0.001f);
                    _wallClimbDelta = 0f;
                    _wallClimbStep = 0f;
                    _wallClimbOrigin = _activeWorldMin;
                    pdw.velocityTex = velocityForClimb;
                    pdw.fieldMap = fieldMapHandle;
                    b.UseTexture(climbPrevious, AccessFlags.Read);
                    b.UseTexture(velocityForClimb, AccessFlags.Read);
                    if (_movingWallCount > 0)
                        b.UseTexture(wallMergeHandle, AccessFlags.Read);
                    b.UseTexture(fieldMapHandle, AccessFlags.Read);
                    b.SetRenderAttachment(wallClimbHandle, 0, AccessFlags.Write);
                    b.SetRenderFunc(static (WallClimbPassData d, RasterGraphContext rg) =>
                    {
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_WallClimbPrev, d.previousTex);
                        s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, d.velocityTex);
                        s_SharedPropertyBlock.SetTexture(s_ZoneFieldTex, d.fieldMap);
                        s_SharedPropertyBlock.SetFloat(s_WallClimbDelta, d.delta);
                        s_SharedPropertyBlock.SetFloat(s_WallClimbStep, d.step);
                        s_SharedPropertyBlock.SetVector(s_WallClimbShift, d.shift);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 13, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    });
                }

                TextureHandle splashCellHandle = renderGraph.ImportTexture(_splashCellHandle);
                using (var b = renderGraph.AddRasterRenderPass<SplashMapPassData>("Fog Splash Cells", out var pdm, profilingSampler))
                {
                    pdm.material = _material;
                    pdm.source = wallClimbHandle;
                    b.UseTexture(wallClimbHandle, AccessFlags.Read);
                    b.SetRenderAttachment(splashCellHandle, 0, AccessFlags.Write);
                    b.SetRenderFunc(static (SplashMapPassData d, RasterGraphContext rg) =>
                    {
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_WallClimbTex, d.source);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 14, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    });
                }

                using (var b = renderGraph.AddRasterRenderPass<SplashMapPassData>("Fog Splash Skip", out var pdk, profilingSampler))
                {
                    pdk.material = _material;
                    pdk.source = splashCellHandle;
                    b.UseTexture(splashCellHandle, AccessFlags.Read);
                    b.SetRenderAttachment(splashSkipHandle, 0, AccessFlags.Write);
                    b.SetRenderFunc(static (SplashMapPassData d, RasterGraphContext rg) =>
                    {
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_SplashCellTex, d.source);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 15, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    });
                }
            }

            if (bakeFar)
            {
                _farBakeSteps = 0;
                UpdateShapeFarWindow(cameraData.camera);
                int farHash = (_areaHash * 31 + _shapeFarMin.GetHashCode()) * 31 + _shapeFarMax.GetHashCode();
                bool farChanged = farHash != _bakedFarHash;
                _bakedFarHash = farHash;
                if (farChanged && Settings.UsesAreas)
                {
                    RecordZoneFar(renderGraph, "Fog Zone Far Map", zoneFarHandle, paintHandle, 0f);
                    RecordZoneFar(renderGraph, "Fog Zone Far Id", zoneIdFarHandle, paintHandle, 1f);
                }
                if (farChanged && _useTint)
                    RecordTintFar(renderGraph, tintFarHandle, paintHandle);

                if (reactToLight)
                    RecordLightBake(renderGraph, "Fog Light Far", lightFarHandle, zoneFarHandle, sunShadowHandle, hasSunShadows, _shapeFarMin, _shapeFarMax);

                using (var b = renderGraph.AddRasterRenderPass<ShapePassData>("Fog Shape Far", out var pdp, profilingSampler))
                {
                    pdp.material = _material;
                    pdp.useSim = false;
                    pdp.densityTex = densityForComposite;
                    pdp.upperTex = upperForComposite;
                    pdp.zoneId = zoneIdFarHandle;
                    pdp.lightMap = lightFarHandle;
                    b.UseTexture(lightFarHandle, AccessFlags.Read);
                    pdp.fieldMap = fieldMapHandle;
                    pdp.bakeMin = _shapeFarMin;
                    pdp.bakeMax = _shapeFarMax;
                    b.UseTexture(densityForComposite, AccessFlags.Read);
                    b.UseTexture(upperForComposite, AccessFlags.Read);
                    b.UseTexture(zoneIdFarHandle, AccessFlags.Read);
                    b.UseTexture(fieldMapHandle, AccessFlags.Read);
                    b.SetRenderAttachment(shapeFarHandle, 0, AccessFlags.Write);
                    b.SetRenderFunc(static (ShapePassData d, RasterGraphContext rg) => DrawShape(d, rg.cmd));
                }
            }

            _shapeDirty = false;
            _farBakeCamera = cameraData.camera;

            if (Settings.halfResComposite)
            {
                var targetDesc = renderGraph.GetTextureDesc(resourcesData.activeColorTexture);
                Vector4 fullSize = new Vector4(targetDesc.width, targetDesc.height, 1f / targetDesc.width, 1f / targetDesc.height);
                targetDesc.width = Mathf.Max(targetDesc.width / 2, 1);
                targetDesc.height = Mathf.Max(targetDesc.height / 2, 1);
                targetDesc.colorFormat = GraphicsFormat.R16G16B16A16_SFloat;
                targetDesc.clearBuffer = true;
                targetDesc.clearColor = Color.clear;
                targetDesc.name = "_FogHalfResTex";
                targetDesc.filterMode = FilterMode.Bilinear;
                targetDesc.wrapMode = TextureWrapMode.Clamp;
                targetDesc.useMipMap = false;
                targetDesc.msaaSamples = MSAASamples.None;
                targetDesc.bindTextureMS = false;
                Vector4 halfSize = new Vector4(targetDesc.width, targetDesc.height, 1f / targetDesc.width, 1f / targetDesc.height);
                _material.SetVector(s_FogFullSize, fullSize);
                _material.SetVector(s_FogHalfSize, halfSize);

                TextureHandle halfTex = renderGraph.CreateTexture(targetDesc);
                targetDesc.name = "_FogHalfResFilteredTex";
                TextureHandle filteredTex = renderGraph.CreateTexture(targetDesc);

                using (var b = renderGraph.AddRasterRenderPass<CompositePassData>("Fog Composite HalfRes", out var pdc, profilingSampler))
                {
                    pdc.material = _material;
                    pdc.shapeNear = shapeNearHandle;
                    pdc.shapeFar = shapeFarHandle;
                    pdc.wallClimb = wallClimbHandle;
                    pdc.splashSkip = splashSkipHandle;
                    pdc.lightMap = lightNearHandle;
                    pdc.tintNear = tintNearHandle;
                    pdc.tintFar = tintFarHandle;
                    pdc.lightFar = lightFarHandle;
                    b.UseTexture(tintNearHandle, AccessFlags.Read);
                    b.UseTexture(tintFarHandle, AccessFlags.Read);
                    b.UseTexture(lightFarHandle, AccessFlags.Read);
                    b.UseTexture(lightNearHandle, AccessFlags.Read);
                    pdc.depthTex = resourcesData.cameraDepthTexture;
                    pdc.zoneMap = zoneMapHandle;
                    pdc.zoneFar = zoneFarHandle;
                    pdc.zoneId = zoneIdHandle;
                    pdc.zoneIdFar = zoneIdFarHandle;
                    pdc.paintTex = paintHandle;
                    pdc.usePaint = usePaint;

                    b.UseTexture(shapeNearHandle, AccessFlags.Read);
                    b.UseTexture(shapeFarHandle, AccessFlags.Read);
                    b.UseTexture(wallClimbHandle, AccessFlags.Read);
                    b.UseTexture(splashSkipHandle, AccessFlags.Read);
                    b.UseTexture(zoneMapHandle, AccessFlags.Read);
                    b.UseTexture(zoneFarHandle, AccessFlags.Read);
                    b.UseTexture(zoneIdHandle, AccessFlags.Read);
                    b.UseTexture(zoneIdFarHandle, AccessFlags.Read);
                    if (usePaint)
                        b.UseTexture(paintHandle, AccessFlags.Read);
                    if (resourcesData.cameraDepthTexture.IsValid())
                        b.UseTexture(resourcesData.cameraDepthTexture, AccessFlags.Read);
                    b.SetRenderAttachment(halfTex, 0, AccessFlags.Write);
                    b.AllowGlobalStateModification(true);

                    b.SetRenderFunc(static (CompositePassData d, RasterGraphContext rg) =>
                    {
                        rg.cmd.SetGlobalTexture(s_CameraDepthTexture, d.depthTex);
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_ShapeNearTex, d.shapeNear);
                        s_SharedPropertyBlock.SetTexture(s_ShapeFarTex, d.shapeFar);
                        s_SharedPropertyBlock.SetTexture(s_WallClimbTex, d.wallClimb);
                        s_SharedPropertyBlock.SetTexture(s_SplashSkipTex, d.splashSkip);
                        s_SharedPropertyBlock.SetTexture(s_FogLightTex, d.lightMap);
                        s_SharedPropertyBlock.SetTexture(s_FogLightFarTex, d.lightFar);
                        s_SharedPropertyBlock.SetTexture(s_TintNearTex, d.tintNear);
                        s_SharedPropertyBlock.SetTexture(s_TintFarTex, d.tintFar);
                        s_SharedPropertyBlock.SetTexture(s_ZoneMapTex, d.zoneMap);
                        s_SharedPropertyBlock.SetTexture(s_ZoneFarTex, d.zoneFar);
                        s_SharedPropertyBlock.SetTexture(s_ZoneIdTex, d.zoneId);
                        s_SharedPropertyBlock.SetTexture(s_ZoneIdFarTex, d.zoneIdFar);
                        if (d.usePaint) s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, d.paintTex);
                        else s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, Texture2D.whiteTexture);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 1, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    });
                }

                using (var b = renderGraph.AddRasterRenderPass<UpscalePassData>("Fog HalfRes Filter", out var pdu, profilingSampler))
                {
                    pdu.material = _material;
                    pdu.halfTex = halfTex;
                    pdu.depthTex = resourcesData.cameraDepthTexture;
                    pdu.fullSize = fullSize;
                    pdu.halfSize = halfSize;
                    b.UseTexture(halfTex, AccessFlags.Read);
                    if (resourcesData.cameraDepthTexture.IsValid())
                        b.UseTexture(resourcesData.cameraDepthTexture, AccessFlags.Read);
                    b.SetRenderAttachment(filteredTex, 0, AccessFlags.Write);

                    b.SetRenderFunc(static (UpscalePassData d, RasterGraphContext rg) =>
                    {
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_FogHalfTex, d.halfTex);
                        s_SharedPropertyBlock.SetTexture(s_CameraDepthTexture, d.depthTex);
                        s_SharedPropertyBlock.SetVector(s_FogFullSize, d.fullSize);
                        s_SharedPropertyBlock.SetVector(s_FogHalfSize, d.halfSize);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 10, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    });
                }

                using (var b = renderGraph.AddRasterRenderPass<UpscalePassData>("Fog Upscale", out var pdu, profilingSampler))
                {
                    pdu.material = _material;
                    pdu.halfTex = filteredTex;
                    pdu.depthTex = resourcesData.cameraDepthTexture;
                    pdu.fullSize = fullSize;
                    pdu.halfSize = halfSize;
                    b.UseTexture(filteredTex, AccessFlags.Read);
                    if (resourcesData.cameraDepthTexture.IsValid())
                        b.UseTexture(resourcesData.cameraDepthTexture, AccessFlags.Read);
                    b.SetRenderAttachment(resourcesData.activeColorTexture, 0, AccessFlags.Write);

                    b.SetRenderFunc(static (UpscalePassData d, RasterGraphContext rg) =>
                    {
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_FogHalfTex, d.halfTex);
                        s_SharedPropertyBlock.SetTexture(s_CameraDepthTexture, d.depthTex);
                        s_SharedPropertyBlock.SetVector(s_FogFullSize, d.fullSize);
                        s_SharedPropertyBlock.SetVector(s_FogHalfSize, d.halfSize);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 5, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    });
                }
            }
            else
            {
                using (var b = renderGraph.AddRasterRenderPass<CompositePassData>("Fog Composite", out var pdc, profilingSampler))
                {
                    pdc.material = _material;
                    pdc.shapeNear = shapeNearHandle;
                    pdc.shapeFar = shapeFarHandle;
                    pdc.wallClimb = wallClimbHandle;
                    pdc.splashSkip = splashSkipHandle;
                    pdc.lightMap = lightNearHandle;
                    pdc.tintNear = tintNearHandle;
                    pdc.tintFar = tintFarHandle;
                    pdc.lightFar = lightFarHandle;
                    b.UseTexture(tintNearHandle, AccessFlags.Read);
                    b.UseTexture(tintFarHandle, AccessFlags.Read);
                    b.UseTexture(lightFarHandle, AccessFlags.Read);
                    b.UseTexture(lightNearHandle, AccessFlags.Read);
                    pdc.depthTex = resourcesData.cameraDepthTexture;
                    pdc.zoneMap = zoneMapHandle;
                    pdc.zoneFar = zoneFarHandle;
                    pdc.zoneId = zoneIdHandle;
                    pdc.zoneIdFar = zoneIdFarHandle;
                    pdc.paintTex = paintHandle;
                    pdc.usePaint = usePaint;

                    b.UseTexture(shapeNearHandle, AccessFlags.Read);
                    b.UseTexture(shapeFarHandle, AccessFlags.Read);
                    b.UseTexture(wallClimbHandle, AccessFlags.Read);
                    b.UseTexture(splashSkipHandle, AccessFlags.Read);
                    b.UseTexture(zoneMapHandle, AccessFlags.Read);
                    b.UseTexture(zoneFarHandle, AccessFlags.Read);
                    b.UseTexture(zoneIdHandle, AccessFlags.Read);
                    b.UseTexture(zoneIdFarHandle, AccessFlags.Read);
                    if (usePaint)
                        b.UseTexture(paintHandle, AccessFlags.Read);
                    if (resourcesData.cameraDepthTexture.IsValid())
                        b.UseTexture(resourcesData.cameraDepthTexture, AccessFlags.Read);
                    b.SetRenderAttachment(resourcesData.activeColorTexture, 0, AccessFlags.Write);
                    b.AllowGlobalStateModification(true);

                    b.SetRenderFunc(static (CompositePassData d, RasterGraphContext rg) =>
                    {
                        rg.cmd.SetGlobalTexture(s_CameraDepthTexture, d.depthTex);
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_ShapeNearTex, d.shapeNear);
                        s_SharedPropertyBlock.SetTexture(s_ShapeFarTex, d.shapeFar);
                        s_SharedPropertyBlock.SetTexture(s_WallClimbTex, d.wallClimb);
                        s_SharedPropertyBlock.SetTexture(s_SplashSkipTex, d.splashSkip);
                        s_SharedPropertyBlock.SetTexture(s_FogLightTex, d.lightMap);
                        s_SharedPropertyBlock.SetTexture(s_FogLightFarTex, d.lightFar);
                        s_SharedPropertyBlock.SetTexture(s_TintNearTex, d.tintNear);
                        s_SharedPropertyBlock.SetTexture(s_TintFarTex, d.tintFar);
                        s_SharedPropertyBlock.SetTexture(s_ZoneMapTex, d.zoneMap);
                        s_SharedPropertyBlock.SetTexture(s_ZoneFarTex, d.zoneFar);
                        s_SharedPropertyBlock.SetTexture(s_ZoneIdTex, d.zoneId);
                        s_SharedPropertyBlock.SetTexture(s_ZoneIdFarTex, d.zoneIdFar);
                        if (d.usePaint) s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, d.paintTex);
                        else s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, Texture2D.whiteTexture);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 1, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    });
                }
            }
        }

        private static void BindPaint(SimStepPassData d)
        {
            if (d.usePaint) s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, d.paint);
            else s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, Texture2D.whiteTexture);
        }

        private static void BindColorLayer(PaintLayerSet layers, int index, Vector4 bakeMin, Vector4 bakeMax)
        {
            s_SharedPropertyBlock.Clear();
            s_SharedPropertyBlock.SetVector(s_BakeWorldMin, bakeMin);
            s_SharedPropertyBlock.SetVector(s_BakeWorldMax, bakeMax);
            s_SharedPropertyBlock.SetTexture(s_PaintColorTex, layers.colors[index]);
            s_SharedPropertyBlock.SetFloat(s_PaintLayerStrength, layers.colorStrength[index]);
        }

        private void RecordTintFar(RenderGraph renderGraph, TextureHandle target, TextureHandle paint)
        {
            using (var b = renderGraph.AddRasterRenderPass<TintPassData>("Fog Tint Far", out var pdt, profilingSampler))
            {
                pdt.material = _material;
                pdt.layers = _layers;
                pdt.bakeMin = _shapeFarMin;
                pdt.bakeMax = _shapeFarMax;
                pdt.paint = paint;
                pdt.usePaint = paint.IsValid();
                if (pdt.usePaint)
                    b.UseTexture(paint, AccessFlags.Read);
                b.SetRenderAttachment(target, 0, AccessFlags.Write);
                b.SetRenderFunc(static (TintPassData d, RasterGraphContext rg) =>
                {
                    s_SharedPropertyBlock.Clear();
                    s_SharedPropertyBlock.SetVector(s_BakeWorldMin, d.bakeMin);
                    s_SharedPropertyBlock.SetVector(s_BakeWorldMax, d.bakeMax);
                    if (d.usePaint) s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, d.paint);
                    else s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, Texture2D.whiteTexture);
                    rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, ZONE_TINT_PASS, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    for (int i = 0; i < d.layers.colorCount; i++)
                    {
                        BindColorLayer(d.layers, i, d.bakeMin, d.bakeMax);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, PAINT_TINT_PASS, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    }
                });
            }
        }

        private void RecordZoneFar(RenderGraph renderGraph, string passName, TextureHandle target, TextureHandle paint, float writeId)
        {
            using (var b = renderGraph.AddRasterRenderPass<ZoneFarPassData>(passName, out var pdz, profilingSampler))
            {
                pdz.material = _material;
                pdz.bakeMin = _zoneFarMin;
                pdz.bakeMax = _zoneFarMax;
                pdz.writeId = writeId;
                pdz.usePaint = paint.IsValid();
                pdz.paint = paint;
                if (pdz.usePaint)
                    b.UseTexture(paint, AccessFlags.Read);
                b.SetRenderAttachment(target, 0, AccessFlags.Write);
                b.SetRenderFunc(static (ZoneFarPassData d, RasterGraphContext rg) =>
                {
                    s_SharedPropertyBlock.Clear();
                    s_SharedPropertyBlock.SetVector(s_BakeWorldMin, d.bakeMin);
                    s_SharedPropertyBlock.SetVector(s_BakeWorldMax, d.bakeMax);
                    s_SharedPropertyBlock.SetFloat(s_BakeZoneId, d.writeId);
                    if (d.usePaint) s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, d.paint);
                    else s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, Texture2D.whiteTexture);
                    rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 7, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                });
            }
        }

        private static void DrawShape(ShapePassData d, RasterCommandBuffer cmd)
        {
            s_SharedPropertyBlock.Clear();
            s_SharedPropertyBlock.SetFloat(s_ShapeUseSim, d.useSim ? 1f : 0f);
            s_SharedPropertyBlock.SetVector(s_BakeWorldMin, d.bakeMin);
            s_SharedPropertyBlock.SetVector(s_BakeWorldMax, d.bakeMax);
            s_SharedPropertyBlock.SetTexture(s_DensityBuffer, d.densityTex);
            s_SharedPropertyBlock.SetTexture(s_DensityUpper, d.upperTex);
            s_SharedPropertyBlock.SetTexture(s_ZoneIdTex, d.zoneId);
            s_SharedPropertyBlock.SetTexture(s_ZoneFieldTex, d.fieldMap);
            s_SharedPropertyBlock.SetTexture(s_FogLightTex, d.lightMap);
            cmd.DrawProcedural(Matrix4x4.identity, d.material, 12, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
        }
        #endregion
    }
}
#pragma warning restore CS0618
#pragma warning restore CS0672
