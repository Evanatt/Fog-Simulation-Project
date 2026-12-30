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
        private static readonly int s_BoundaryMaskTex = Shader.PropertyToID("_BoundaryMaskTex");
        private static readonly int s_PaintMaskTex = Shader.PropertyToID("_PaintMaskTex");
        private static readonly int s_FogHalfTex = Shader.PropertyToID("_FogHalfTex");
        private static readonly int s_FogNoiseTex = Shader.PropertyToID("_FogNoiseTex");
        private static readonly int s_FogCurveTex = Shader.PropertyToID("_FogCurveTex");
        private static readonly int s_SourcePressure = Shader.PropertyToID("_SourcePressure");

        private static readonly int s_TimeFog = Shader.PropertyToID("_Time_Fog");
        private static readonly int s_WindDir = Shader.PropertyToID("_WindDir");
        private static readonly int s_WindSpeed = Shader.PropertyToID("_WindSpeed");
        private static readonly int s_RecoveryRate = Shader.PropertyToID("_RecoveryRate");
        private static readonly int s_NoiseScale = Shader.PropertyToID("_NoiseScale");
        private static readonly int s_NoiseScale2 = Shader.PropertyToID("_NoiseScale2");
        private static readonly int s_NoiseTiling = Shader.PropertyToID("_NoiseTiling");
        private static readonly int s_NoiseDistortion = Shader.PropertyToID("_NoiseDistortion");
        private static readonly int s_CurlStrength = Shader.PropertyToID("_CurlStrength");
        private static readonly int s_CurlEps = Shader.PropertyToID("_CurlEps");
        private static readonly int s_DeltaTime = Shader.PropertyToID("_DeltaTime");
        private static readonly int s_SimDeltaUV = Shader.PropertyToID("_SimCenterDeltaUV");
        private static readonly int s_FogDensityGlobal = Shader.PropertyToID("_FogDensityGlobal");

        private static readonly int s_PlayerUV = Shader.PropertyToID("_PlayerUV");
        private static readonly int s_PlayerGroundUV = Shader.PropertyToID("_PlayerGroundUV");
        private static readonly int s_PlayerVelUV = Shader.PropertyToID("_PlayerVelUV");
        private static readonly int s_PlayerSpeed = Shader.PropertyToID("_PlayerSpeed");
        private static readonly int s_PlayerRadius = Shader.PropertyToID("_PlayerRadius");
        private static readonly int s_PlayerStrength = Shader.PropertyToID("_PlayerStrength");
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

        private static readonly int s_UseZones = Shader.PropertyToID("_UseZones");
        private static readonly int s_ZoneCount = Shader.PropertyToID("_ZoneCount");
        private static readonly int s_ZonesMaxY = Shader.PropertyToID("_ZonesMaxY");
        private static readonly int s_ZonePosRad = Shader.PropertyToID("_ZonePosRad");
        private static readonly int s_ZoneHeights = Shader.PropertyToID("_ZoneHeights");

        private static readonly int s_UseBoundaryMask = Shader.PropertyToID("_UseBoundaryMask");
        private static readonly int s_BoundaryCount = Shader.PropertyToID("_BoundaryCount");
        private static readonly int s_BoundaryData = Shader.PropertyToID("_BoundaryData");
        private static readonly int s_BoundaryRot = Shader.PropertyToID("_BoundaryRot");

        private static readonly int s_UsePaintMask = Shader.PropertyToID("_UsePaintMask");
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
        private static readonly int s_HalfTexelSize = Shader.PropertyToID("_HalfTexelSize");
        private static readonly int s_CameraDepthTexture = Shader.PropertyToID("_CameraDepthTexture");
        #endregion

        #region InternalFields
        private Material _material;
        private static readonly MaterialPropertyBlock s_SharedPropertyBlock = new MaterialPropertyBlock();
        private bool _resetPending = true;
        #endregion

        #region PassData
        private class SimStepPassData
        {
            public Material material;
            public int iterations;
            public bool bakeZones;
            public bool bakeBoundary;
            public bool bakePaintSmooth;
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
            public TextureHandle boundaryMap;
            public TextureHandle paintSmooth;
            public Texture paintSource;
            public Texture paintActive;
        }

        private class CompositePassData
        {
            public Material material;
            public TextureHandle densityTex;
            public TextureHandle upperTex;
            public TextureHandle depthTex;
            public TextureHandle zoneMap;
            public TextureHandle boundaryMap;
            public Texture paintTex;
        }

        private class UpscalePassData
        {
            public Material material;
            public TextureHandle halfTex;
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
            _material.SetFloat(s_NoiseScale2, Settings.noiseScale * 2.3f);
            _material.SetFloat(s_NoiseTiling, Settings.noiseTiling);
            _material.SetFloat(s_NoiseDistortion, Settings.noiseDistortion);
            _material.SetFloat(s_TimeFog, Time.time);
            _material.SetFloat(s_WindSpeed, Settings.windSpeed * WindSpeedMultiplier);
            Vector2 windDir = WindOverride.sqrMagnitude > 0.001f ? WindOverride.normalized : Settings.windDirection.normalized;
            _material.SetVector(s_WindDir, windDir);
            _material.SetVector(s_SimDeltaUV, _simDeltaUV);
            _material.SetFloat(s_UseTerrainFog, Settings.useTerrainFog ? 1f : 0f);
            _material.SetFloat(s_FogFarDistance, Settings.fogFarDistance);
            _material.SetFloat(s_FogNearDistance, Settings.fogNearDistance);
            _material.SetFloat(s_WindowFadeContrast, Settings.windowFadeContrast);

            _material.SetInt(s_VolumeSamples, Mathf.Clamp(Settings.volumeSamples, 1, 16));
            _material.SetFloat(s_UseDistanceLOD, Settings.useDistanceSampleLOD ? 1f : 0f);
            _material.SetFloat(s_HeightFalloffMode, (float)Settings.heightFalloffMode);
            _material.SetFloat(s_ParallaxStrength, Settings.parallaxStrength);
            _material.SetFloat(s_DepthSoftness, Mathf.Max(Settings.depthSoftness, 0.01f));
            _material.SetFloat(s_SoftShadowStrength, Settings.enableSoftShadow ? Settings.softShadowStrength : 0f);
            _material.SetFloat(s_PremultiplyAlpha, Settings.halfResComposite ? 1f : 0f);
            _material.SetInt(s_FogSrcBlend, Settings.halfResComposite ? (int)BlendMode.One : (int)BlendMode.SrcAlpha);
            _material.SetInt(s_FogDstBlend, Settings.halfResComposite ? (int)BlendMode.Zero : (int)BlendMode.OneMinusSrcAlpha);

            _material.SetVector(s_PlayerUV, LastPlayerUV);
            _material.SetFloat(s_PlayerRadius, Settings.playerRadiusUV);
            _material.SetVector(s_PlayerGroundUV, _lastGroundedPlayerUV);
            _material.SetFloat(s_PlayerHeightFactor, _lastPlayerHeightFactor);

            _material.SetFloat(s_UpperLayerShear, Settings.upperLayerShear);
            _material.SetFloat(s_UpperRecoveryMul, Settings.upperRecoveryMul);
            _material.SetFloat(s_UpperLayerStrength, Settings.useDualLayer ? Settings.upperLayerStrength : 0f);
            _material.SetFloat(s_LayerBlendLow, Settings.layerBlendLow);
            _material.SetFloat(s_LayerBlendHigh, Settings.layerBlendHigh);

            _material.SetFloat(s_HeightFromDensity, Settings.heightFromDensity);
            _material.SetFloat(s_MaxFogStep, Settings.maxFogStep);
            _material.SetFloat(s_UseNoiseTex, Settings.noiseTexture != null ? 1f : 0f);
            _material.SetFloat(s_DivergenceStrength, Settings.divergenceStrength);
            _material.SetInt(s_DebugMode, Settings.debugMode);

            Vector2 areaSize = Vector2.Max(_activeWorldMax - _activeWorldMin, new Vector2(1f, 1f));
            ApplyAreaMaskUniforms(areaSize);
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

            EnsureRenderTextures(Mathf.RoundToInt(Settings.simulationAreaSize));
            if (_densityHandleA == null || _velocityHandleA == null || _zoneMapHandle == null || _boundaryMaskHandle == null) return;

            float minInterval = 0.008f;
            if (Settings.adaptiveSimulation)
            {
                float frameMs = Time.unscaledDeltaTime * 1000f;
                if (frameMs > Settings.frameBudgetMs * 1.35f) minInterval = 0.033f;
                else if (frameMs > Settings.frameBudgetMs) minInterval = 0.020f;
            }

            float now = Time.realtimeSinceStartup;
            bool shouldStep = (_lastSimRealtime < 0f) || (now - _lastSimRealtime >= minInterval);
            bool needsPaintSmooth = EnsurePaintSmoothBuffer(shouldStep);

            TextureHandle zoneMapHandle = renderGraph.ImportTexture(_zoneMapHandle);
            TextureHandle boundaryMapHandle = renderGraph.ImportTexture(_boundaryMaskHandle);
            bool useSmoothPaintHandle = Settings.enablePaintMask && Settings.smoothPaintEdges && Settings.paintMaskAsset != null && _paintSmoothHandle != null && _paintSmoothHandle.rt != null;
            TextureHandle paintSmoothHandle = useSmoothPaintHandle ? renderGraph.ImportTexture(_paintSmoothHandle) : TextureHandle.nullHandle;
            TextureHandle densityForComposite;
            TextureHandle upperForComposite;

            if (shouldStep)
            {
                float dt = 0.016f;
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
                TextureHandle paintSmoothTex = paintSmoothHandle;

                using (var b = renderGraph.AddUnsafePass<SimStepPassData>("Fog Simulation Step", out var pds, profilingSampler))
                {
                    pds.material = _material;
                    pds.iterations = iterations;
                    pds.bakeZones = Settings.useZones;
                    pds.bakeBoundary = Settings.useColliderBounds;
                    pds.bakePaintSmooth = needsPaintSmooth && useSmoothPaintHandle;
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
                    pds.boundaryMap = boundaryMapHandle;
                    pds.paintSmooth = paintSmoothTex;
                    pds.paintSource = Settings.paintMaskAsset != null ? Settings.paintMaskAsset : Texture2D.whiteTexture;
                    pds.paintActive = GetActivePaintTexture();

                    b.UseTexture(vSrc, AccessFlags.ReadWrite);
                    b.UseTexture(vDst, AccessFlags.ReadWrite);
                    if (iterations > 0)
                    {
                        b.UseTexture(pIn, AccessFlags.ReadWrite);
                        b.UseTexture(pOut, AccessFlags.ReadWrite);
                    }
                    b.UseTexture(dSrc, AccessFlags.Read);
                    b.UseTexture(dDst, AccessFlags.Write);
                    b.UseTexture(uSrc, AccessFlags.Read);
                    b.UseTexture(uDst, AccessFlags.Write);
                    b.UseTexture(zoneMapHandle, AccessFlags.ReadWrite);
                    b.UseTexture(boundaryMapHandle, AccessFlags.ReadWrite);
                    if (useSmoothPaintHandle)
                        b.UseTexture(paintSmoothTex, pds.bakePaintSmooth ? AccessFlags.ReadWrite : AccessFlags.Read);
                    b.AllowPassCulling(false);

                    b.SetRenderFunc((SimStepPassData d, UnsafeGraphContext rg) =>
                    {
                        if (d.bakeZones)
                        {
                            rg.cmd.SetRenderTarget(d.zoneMap);
                            s_SharedPropertyBlock.Clear();
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 7, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                        }

                        if (d.bakeBoundary)
                        {
                            rg.cmd.SetRenderTarget(d.boundaryMap);
                            s_SharedPropertyBlock.Clear();
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 8, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                        }

                        if (d.bakePaintSmooth)
                        {
                            rg.cmd.SetRenderTarget(d.paintSmooth);
                            s_SharedPropertyBlock.Clear();
                            s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, d.paintSource);
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 9, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                        }

                        rg.cmd.SetRenderTarget(d.vDst);
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, d.vSrc);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 4, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);

                        TextureHandle finalVel = d.vDst;

                        if (d.iterations > 0)
                        {
                            TextureHandle curIn = d.pIn;
                            TextureHandle curOut = d.pOut;
                            for (int i = 0; i < d.iterations; i++)
                            {
                                rg.cmd.SetRenderTarget(curOut);
                                s_SharedPropertyBlock.Clear();
                                s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, d.vDst);
                                s_SharedPropertyBlock.SetTexture(s_SourcePressure, curIn);
                                rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 2, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                                (curIn, curOut) = (curOut, curIn);
                            }

                            rg.cmd.SetRenderTarget(d.vSrc);
                            s_SharedPropertyBlock.Clear();
                            s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, d.vDst);
                            s_SharedPropertyBlock.SetTexture(s_SourcePressure, curIn);
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 3, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                            finalVel = d.vSrc;
                        }

                        rg.cmd.SetRenderTarget(d.dDst);
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_DensityBuffer, d.dSrc);
                        s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, finalVel);
                        s_SharedPropertyBlock.SetTexture(s_ZoneMapTex, d.zoneMap);
                        s_SharedPropertyBlock.SetTexture(s_BoundaryMaskTex, d.boundaryMap);
                        s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, d.bakePaintSmooth ? (Texture)d.paintSmooth : d.paintActive);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 0, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);

                        if (d.useDualLayer)
                        {
                            rg.cmd.SetRenderTarget(d.uDst);
                            s_SharedPropertyBlock.Clear();
                            s_SharedPropertyBlock.SetTexture(s_DensityUpper, d.uSrc);
                            s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, finalVel);
                            s_SharedPropertyBlock.SetTexture(s_ZoneMapTex, d.zoneMap);
                            s_SharedPropertyBlock.SetTexture(s_BoundaryMaskTex, d.boundaryMap);
                            s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, d.bakePaintSmooth ? (Texture)d.paintSmooth : d.paintActive);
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
            }
            else
            {
                densityForComposite = renderGraph.ImportTexture(_lastDensityHandle ?? _densityHandleA);
                upperForComposite = renderGraph.ImportTexture(_lastUpperHandle ?? _upperHandleA);
            }

            UpdateCompositeUniforms();
            Texture activePaintTex = GetActivePaintTexture();
            _material.SetTexture(s_PaintMaskTex, activePaintTex);

            if (Settings.halfResComposite)
            {
                var targetDesc = renderGraph.GetTextureDesc(resourcesData.activeColorTexture);
                targetDesc.width = Mathf.Max(targetDesc.width / 2, 1);
                targetDesc.height = Mathf.Max(targetDesc.height / 2, 1);
                targetDesc.colorFormat = GraphicsFormat.R16G16B16A16_SFloat;
                targetDesc.clearBuffer = true;
                targetDesc.clearColor = Color.clear;
                targetDesc.name = "_FogHalfResTex";
                targetDesc.filterMode = FilterMode.Bilinear;
                targetDesc.wrapMode = TextureWrapMode.Clamp;
                targetDesc.useMipMap = false;

                TextureHandle halfTex = renderGraph.CreateTexture(targetDesc);

                using (var b = renderGraph.AddRasterRenderPass<CompositePassData>("Fog Composite HalfRes", out var pdc, profilingSampler))
                {
                    pdc.material = _material;
                    pdc.densityTex = densityForComposite;
                    pdc.upperTex = upperForComposite;
                    pdc.depthTex = resourcesData.cameraDepthTexture;
                    pdc.zoneMap = zoneMapHandle;
                    pdc.boundaryMap = boundaryMapHandle;
                    pdc.paintTex = activePaintTex;

                    b.UseTexture(densityForComposite, AccessFlags.Read);
                    b.UseTexture(upperForComposite, AccessFlags.Read);
                    b.UseTexture(zoneMapHandle, AccessFlags.Read);
                    b.UseTexture(boundaryMapHandle, AccessFlags.Read);
                    if (useSmoothPaintHandle)
                        b.UseTexture(paintSmoothHandle, AccessFlags.Read);
                    if (resourcesData.cameraDepthTexture.IsValid())
                        b.UseTexture(resourcesData.cameraDepthTexture, AccessFlags.Read);
                    b.SetRenderAttachment(halfTex, 0, AccessFlags.Write);
                    b.AllowGlobalStateModification(true);

                    b.SetRenderFunc((CompositePassData d, RasterGraphContext rg) =>
                    {
                        rg.cmd.SetGlobalTexture(s_CameraDepthTexture, d.depthTex);
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_DensityBuffer, d.densityTex);
                        s_SharedPropertyBlock.SetTexture(s_DensityUpper, d.upperTex);
                        s_SharedPropertyBlock.SetTexture(s_ZoneMapTex, d.zoneMap);
                        s_SharedPropertyBlock.SetTexture(s_BoundaryMaskTex, d.boundaryMap);
                        s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, d.paintTex);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 1, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    });
                }

                using (var b = renderGraph.AddRasterRenderPass<UpscalePassData>("Fog Upscale", out var pdu, profilingSampler))
                {
                    pdu.material = _material;
                    pdu.halfTex = halfTex;
                    b.UseTexture(halfTex, AccessFlags.Read);
                    b.SetRenderAttachment(resourcesData.activeColorTexture, 0, AccessFlags.Write);

                    b.SetRenderFunc((UpscalePassData d, RasterGraphContext rg) =>
                    {
                        var desc = renderGraph.GetTextureDesc(d.halfTex);
                        float texelX = 1.0f / desc.width;
                        float texelY = 1.0f / desc.height;

                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_FogHalfTex, d.halfTex);
                        s_SharedPropertyBlock.SetVector(s_HalfTexelSize, new Vector2(texelX, texelY));
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 5, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    });
                }
            }
            else
            {
                using (var b = renderGraph.AddRasterRenderPass<CompositePassData>("Fog Composite", out var pdc, profilingSampler))
                {
                    pdc.material = _material;
                    pdc.densityTex = densityForComposite;
                    pdc.upperTex = upperForComposite;
                    pdc.depthTex = resourcesData.cameraDepthTexture;
                    pdc.zoneMap = zoneMapHandle;
                    pdc.boundaryMap = boundaryMapHandle;
                    pdc.paintTex = activePaintTex;

                    b.UseTexture(densityForComposite, AccessFlags.Read);
                    b.UseTexture(upperForComposite, AccessFlags.Read);
                    b.UseTexture(zoneMapHandle, AccessFlags.Read);
                    b.UseTexture(boundaryMapHandle, AccessFlags.Read);
                    if (useSmoothPaintHandle)
                        b.UseTexture(paintSmoothHandle, AccessFlags.Read);
                    if (resourcesData.cameraDepthTexture.IsValid())
                        b.UseTexture(resourcesData.cameraDepthTexture, AccessFlags.Read);
                    b.SetRenderAttachment(resourcesData.activeColorTexture, 0, AccessFlags.Write);
                    b.AllowGlobalStateModification(true);

                    b.SetRenderFunc((CompositePassData d, RasterGraphContext rg) =>
                    {
                        rg.cmd.SetGlobalTexture(s_CameraDepthTexture, d.depthTex);
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_DensityBuffer, d.densityTex);
                        s_SharedPropertyBlock.SetTexture(s_DensityUpper, d.upperTex);
                        s_SharedPropertyBlock.SetTexture(s_ZoneMapTex, d.zoneMap);
                        s_SharedPropertyBlock.SetTexture(s_BoundaryMaskTex, d.boundaryMap);
                        s_SharedPropertyBlock.SetTexture(s_PaintMaskTex, d.paintTex);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 1, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    });
                }
            }
        }
        #endregion
    }
}
#pragma warning restore CS0618
#pragma warning restore CS0672
