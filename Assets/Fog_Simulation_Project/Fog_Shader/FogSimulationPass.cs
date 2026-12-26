#pragma warning disable CS0672
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace FogSimulation
{
    public class FogSimulationPass : ScriptableRenderPass
    {
        public FogSimulationSettings Settings;
        public Transform PlayerTransform;
        public float DensityMultiplier = 1f;
        public float WindSpeedMultiplier = 1f;
        public Vector2 WindOverride = Vector2.zero;

        private static readonly int s_DensityBuffer      = Shader.PropertyToID("_DensityBuffer");
        private static readonly int s_VelocityBuffer     = Shader.PropertyToID("_VelocityBuffer");
        private static readonly int s_FogHalfTex         = Shader.PropertyToID("_FogHalfTex");
        private static readonly int s_FogNoiseTex        = Shader.PropertyToID("_FogNoiseTex");
        private static readonly int s_TimeFog            = Shader.PropertyToID("_Time_Fog");
        private static readonly int s_WindDir            = Shader.PropertyToID("_WindDir");
        private static readonly int s_WindSpeed          = Shader.PropertyToID("_WindSpeed");
        private static readonly int s_RecoveryRate       = Shader.PropertyToID("_RecoveryRate");
        private static readonly int s_NoiseScale         = Shader.PropertyToID("_NoiseScale");
        private static readonly int s_NoiseScale2        = Shader.PropertyToID("_NoiseScale2");
        private static readonly int s_NoiseTiling        = Shader.PropertyToID("_NoiseTiling");
        private static readonly int s_NoiseDistortion    = Shader.PropertyToID("_NoiseDistortion");
        private static readonly int s_CurlStrength       = Shader.PropertyToID("_CurlStrength");
        private static readonly int s_CurlEps            = Shader.PropertyToID("_CurlEps");
        private static readonly int s_DeltaTime          = Shader.PropertyToID("_DeltaTime");
        private static readonly int s_SimDeltaUV         = Shader.PropertyToID("_SimCenterDeltaUV");
        private static readonly int s_FogDensityGlobal   = Shader.PropertyToID("_FogDensityGlobal");
        private static readonly int s_PlayerUV           = Shader.PropertyToID("_PlayerUV");
        private static readonly int s_PlayerVelUV        = Shader.PropertyToID("_PlayerVelUV");
        private static readonly int s_PlayerSpeed        = Shader.PropertyToID("_PlayerSpeed");
        private static readonly int s_PlayerRadius       = Shader.PropertyToID("_PlayerRadius");
        private static readonly int s_PlayerStrength     = Shader.PropertyToID("_PlayerStrength");
        private static readonly int s_PlayerHeightFactor = Shader.PropertyToID("_PlayerHeightFactor");
        private static readonly int s_JumpShockwave      = Shader.PropertyToID("_JumpShockwave");
        private static readonly int s_JumpWaveProgress   = Shader.PropertyToID("_JumpWaveProgress");
        private static readonly int s_JumpWaveMaxRadius  = Shader.PropertyToID("_JumpWaveMaxRadius");
        private static readonly int s_JumpOriginUV       = Shader.PropertyToID("_JumpOriginUV");
        private static readonly int s_JumpInertiaVel     = Shader.PropertyToID("_JumpInertiaVel");
        private static readonly int s_FogSrcBlend        = Shader.PropertyToID("_FogSrcBlend");
        private static readonly int s_FogDstBlend        = Shader.PropertyToID("_FogDstBlend");
        private static readonly int s_InvVelRes          = Shader.PropertyToID("_InvVelRes");
        private static readonly int s_VorticityStrength  = Shader.PropertyToID("_VorticityStrength");
        private static readonly int s_SourcePressure     = Shader.PropertyToID("_SourcePressure");
        private static readonly int s_SplatCount         = Shader.PropertyToID("_SplatCount");
        private static readonly int s_SplatPos           = Shader.PropertyToID("_SplatPos");
        private static readonly int s_SplatVel           = Shader.PropertyToID("_SplatVel");
        private static readonly int s_ObstacleCount      = Shader.PropertyToID("_ObstacleCount");
        private static readonly int s_ObstaclePos        = Shader.PropertyToID("_ObstaclePos");
        private static readonly int s_FogColor           = Shader.PropertyToID("_FogColor");
        private static readonly int s_FogContrast        = Shader.PropertyToID("_FogContrast");
        private static readonly int s_FogSoftEdge        = Shader.PropertyToID("_FogSoftEdge");
        private static readonly int s_WakeRimStrength    = Shader.PropertyToID("_WakeRimStrength");
        private static readonly int s_FogFloor           = Shader.PropertyToID("_FogFloor");
        private static readonly int s_FogHeight          = Shader.PropertyToID("_FogHeight");
        private static readonly int s_FogHeightFalloff   = Shader.PropertyToID("_FogHeightFalloff");
        private static readonly int s_FogWorldMin        = Shader.PropertyToID("_FogWorldMin");
        private static readonly int s_FogWorldMax        = Shader.PropertyToID("_FogWorldMax");
        private static readonly int s_UseTerrainFog      = Shader.PropertyToID("_UseTerrainFog");
        private static readonly int s_FogFarDistance     = Shader.PropertyToID("_FogFarDistance");
        private static readonly int s_FogNearDistance    = Shader.PropertyToID("_FogNearDistance");
        private static readonly int s_ResetFrame         = Shader.PropertyToID("_ResetFrame");
        private static readonly int s_WindowFadeContrast = Shader.PropertyToID("_WindowFadeContrast");
        private static readonly int s_FogThreshold       = Shader.PropertyToID("_FogThreshold");
        private static readonly int s_FogCurveTex        = Shader.PropertyToID("_FogCurveTex");

        // Volume Raymarching & Optimization uniforms
        private static readonly int s_VolumeSamples      = Shader.PropertyToID("_VolumeSamples");
        private static readonly int s_UseDistanceLOD     = Shader.PropertyToID("_UseDistanceLOD");
        private static readonly int s_HeightFalloffMode  = Shader.PropertyToID("_HeightFalloffMode");
        private static readonly int s_ParallaxStrength   = Shader.PropertyToID("_ParallaxStrength");
        private static readonly int s_DepthSoftness      = Shader.PropertyToID("_DepthSoftness");
        private static readonly int s_SoftShadowStrength = Shader.PropertyToID("_SoftShadowStrength");
        private static readonly int s_PremultiplyAlpha   = Shader.PropertyToID("_PremultiplyAlpha");



        private const int MAX_SPLATS    = 24;
        private const int MAX_OBSTACLES = 24;
        private readonly Vector4[] _splatPos    = new Vector4[MAX_SPLATS];
        private readonly Vector4[] _splatVel    = new Vector4[MAX_SPLATS];
        private readonly Vector4[] _obstaclePos = new Vector4[MAX_OBSTACLES];

        // Reusable collections for zero-GC frustum culling & distance sorting
        private readonly Plane[] _frustumPlanes = new Plane[6];

        private static readonly int s_DivergenceStrength = Shader.PropertyToID("_DivergenceStrength");

        private static readonly int s_DebugMode = Shader.PropertyToID("_DebugMode");

        private struct ColliderCandidate
        {
            public float distSq;
            public FogCollider col;
            public float u, v, rUV;
        }
        private readonly List<ColliderCandidate> _obstacleCandidates = new List<ColliderCandidate>(32);
        private readonly List<ColliderCandidate> _splatCandidates    = new List<ColliderCandidate>(32);
        private static readonly Comparison<ColliderCandidate> s_CompareByDist = (a, b) => a.distSq.CompareTo(b.distSq);

        private bool _resetPending = true;
        public void RequestReset() { _resetPending = true; }

        // Split-resolution RTHandles: high-res Density, low-res Velocity & Pressure
        private RTHandle _densityHandleA;
        private RTHandle _densityHandleB;
        private RTHandle _velocityHandleA;
        private RTHandle _velocityHandleB;
        private RTHandle _pressureHandleA;
        private RTHandle _pressureHandleB;
        private bool _densityPingPong;
        private bool _velPingPong;
        private bool _pressurePingPong;
        

        private Material _material;
        private static readonly MaterialPropertyBlock s_SharedPropertyBlock = new MaterialPropertyBlock();
        private float   _lastSimRealtime = -1f;
        private Vector2 _simCenterXZ;
        private Vector2 _prevSimCenterXZ;
        private bool    _hasSimCenter;
        private Vector2 _activeWorldMin;
        private Vector2 _activeWorldMax;
        private Vector3 _prevPlayerPos;
        private bool    _hasPrevPlayer;
        private float   _prevVertVel;
        private float   _playerSpeed;
        private Vector2 _playerVelUV;
        private Vector2 _lastAirMoveVelUV;
        private float   _landingImpulse;
        private float   _jumpWaveProgress = 1f;
        private Vector2 _jumpOriginUV = Vector2.one * 0.5f;
        private float   _airTime;
        private bool    _wasAirborne;
        private Collider _cachedPlayerCollider;
        private Transform _cachedPlayerTransform;
        private RTHandle _lastDensityHandle;
        private RTHandle _lastVelocityHandle;
        private RTHandle _lastPressureHandle;
        private Vector2 _simDeltaUV;


        public Texture DensityTexture  => _lastDensityHandle;
        public Vector2 LastPlayerUV    { get; private set; } = Vector2.one * 0.5f;
        private Vector2 _lastGroundedPlayerUV = Vector2.one * 0.5f;
        private static readonly int s_PlayerGroundUV = Shader.PropertyToID("_PlayerGroundUV");

        public float   LastPlayerSpeed => _playerSpeed;

        private Texture2D _fogCurveLUT;
        private readonly Color32[] _lutPixels = new Color32[256];

        private float _lastPlayerHeightFactor;


        private static readonly int s_DensityUpper = Shader.PropertyToID("_DensityUpper");
        private static readonly int s_UpperLayerShear = Shader.PropertyToID("_UpperLayerShear");
        private static readonly int s_UpperRecoveryMul = Shader.PropertyToID("_UpperRecoveryMul");
        private static readonly int s_UpperLayerStrength = Shader.PropertyToID("_UpperLayerStrength");
        private static readonly int s_LayerBlendLow = Shader.PropertyToID("_LayerBlendLow");
        private static readonly int s_LayerBlendHigh = Shader.PropertyToID("_LayerBlendHigh");
        private RTHandle _upperHandleA, _upperHandleB, _lastUpperHandle;
        private bool _upperPingPong;

        private static readonly int s_HeightFromDensity = Shader.PropertyToID("_HeightFromDensity");
        private static readonly int s_MaxFogStep = Shader.PropertyToID("_MaxFogStep");

        private static readonly int s_UseNoiseTex = Shader.PropertyToID("_UseNoiseTex");


        // === Debug: valores expuestos para el overlay ===
        public static float DebugDt { get; private set; }
        public static float DebugPlayerSpeed { get; private set; }
        public static Vector2 DebugSimDelta { get; private set; }
        public static int DebugSplatCount { get; private set; }
        public static int DebugObstacleCount { get; private set; }
        public static float DebugVorticity { get; private set; }
        public static float DebugDivergence { get; private set; }
        public static bool DebugGrounded { get; private set; }
        public static string DebugObstacleInfo { get; private set; } = "";

        public static string DebugSettingsInfo { get; private set; } = "";

        private class SimStepPassData
        {
            public Material material;
            public int iterations;
            public TextureHandle vSrc, vDst;
            public TextureHandle pIn, pOut;
            public TextureHandle dSrc, dDst;

            public TextureHandle uSrc, uDst;

        }
        private class CompositePassData { public Material material; public TextureHandle densityTex; public TextureHandle depthTex; public TextureHandle upperTex;}
        private class UpscalePassData   { public Material material; public TextureHandle halfTex; }

        public FogSimulationPass()
        {
            renderPassEvent  = RenderPassEvent.BeforeRenderingPostProcessing;
            profilingSampler = new ProfilingSampler("Fog Simulation");
        }

        public void Setup(Material mat) { _material = mat; }

        private void EnsureCurveLUT()
        {
            if (_fogCurveLUT == null)
            {
                _fogCurveLUT = new Texture2D(256, 1, TextureFormat.R8, false)
                {
                    wrapMode   = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags  = HideFlags.HideAndDontSave
                };
            }
            if (Settings.fogDensityCurve == null) return;
            for (int i = 0; i < 256; i++)
            {
                float v = Mathf.Clamp01(Settings.fogDensityCurve.Evaluate(i / 255f));
                byte b = (byte)(v * 255f);
                _lutPixels[i] = new Color32(b, b, b, 255);
            }
            _fogCurveLUT.SetPixels32(_lutPixels);
            _fogCurveLUT.Apply(false, false);
            _material.SetTexture(s_FogCurveTex, _fogCurveLUT);
        }

        public void EnsureRenderTextures(int areaSize)
        {
            int densRes = Mathf.Clamp(Mathf.RoundToInt(areaSize * Settings.texelsPerMeter), 128, 1024);
            int velRes  = Mathf.Clamp(Settings.velocityResolution, 64, 256);

            bool reallocDens = _densityHandleA == null || _densityHandleA.rt == null || _densityHandleA.rt.width != densRes;
            bool reallocVel  = _velocityHandleA == null || _velocityHandleA.rt == null || _velocityHandleA.rt.width != velRes;

            if (!reallocDens && !reallocVel) return;

            if (reallocDens)
            {
                var dDesc = new RenderTextureDescriptor(densRes, densRes, GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _densityHandleA, dDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogDensity_A");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _densityHandleB, dDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogDensity_B");

                int upRes = Mathf.Clamp(densRes / 2, 128, 512);
                var uDesc = new RenderTextureDescriptor(upRes, upRes, GraphicsFormat.R16_SFloat, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _upperHandleA, uDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogUpper_A");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _upperHandleB, uDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogUpper_B");

            }

            if (reallocVel)
            {
                var vDesc = new RenderTextureDescriptor(velRes, velRes, GraphicsFormat.R16G16_SFloat, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _velocityHandleA, vDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogVelocity_A");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _velocityHandleB, vDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogVelocity_B");

                var pDesc = new RenderTextureDescriptor(velRes, velRes, GraphicsFormat.R16_SFloat, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _pressureHandleA, pDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogPressure_A");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _pressureHandleB, pDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogPressure_B");
            }

            var initCmd = CommandBufferPool.Get("FogRTInit");
            if (reallocDens)
            {
                initCmd.SetRenderTarget(_densityHandleA); initCmd.ClearRenderTarget(false, true, new Color(0f, 0f, 1f, 0f));
                initCmd.SetRenderTarget(_densityHandleB); initCmd.ClearRenderTarget(false, true, new Color(0f, 0f, 1f, 0f));
                _lastDensityHandle = _densityHandleA;

                initCmd.SetRenderTarget(_upperHandleA); initCmd.ClearRenderTarget(false, true, Color.white);
                initCmd.SetRenderTarget(_upperHandleB); initCmd.ClearRenderTarget(false, true, Color.white);
                _lastUpperHandle = _upperHandleA;
            }
            if (reallocVel)
            {
                initCmd.SetRenderTarget(_velocityHandleA); initCmd.ClearRenderTarget(false, true, Color.black);
                initCmd.SetRenderTarget(_velocityHandleB); initCmd.ClearRenderTarget(false, true, Color.black);
                initCmd.SetRenderTarget(_pressureHandleA); initCmd.ClearRenderTarget(false, true, Color.black);
                initCmd.SetRenderTarget(_pressureHandleB); initCmd.ClearRenderTarget(false, true, Color.black);
                _lastVelocityHandle = _velocityHandleA;
                _lastPressureHandle = _pressureHandleA;
            }
            Graphics.ExecuteCommandBuffer(initCmd);
            CommandBufferPool.Release(initCmd);
        }

        public void ReleaseRenderTextures()
        {
            _densityHandleA?.Release();  _densityHandleB?.Release();
            _velocityHandleA?.Release(); _velocityHandleB?.Release();
            _pressureHandleA?.Release(); _pressureHandleB?.Release();
            _densityHandleA  = _densityHandleB  = null;
            _velocityHandleA = _velocityHandleB = null;
            _pressureHandleA = _pressureHandleB = null;
            _lastDensityHandle = _lastVelocityHandle = _lastPressureHandle = null;
            _upperHandleA = null;
            _upperHandleB = null;
            _lastUpperHandle = null;

        }

        private Vector2 ComputeViewportFocusedCenter(Camera cam, Vector3 anchor)
        {
            Vector2 playerXZ = new Vector2(anchor.x, anchor.z);
            if (Settings.viewportLookAhead <= 0.001f || cam == null)
                return playerXZ;

            // Intersect camera center ray with fog plane y = fogFloorY
            Vector3 camPos = cam.transform.position;
            Vector3 camFwd = cam.transform.forward;
            Vector2 lookXZ = playerXZ;

            if (camFwd.y < -0.05f)
            {
                float t = (Settings.fogFloorY - camPos.y) / camFwd.y;
                if (t > 0f)
                {
                    Vector3 hit = camPos + camFwd * Mathf.Min(t, Settings.simulationAreaSize);
                    lookXZ = new Vector2(hit.x, hit.z);
                }
            }
            else
            {
                Vector2 fwdXZ = new Vector2(camFwd.x, camFwd.z);
                if (fwdXZ.sqrMagnitude > 0.001f)
                    lookXZ = playerXZ + fwdXZ.normalized * (Settings.simulationAreaSize * 0.35f);
            }

            // Keep player safely inside simulation window
            float maxOffset = Settings.simulationAreaSize * 0.35f;
            Vector2 offset  = Vector2.ClampMagnitude(lookXZ - playerXZ, maxOffset);
            return playerXZ + offset * Settings.viewportLookAhead;
        }

        private void StepSimulationState(Camera cam, float dt)
        {
            if (Settings.followPlayer)
            {
                Vector3 anchor = PlayerTransform != null ? PlayerTransform.position : cam.transform.position;
                Vector2 targetCenter = ComputeViewportFocusedCenter(cam, anchor);

                if (!_hasSimCenter) { _simCenterXZ = targetCenter; _prevSimCenterXZ = targetCenter; _hasSimCenter = true; }
                else { _prevSimCenterXZ = _simCenterXZ; _simCenterXZ = targetCenter; }

                float half = Mathf.Max(Settings.simulationAreaSize, 10f) * 0.5f;
                _activeWorldMin = _simCenterXZ - new Vector2(half, half);
                _activeWorldMax = _simCenterXZ + new Vector2(half, half);
                if (!Settings.useSimulationBoundsForFog)
                {
                    _activeWorldMin = Settings.fogWorldMin;
                    _activeWorldMax = Settings.fogWorldMax;
                }
            }
            else
            {
                _activeWorldMin = Settings.fogWorldMin;
                _activeWorldMax = Settings.fogWorldMax;
                Vector2 center  = (_activeWorldMin + _activeWorldMax) * 0.5f;
                _prevSimCenterXZ = _hasSimCenter ? _simCenterXZ : center;
                _simCenterXZ     = center;
                _hasSimCenter    = true;
            }

            Vector2 areaSize = Vector2.Max(_activeWorldMax - _activeWorldMin, new Vector2(1f, 1f));
            _simDeltaUV = new Vector2(
                (_simCenterXZ.x - _prevSimCenterXZ.x) / areaSize.x,
                (_simCenterXZ.y - _prevSimCenterXZ.y) / areaSize.y);

            #if !UNITY_EDITOR
            if (Time.frameCount % 10 == 0 && Mathf.Abs(_simDeltaUV.x) > 0.01f)
            {
                Debug.LogWarning($"[FogBuild] simDeltaUV grande: ({_simDeltaUV.x:F4},{_simDeltaUV.y:F4}) | " +
                                 $"playerPos=({PlayerTransform.position.x:F2},{PlayerTransform.position.z:F2})");
            }
            #endif

            bool grounded = false;
            if (PlayerTransform != null)
            {
                if (_cachedPlayerTransform != PlayerTransform)
                {
                    _cachedPlayerTransform = PlayerTransform;
                    _cachedPlayerCollider  = PlayerTransform.GetComponentInChildren<Collider>();
                }

                Vector3 current = PlayerTransform.position;
                if (!_hasPrevPlayer) { _prevPlayerPos = current; _hasPrevPlayer = true; _prevVertVel = 0f; }
                Vector3 delta = current - _prevPlayerPos;
                float vx = delta.x / dt, vz = delta.z / dt, vy = delta.y / dt;
                _playerSpeed = new Vector2(vx, vz).magnitude;
                _playerVelUV = new Vector2(vx / areaSize.x, vz / areaSize.y);

                // Measure exact feet height from capsule/collider bounds if available
                float feetY = _cachedPlayerCollider != null ? _cachedPlayerCollider.bounds.min.y : current.y;
                Vector3 rayOrigin = new Vector3(current.x, feetY + 0.35f, current.z);
                grounded = Physics.Raycast(rayOrigin, Vector3.down, 0.55f);

                if (!grounded)
                {
                    _airTime += dt;
                    if (_airTime > 0.12f) _wasAirborne = true;
                    _landingImpulse = 0f;

                    if (_playerSpeed > 0.25f)
                        _lastAirMoveVelUV = Vector2.Lerp(_lastAirMoveVelUV, _playerVelUV, 0.5f);
                }

                float fogTop = Settings.fogFloorY + Settings.fogHeight;
                WorldToFogUV(current, out Vector2 playerUV);
                LastPlayerUV = playerUV;

                // Trigger expanding shockwave ONLY on impact after being airborne
                if (grounded && _wasAirborne)
                {
                    _landingImpulse   = 1.0f;
                    _jumpWaveProgress = 0.0f;
                    _jumpOriginUV     = playerUV;
                }
                if (grounded)
                {
                    _airTime     = 0f;
                    _wasAirborne = false;
                    _lastGroundedPlayerUV = playerUV;
                    if (_jumpWaveProgress >= 1.0f && _playerSpeed > 0.1f)
                        _lastAirMoveVelUV = Vector2.Lerp(_lastAirMoveVelUV, _playerVelUV, dt * 6f);
                }

                _prevVertVel = vy; _prevPlayerPos = current;
                float heightFactor = grounded ? (1f - Mathf.Clamp01((feetY - fogTop) / 1.5f)) : 0f;
                _lastPlayerHeightFactor = heightFactor;

                //Debug.Log($"Grounded: {grounded}, FeetY: {feetY}, FogTop: {fogTop}, HeightFactor: {heightFactor}");

                float radiusUV = Mathf.Clamp(Settings.playerRadiusUV, 0.005f, 0.25f);
                _material.SetVector(s_PlayerUV, playerUV);
                _material.SetVector(s_PlayerVelUV, _playerVelUV);
                _material.SetVector(s_JumpInertiaVel, _lastAirMoveVelUV);
                _material.SetFloat(s_PlayerSpeed, _playerSpeed);
                _material.SetFloat(s_PlayerRadius, radiusUV);
                _material.SetFloat(s_PlayerStrength, Settings.playerDisplacementStrength);
                _material.SetFloat(s_PlayerHeightFactor, heightFactor);
                _material.SetVector(s_PlayerGroundUV, _lastGroundedPlayerUV);

            }
            else
            {
                LastPlayerUV = Vector2.one * 0.5f; _playerSpeed = 0f;
                _material.SetVector(s_PlayerUV, new Vector2(0.5f, 0.5f));
                _material.SetVector(s_PlayerVelUV, Vector2.zero);
                _material.SetVector(s_JumpInertiaVel, Vector2.zero);
                _material.SetFloat(s_PlayerSpeed, 0f);
                _material.SetFloat(s_PlayerRadius, 0.03f);
                _material.SetFloat(s_PlayerStrength, 0f);
                _material.SetFloat(s_PlayerHeightFactor, 0f);
            }

            if (FogController.ConsumePendingSplat(out Vector3 splatWorldPos, out float collisionStrength))
            {
                if (_wasAirborne || collisionStrength > 0.6f)
                {
                    _landingImpulse   = Mathf.Max(_landingImpulse, collisionStrength);
                    _jumpWaveProgress = 0.0f;
                    WorldToFogUV(splatWorldPos, out _jumpOriginUV);
                }
            }

            if (_jumpWaveProgress < 1.0f)
            {
                _jumpWaveProgress = Mathf.Min(1.0f, _jumpWaveProgress + dt * 1.85f); // ~0.54s smooth expansion
                _landingImpulse   = Mathf.Pow(1.0f - _jumpWaveProgress, 1.35f);
            }
            else
            {
                _landingImpulse = 0f;
            }

            // Shockwave max radius in UV: scales from 1.5m base up to ~4.5m depending on Jump Shockwave strength
            float shockMeters = 1.5f * Mathf.Clamp(Settings.jumpImpactStrength, 0.4f, 3.0f);
            float shockMaxUV  = Mathf.Clamp(shockMeters / areaSize.x, 0.02f, 0.35f);

            _material.SetFloat(s_JumpShockwave, _landingImpulse * Settings.jumpImpactStrength);
            _material.SetFloat(s_JumpWaveProgress, _jumpWaveProgress);
            _material.SetFloat(s_JumpWaveMaxRadius, shockMaxUV);
            _material.SetVector(s_JumpOriginUV, _jumpOriginUV);

            // --- Frustum + Distance Culling + Closest-First Sorting for FogColliders ---
            _obstacleCandidates.Clear();
            _splatCandidates.Clear();
            float fogTopY = Settings.fogFloorY + Settings.fogHeight;
            if (cam != null)
                GeometryUtility.CalculateFrustumPlanes(cam, _frustumPlanes);

            for (int i = 0; i < FogCollider.Active.Count; i++)
            {
                FogCollider col = FogCollider.Active[i];
                if (col == null || !col.isActiveAndEnabled) continue;
                if (!col.OverlapsFogHeight(Settings.fogFloorY, fogTopY)) continue;

                Vector3 cPos = col.WorldPos;
                float rMeters = col.GetRadiusMeters();

                // Frustum check (expanded bounds so nearby off-screen wakes stay smooth)
                if (cam != null)
                {
                    Bounds testBounds = new Bounds(cPos, new Vector3(rMeters * 3f, Settings.fogHeight * 2f, rMeters * 3f));
                    if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, testBounds))
                        continue;
                }

                float u   = (cPos.x - _activeWorldMin.x) / areaSize.x;
                float v   = (cPos.z - _activeWorldMin.y) / areaSize.y;
                float rUV = Mathf.Clamp(rMeters / areaSize.x, 0.004f, 0.25f);
                if (u < -rUV || u > 1f + rUV || v < -rUV || v > 1f + rUV) continue;

                float dx = cPos.x - _simCenterXZ.x;
                float dz = cPos.z - _simCenterXZ.y;
                var cand = new ColliderCandidate { distSq = dx * dx + dz * dz, col = col, u = u, v = v, rUV = rUV };

                if (col.solidObstacle) _obstacleCandidates.Add(cand);
                else                   _splatCandidates.Add(cand);
            }

            if (_obstacleCandidates.Count > MAX_OBSTACLES) _obstacleCandidates.Sort(s_CompareByDist);
            if (_splatCandidates.Count    > MAX_SPLATS - 1) _splatCandidates.Sort(s_CompareByDist);

            int splatCount = 0;
            if (PlayerTransform != null && splatCount < MAX_SPLATS)
            {
                float playerGrounded = grounded ? 1f : 0f;
                float radiusUV = Mathf.Clamp(Settings.playerRadiusUV, 0.005f, 0.25f);
                _splatPos[splatCount] = new Vector4(LastPlayerUV.x, LastPlayerUV.y, radiusUV, Settings.playerDisplacementStrength);
                _splatVel[splatCount] = new Vector4(_playerVelUV.x, _playerVelUV.y, _playerSpeed, playerGrounded);
                splatCount++;
            }

            for (int i = 0; i < _splatCandidates.Count && splatCount < MAX_SPLATS; i++)
            {
                var c = _splatCandidates[i];
                Vector3 wVel = c.col.WorldVel;

                float speedXZ = new Vector2(wVel.x, wVel.z).magnitude;

                // Fix definitivo: umbral alto para detectar objetos quietos
                // Si la velocidad es menor a 0.5 m/s, considerar quieto
                float effectiveSpeed = 0f;

                if (c.col.gateByMotion)
                {
                    // Solo inyecta fuerza si se mueve significativamente (> 0.5 m/s)
                    effectiveSpeed = speedXZ > 0.5f ? speedXZ : 0f;
                }
                else
                {
                    // Objetos no gateados: nunca inyectan fuerza base
                    effectiveSpeed = 0f;
                }
#if !UNITY_EDITOR
if (Time.frameCount % 30 == 0 && i < 2)
{
    Debug.Log($"[FogDebug] Obstacle {i}: name={c.col.name} | " +
              $"worldVel={c.col.WorldVel} | speedXZ={speedXZ:F3} | " +
              $"hasRigidbody={c.col.GetComponent<Rigidbody>() != null} | " +
              $"rbVelocity={c.col.GetComponent<Rigidbody>()?.linearVelocity ?? Vector3.zero}");
}
#endif


                Vector2 velUV = new Vector2(wVel.x / areaSize.x, wVel.z / areaSize.y);

                _splatPos[splatCount] = new Vector4(c.u, c.v, c.rUV, c.col.strength);
                _splatVel[splatCount] = new Vector4(velUV.x, velUV.y, effectiveSpeed, 1f);
                splatCount++;
            }

            int obstacleCount = Mathf.Min(_obstacleCandidates.Count, MAX_OBSTACLES);
            for (int i = 0; i < obstacleCount; i++)
            {
                var c = _obstacleCandidates[i];
                _obstaclePos[i] = new Vector4(c.u, c.v, c.rUV, c.col.strength);
            }

            _material.SetInt(s_SplatCount, splatCount);
            _material.SetVectorArray(s_SplatPos, _splatPos);
            _material.SetVectorArray(s_SplatVel, _splatVel);
            _material.SetInt(s_ObstacleCount, obstacleCount);
            _material.SetVectorArray(s_ObstaclePos, _obstaclePos);

            Vector2 windDir = WindOverride.sqrMagnitude > 0.001f ? WindOverride.normalized : Settings.windDirection.normalized;
            _material.SetFloat(s_TimeFog, Time.time);
            _material.SetVector(s_WindDir, windDir);
            _material.SetFloat(s_WindSpeed, Settings.windSpeed * WindSpeedMultiplier);
            _material.SetFloat(s_RecoveryRate, Settings.trailRecoveryRate);
            _material.SetFloat(s_NoiseScale, Settings.noiseScale);
            _material.SetFloat(s_NoiseScale2, Settings.noiseScale * 2.3f);
            _material.SetFloat(s_NoiseTiling, Settings.noiseTiling);
            _material.SetFloat(s_NoiseDistortion, Settings.noiseDistortion);
            _material.SetFloat(s_CurlStrength, Settings.curlStrength);
            _material.SetFloat(s_CurlEps, 0.01f);
            _material.SetFloat(s_DeltaTime, dt);
            _material.SetVector(s_SimDeltaUV, _simDeltaUV);
            _material.SetFloat(s_FogDensityGlobal, Settings.fogDensity * DensityMultiplier);
            _material.SetTexture(s_FogNoiseTex, Settings.noiseTexture != null ? Settings.noiseTexture : Texture2D.whiteTexture);

            int velRes = Mathf.Clamp(Settings.velocityResolution, 64, 256);
            _material.SetFloat(s_InvVelRes, 1f / velRes);
            _material.SetFloat(s_VorticityStrength, Settings.vorticityStrength);
            _material.SetFloat(s_ResetFrame, _resetPending ? 1f : 0f);
            _resetPending = false;
            _material.SetFloat(s_FogThreshold, Settings.fogThreshold);

            #if !UNITY_EDITOR
            // Debug en build: mostrar valores críticos
            if (Time.frameCount % 10 == 0) // Cada 10 frames para no saturar
            {
                Debug.Log($"[FogBuild] dt={dt:F3} | playerSpeed={_playerSpeed:F2} | " +
                          $"simDeltaUV=({_simDeltaUV.x:F4},{_simDeltaUV.y:F4}) | " +
                          $"grounded={grounded} | splatCount={splatCount} | " +
                          $"obstacleCount={obstacleCount}");
            }
            #endif
            // === Actualizar valores de debug ===
            DebugDt = dt;
            DebugPlayerSpeed = _playerSpeed;
            DebugSimDelta = _simDeltaUV;
            DebugVorticity = Settings.vorticityStrength;
            DebugDivergence = Settings.divergenceStrength;
            DebugGrounded = PlayerTransform != null &&
                Physics.Raycast(new Vector3(PlayerTransform.position.x, PlayerTransform.position.y - 1.0f + 0.35f, PlayerTransform.position.z), Vector3.down, 0.55f);

            DebugSettingsInfo = $"vort={Settings.vorticityStrength:F2} | div={Settings.divergenceStrength:F3} | " +
                    $"press={Settings.pressureIterations} | velRes={Settings.velocityResolution} | " +
                    $"rad={Settings.playerRadiusUV:F3} | push={Settings.playerDisplacementStrength:F2} | " +
                    $"recov={Settings.trailRecoveryRate:F2}";

            var obsInfo = new System.Text.StringBuilder();
            for (int i = 0; i < obstacleCount && i < 4; i++)
            {
                var c = _obstacleCandidates[i];
                Vector3 wv = c.col.WorldVel;
                float spd = new Vector2(wv.x, wv.z).magnitude;
                obsInfo.Append($"[{i}:spd={spd:F2},str={c.col.strength:F2}] ");
            }
            DebugObstacleInfo = obsInfo.ToString();


            DebugSplatCount = splatCount;
            DebugObstacleCount = obstacleCount;
        }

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

            _material.SetVector("_PlayerUV", LastPlayerUV);
            _material.SetFloat("_PlayerRadius", Settings.playerRadiusUV);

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


            EnsureCurveLUT();
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null || Settings == null || !Settings.enabled) return;
            var resourcesData = frameData.Get<UniversalResourceData>();
            var cameraData    = frameData.Get<UniversalCameraData>();
            if (!resourcesData.activeColorTexture.IsValid()) return;

            EnsureRenderTextures(Mathf.RoundToInt(Settings.simulationAreaSize));
            if (_densityHandleA == null || _velocityHandleA == null) return;

            // Adaptive frame skipping when frame time exceeds budget
            float minInterval = 0.008f;
            if (Settings.adaptiveSimulation)
            {
                float frameMs = Time.unscaledDeltaTime * 1000f;
                if (frameMs > Settings.frameBudgetMs * 1.35f) minInterval = 0.033f;      // ~30Hz sim
                else if (frameMs > Settings.frameBudgetMs)   minInterval = 0.020f;      // ~50Hz sim
            }

            float now = Time.realtimeSinceStartup;
            bool shouldStep = (_lastSimRealtime < 0f) || (now - _lastSimRealtime >= minInterval);

            TextureHandle densityForComposite;
            TextureHandle upperForComposite;   

            if (shouldStep)
            {
                //float dt = _lastSimRealtime < 0f ? 0.016f : Mathf.Clamp(now - _lastSimRealtime, 0.005f, 0.02f);
                float dt = 0.016f;
                _lastSimRealtime = now;
                StepSimulationState(cameraData.camera, dt);

                int iterations = Mathf.Clamp(Settings.pressureIterations, 0, 32);

                RTHandle vSrcRT = _velPingPong ? _velocityHandleB : _velocityHandleA;
                RTHandle vDstRT = _velPingPong ? _velocityHandleA : _velocityHandleB;
                _velPingPong = !_velPingPong;
                if (iterations > 0) _velPingPong = !_velPingPong;

                RTHandle pInRT  = _pressurePingPong ? _pressureHandleB : _pressureHandleA;
                RTHandle pOutRT = _pressurePingPong ? _pressureHandleA : _pressureHandleB;
                if ((iterations & 1) == 1) _pressurePingPong = !_pressurePingPong;

                RTHandle dSrcRT = _densityPingPong ? _densityHandleB : _densityHandleA;
                RTHandle dDstRT = _densityPingPong ? _densityHandleA : _densityHandleB;
                _densityPingPong = !_densityPingPong;

                RTHandle uSrcRT = _upperPingPong ? _upperHandleB : _upperHandleA;
                RTHandle uDstRT = _upperPingPong ? _upperHandleA : _upperHandleB;
                _upperPingPong = !_upperPingPong;
                TextureHandle uSrc = renderGraph.ImportTexture(uSrcRT);
                TextureHandle uDst = renderGraph.ImportTexture(uDstRT);

                TextureHandle vSrc = renderGraph.ImportTexture(vSrcRT);
                TextureHandle vDst = renderGraph.ImportTexture(vDstRT);
                TextureHandle pIn  = renderGraph.ImportTexture(pInRT);
                TextureHandle pOut = renderGraph.ImportTexture(pOutRT);
                TextureHandle dSrc = renderGraph.ImportTexture(dSrcRT);
                TextureHandle dDst = renderGraph.ImportTexture(dDstRT);

                // Single UnsafePass runs Vel -> Jacobi(N) -> Project -> Density without RenderGraph PassMerger collisions
                using (var b = renderGraph.AddUnsafePass<SimStepPassData>("Fog Simulation Step", out var pds, profilingSampler))
                {
                    pds.material   = _material;
                    pds.iterations = iterations;
                    pds.vSrc = vSrc; pds.vDst = vDst;
                    pds.pIn  = pIn;  pds.pOut = pOut;
                    pds.dSrc = dSrc; pds.dDst = dDst;

                    pds.uSrc = uSrc; pds.uDst = uDst;
                    b.UseTexture(uSrc, AccessFlags.Read); b.UseTexture(uDst, AccessFlags.Write);

                    b.UseTexture(vSrc, AccessFlags.ReadWrite);
                    b.UseTexture(vDst, AccessFlags.ReadWrite);
                    if (iterations > 0)
                    {
                        b.UseTexture(pIn, AccessFlags.ReadWrite);
                        b.UseTexture(pOut, AccessFlags.ReadWrite);
                    }
                    b.UseTexture(dSrc, AccessFlags.Read);
                    b.UseTexture(dDst, AccessFlags.Write);
                    b.AllowPassCulling(false);

                    b.SetRenderFunc((SimStepPassData d, UnsafeGraphContext rg) =>
                    {
                        // 1. Low-res velocity advection + curl + splats + vorticity
                        rg.cmd.SetRenderTarget(d.vDst);
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, d.vSrc);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 4, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);

                        TextureHandle finalVel = d.vDst;

                        // 2. Warm-started Jacobi pressure iterations + projection
                        if (d.iterations > 0)
                        {
                            TextureHandle curIn = d.pIn, curOut = d.pOut;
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

                        // 3. High-res density + rim advection
                        rg.cmd.SetRenderTarget(d.dDst);
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_DensityBuffer, d.dSrc);
                        s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, finalVel);
                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 0, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);

                        if (Settings.useDualLayer)
                        {
                            rg.cmd.SetRenderTarget(d.uDst);
                            s_SharedPropertyBlock.Clear();
                            s_SharedPropertyBlock.SetTexture(s_DensityUpper, d.uSrc);
                            s_SharedPropertyBlock.SetTexture(s_VelocityBuffer, finalVel);
                            rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 6, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                        }

                    });
                }

                _lastVelocityHandle = iterations > 0 ? vSrcRT : vDstRT;
                _lastPressureHandle = (iterations & 1) == 1 ? pOutRT : pInRT;
                densityForComposite = dDst;
                _lastDensityHandle  = dDstRT;

                _lastUpperHandle = uDstRT;   
                upperForComposite = uDst;

            }
            else
            {
                densityForComposite = renderGraph.ImportTexture(_lastDensityHandle ?? _densityHandleA);
                upperForComposite = renderGraph.ImportTexture(_lastUpperHandle ?? _upperHandleA);  

            }

            UpdateCompositeUniforms();

            // --- 4. Composite (Full-Res or Half-Res + Upscale) ---
            if (Settings.halfResComposite)
            {
                var targetDesc = renderGraph.GetTextureDesc(resourcesData.activeColorTexture);
                targetDesc.width       = Mathf.Max(targetDesc.width / 2, 1);
                targetDesc.height      = Mathf.Max(targetDesc.height / 2, 1);
                targetDesc.colorFormat = GraphicsFormat.R16G16B16A16_SFloat;
                targetDesc.clearBuffer = true;
                targetDesc.clearColor  = Color.clear;
                targetDesc.name        = "_FogHalfResTex";

                targetDesc.filterMode = FilterMode.Bilinear;
                targetDesc.wrapMode = TextureWrapMode.Clamp;
                targetDesc.useMipMap = false;

                TextureHandle halfTex  = renderGraph.CreateTexture(targetDesc);

                using (var b = renderGraph.AddRasterRenderPass<CompositePassData>("Fog Composite HalfRes", out var pdc, profilingSampler))
                {
                    pdc.material = _material;
                    pdc.densityTex = densityForComposite;
                    pdc.depthTex = resourcesData.cameraDepthTexture;
                    pdc.upperTex = upperForComposite;
                    b.UseTexture(densityForComposite, AccessFlags.Read);
                    b.UseTexture(upperForComposite, AccessFlags.Read);

                    if (resourcesData.cameraDepthTexture.IsValid())
                        b.UseTexture(resourcesData.cameraDepthTexture, AccessFlags.Read);
                    b.SetRenderAttachment(halfTex, 0, AccessFlags.Write);
                    b.AllowGlobalStateModification(true);
                    b.SetRenderFunc((CompositePassData d, RasterGraphContext rg) =>
                    {
                        rg.cmd.SetGlobalTexture("_CameraDepthTexture", d.depthTex);
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_DensityBuffer, d.densityTex);
                        s_SharedPropertyBlock.SetTexture(s_DensityUpper, d.upperTex);

                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 1, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);


                    });
                }

                using (var b = renderGraph.AddRasterRenderPass<UpscalePassData>("Fog Upscale", out var pdu, profilingSampler))
                {
                    pdu.material = _material; pdu.halfTex = halfTex;
                    b.UseTexture(halfTex, AccessFlags.Read);
                    b.SetRenderAttachment(resourcesData.activeColorTexture, 0, AccessFlags.Write);
                    b.SetRenderFunc((UpscalePassData d, RasterGraphContext rg) =>
                    {
                        var desc = renderGraph.GetTextureDesc(d.halfTex);
                        float texelX = 1.0f / desc.width;
                        float texelY = 1.0f / desc.height;

                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_FogHalfTex, d.halfTex);
                        s_SharedPropertyBlock.SetVector("_HalfTexelSize", new Vector2(texelX, texelY));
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
                    b.UseTexture(upperForComposite, AccessFlags.Read);

                    b.UseTexture(densityForComposite, AccessFlags.Read);

                    if (resourcesData.cameraDepthTexture.IsValid())
                        b.UseTexture(resourcesData.cameraDepthTexture, AccessFlags.Read);
                    b.SetRenderAttachment(resourcesData.activeColorTexture, 0, AccessFlags.Write);
                    b.AllowGlobalStateModification(true);
                    b.SetRenderFunc((CompositePassData d, RasterGraphContext rg) =>
                    {
                        rg.cmd.SetGlobalTexture("_CameraDepthTexture", d.depthTex);
                        s_SharedPropertyBlock.Clear();
                        s_SharedPropertyBlock.SetTexture(s_DensityBuffer, d.densityTex);
                        s_SharedPropertyBlock.SetTexture(s_DensityUpper, d.upperTex);


                        rg.cmd.DrawProcedural(Matrix4x4.identity, d.material, 1, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
                    });
                }
            }
        }

        private void WorldToFogUV(Vector3 worldPos, out Vector2 uv)
        {
            Vector2 range = Vector2.Max(_activeWorldMax - _activeWorldMin, new Vector2(0.001f, 0.001f));
            uv = new Vector2(
                Mathf.Clamp01((worldPos.x - _activeWorldMin.x) / range.x),
                Mathf.Clamp01((worldPos.z - _activeWorldMin.y) / range.y));
        }
    }
}
#pragma warning restore CS0618
#pragma warning restore CS0672
