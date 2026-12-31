#pragma warning disable CS0672
#pragma warning disable CS0618
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FogSimulation
{
    public partial class FogSimulationPass : ScriptableRenderPass
    {
        #region BufferHandles
        private RTHandle _densityHandleA;
        private RTHandle _densityHandleB;
        private RTHandle _velocityHandleA;
        private RTHandle _velocityHandleB;
        private RTHandle _pressureHandleA;
        private RTHandle _pressureHandleB;
        private RTHandle _upperHandleA;
        private RTHandle _upperHandleB;

        private RTHandle _zoneMapHandle;
        private RTHandle _zoneFarHandle;
        private RTHandle _zoneIdHandle;
        private RTHandle _zoneIdFarHandle;
        private RTHandle _zoneFieldHandle;
        private RTHandle _paintSmoothHandle;
        private RTHandle _divergenceHandle;
        private RTHandle _shapeNearHandle;
        private RTHandle _shapeFarHandle;
        private RTHandle _wallClimbHandle;
        private RTHandle _wallClimbBackHandle;
        private RTHandle _wallMergeHandle;
        private RTHandle _splashCellHandle;
        private RTHandle _splashSkipHandle;
        private const int SPLASH_CELLS = 64;

        private RTHandle _lastDensityHandle;
        private RTHandle _lastVelocityHandle;
        private RTHandle _lastPressureHandle;
        private RTHandle _lastUpperHandle;
        #endregion

        #region PingPongFlags
        private bool _densityPingPong;
        private bool _velPingPong;
        private bool _pressurePingPong;
        private bool _upperPingPong;
        #endregion

        #region CurveAndPaintCache
        private Texture2D _fogCurveLUT;
        private readonly Color32[] _lutPixels = new Color32[256];
        private int _curveHash;
        private Texture2D _lastPaintAsset;
        private float _lastPaintSmoothRadius = -1f;
        private static bool s_PaintSmoothDirty = true;
        private static int s_PaintVersion;
        private static int s_WallMapVersion;
        #endregion

        #region Constants
        private const int ZONE_MAP_RES = 512;
        private const int MAX_FLUID_RES = 768;
        private const int SHAPE_FAR_RES = 512;
        #endregion

        #region PublicPreviewAccessors
        public Texture DensityTexture => _lastDensityHandle;
        public Texture UpperTexture => _lastUpperHandle;
        public Texture ZoneMapTexture => _zoneMapHandle;
        public Texture ZoneFieldTexture => _zoneFieldHandle;
        public Texture PaintPreviewTexture => GetActivePaintTexture();
        #endregion

        #region StaticSignals
        public static void MarkWallMapDirty()
        {
            s_WallMapVersion++;
        }

        public static void MarkPaintMaskDirty()
        {
            s_PaintSmoothDirty = true;
            s_PaintVersion++;
        }
        #endregion

        #region CurveLUT
        private void EnsureCurveLUT()
        {
            bool created = _fogCurveLUT == null;
            if (created)
            {
                _fogCurveLUT = new Texture2D(256, 1, TextureFormat.R8, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            _material.SetTexture(s_FogCurveTex, _fogCurveLUT);
            int hash = HashCurve(Settings.fogDensityCurve);
            if (!created && hash == _curveHash) return;
            _curveHash = hash;

            for (int i = 0; i < 256; i++)
            {
                float v = Settings.fogDensityCurve != null ? Mathf.Clamp01(Settings.fogDensityCurve.Evaluate(i / 255f)) : i / 255f;
                byte b = (byte)(v * 255f);
                _lutPixels[i] = new Color32(b, b, b, 255);
            }

            _fogCurveLUT.SetPixels32(_lutPixels);
            _fogCurveLUT.Apply(false, false);
        }

        private static int HashCurve(AnimationCurve curve)
        {
            if (curve == null) return 0;
            int hash = 17 + curve.length;
            for (int i = 0; i < curve.length; i++)
            {
                Keyframe key = curve[i];
                hash = hash * 31 + key.time.GetHashCode();
                hash = hash * 31 + key.value.GetHashCode();
                hash = hash * 31 + key.inTangent.GetHashCode();
                hash = hash * 31 + key.outTangent.GetHashCode();
                hash = hash * 31 + key.inWeight.GetHashCode();
                hash = hash * 31 + key.outWeight.GetHashCode();
            }
            return hash;
        }
        #endregion

        #region RenderTextureAllocation
        public void EnsureRenderTextures(int areaSize)
        {
            EnsureLightMaps();
            int densRes = Mathf.Clamp(Mathf.RoundToInt(areaSize * Settings.texelsPerMeter), 128, MAX_FLUID_RES);
            int velRes = Mathf.Clamp(Settings.velocityResolution, 64, 256);

            bool reallocDens = _densityHandleA == null || _densityHandleA.rt == null || _densityHandleA.rt.width != densRes;
            bool reallocVel = _velocityHandleA == null || _velocityHandleA.rt == null || _velocityHandleA.rt.width != velRes;
            bool reallocZone = _zoneMapHandle == null || _zoneMapHandle.rt == null || _zoneMapHandle.rt.width != ZONE_MAP_RES;
            bool reallocField = _zoneFieldHandle == null || _zoneFieldHandle.rt == null || _zoneFarHandle == null || _zoneFarHandle.rt == null || _zoneIdHandle == null || _zoneIdHandle.rt == null || _zoneIdFarHandle == null || _zoneIdFarHandle.rt == null || _shapeFarHandle == null || _shapeFarHandle.rt == null || _wallMergeHandle == null || _wallMergeHandle.rt == null || _wallClimbHandle == null || _wallClimbHandle.rt == null || _wallClimbBackHandle == null || _wallClimbBackHandle.rt == null || _splashCellHandle == null || _splashCellHandle.rt == null || _splashSkipHandle == null || _splashSkipHandle.rt == null;

            if (!reallocDens && !reallocVel && !reallocZone && !reallocField) return;

            if (reallocDens)
            {
                var dDesc = new RenderTextureDescriptor(densRes, densRes, GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _densityHandleA, dDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogDensity_A");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _densityHandleB, dDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogDensity_B");

                var sDesc = new RenderTextureDescriptor(densRes, densRes, GraphicsFormat.R8G8B8A8_UNorm, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _shapeNearHandle, sDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogShapeNear");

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
                RenderingUtils.ReAllocateHandleIfNeeded(ref _divergenceHandle, vDesc, FilterMode.Point, TextureWrapMode.Clamp, name: "FogDivergence");

                var pDesc = new RenderTextureDescriptor(velRes, velRes, GraphicsFormat.R16_SFloat, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _pressureHandleA, pDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogPressure_A");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _pressureHandleB, pDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogPressure_B");
            }

            if (reallocZone)
            {
                var zDesc = new RenderTextureDescriptor(ZONE_MAP_RES, ZONE_MAP_RES, GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _zoneMapHandle, zDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogZoneMap");
            }

            if (reallocField)
            {
                var fDesc = new RenderTextureDescriptor(ZONE_MAP_RES, ZONE_MAP_RES, GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _zoneFieldHandle, fDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogZoneField");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _zoneFarHandle, fDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogZoneFar");

                var idDesc = new RenderTextureDescriptor(ZONE_MAP_RES, ZONE_MAP_RES, GraphicsFormat.R8_UNorm, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _zoneIdHandle, idDesc, FilterMode.Point, TextureWrapMode.Clamp, name: "FogZoneId");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _zoneIdFarHandle, idDesc, FilterMode.Point, TextureWrapMode.Clamp, name: "FogZoneIdFar");

                var farDesc = new RenderTextureDescriptor(SHAPE_FAR_RES, SHAPE_FAR_RES, GraphicsFormat.R8G8B8A8_UNorm, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _shapeFarHandle, farDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogShapeFar");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _wallClimbHandle, fDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogWallClimb_A");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _wallClimbBackHandle, fDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogWallClimb_B");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _wallMergeHandle, fDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogWallMerge");

                var cellDesc = new RenderTextureDescriptor(SPLASH_CELLS, SPLASH_CELLS, GraphicsFormat.R8G8B8A8_UNorm, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _splashCellHandle, cellDesc, FilterMode.Point, TextureWrapMode.Clamp, name: "FogSplashCells");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _splashSkipHandle, cellDesc, FilterMode.Point, TextureWrapMode.Clamp, name: "FogSplashSkip");
            }

            _bakedZoneHash = 0;
            _shapeDirty = true;
            _farBakeCamera = null;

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

            if (reallocZone)
            {
                initCmd.SetRenderTarget(_zoneMapHandle);
                initCmd.ClearRenderTarget(false, true, new Color(1f, 1f, 0f, 1f));
            }

            if (reallocField)
            {
                initCmd.SetRenderTarget(_zoneFieldHandle);
                initCmd.ClearRenderTarget(false, true, new Color(0f, 0f, 100f, 0f));
                initCmd.SetRenderTarget(_zoneFarHandle);
                initCmd.ClearRenderTarget(false, true, Color.clear);
                initCmd.SetRenderTarget(_zoneIdHandle);
                initCmd.ClearRenderTarget(false, true, Color.clear);
                initCmd.SetRenderTarget(_zoneIdFarHandle);
                initCmd.ClearRenderTarget(false, true, Color.clear);
                initCmd.SetRenderTarget(_wallClimbHandle);
                initCmd.ClearRenderTarget(false, true, Color.clear);
                initCmd.SetRenderTarget(_wallClimbBackHandle);
                initCmd.ClearRenderTarget(false, true, Color.clear);
                initCmd.SetRenderTarget(_wallMergeHandle);
                initCmd.ClearRenderTarget(false, true, new Color(1f, 0f, 0f, 0f));
                initCmd.SetRenderTarget(_splashCellHandle);
                initCmd.ClearRenderTarget(false, true, Color.clear);
                initCmd.SetRenderTarget(_splashSkipHandle);
                initCmd.ClearRenderTarget(false, true, Color.clear);
            }

            Graphics.ExecuteCommandBuffer(initCmd);
            CommandBufferPool.Release(initCmd);
        }

        private bool EnsurePaintSmoothBuffer(bool consumeDirty)
        {
            if (Settings == null || !Settings.enablePaintMask || !Settings.smoothPaintEdges || Settings.paintMaskAsset == null)
                return false;

            int res = Mathf.Clamp(Settings.paintMaskAsset.width, 64, 1024);
            bool realloc = _paintSmoothHandle == null || _paintSmoothHandle.rt == null || _paintSmoothHandle.rt.width != res;

            if (realloc)
            {
                var pDesc = new RenderTextureDescriptor(res, res, GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _paintSmoothHandle, pDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogPaintSmooth");
                var initCmd = CommandBufferPool.Get("FogPaintSmoothInit");
                initCmd.SetRenderTarget(_paintSmoothHandle);
                initCmd.ClearRenderTarget(false, true, Color.white);
                Graphics.ExecuteCommandBuffer(initCmd);
                CommandBufferPool.Release(initCmd);
                s_PaintSmoothDirty = true;
            }

            if (_lastPaintAsset != Settings.paintMaskAsset || !Mathf.Approximately(_lastPaintSmoothRadius, Settings.paintSmoothRadius))
            {
                _lastPaintAsset = Settings.paintMaskAsset;
                _lastPaintSmoothRadius = Settings.paintSmoothRadius;
                s_PaintSmoothDirty = true;
            }

            bool needsBake = s_PaintSmoothDirty;
            if (consumeDirty)
                s_PaintSmoothDirty = false;
            return needsBake;
        }

        private Texture GetActivePaintTexture()
        {
            if (Settings == null || !Settings.enablePaintMask || Settings.paintMaskAsset == null)
                return Texture2D.whiteTexture;

            if (Settings.smoothPaintEdges && _paintSmoothHandle != null && _paintSmoothHandle.rt != null)
                return _paintSmoothHandle;

            return Settings.paintMaskAsset;
        }

        public void ReleaseRenderTextures()
        {
            _densityHandleA?.Release();
            _densityHandleB?.Release();
            _velocityHandleA?.Release();
            _velocityHandleB?.Release();
            _pressureHandleA?.Release();
            _pressureHandleB?.Release();
            _upperHandleA?.Release();
            _upperHandleB?.Release();
            _zoneMapHandle?.Release();
            _zoneFarHandle?.Release();
            _zoneIdHandle?.Release();
            _zoneIdFarHandle?.Release();
            _zoneFieldHandle?.Release();
            _paintSmoothHandle?.Release();
            _divergenceHandle?.Release();
            _shapeNearHandle?.Release();
            _shapeFarHandle?.Release();
            _wallClimbHandle?.Release();
            _wallClimbBackHandle?.Release();
            _wallMergeHandle?.Release();
            _splashCellHandle?.Release();
            _splashSkipHandle?.Release();
            ReleaseLightMaps();

            _densityHandleA = _densityHandleB = null;
            _velocityHandleA = _velocityHandleB = null;
            _pressureHandleA = _pressureHandleB = null;
            _upperHandleA = _upperHandleB = null;
            _zoneMapHandle = null;
            _zoneFarHandle = null;
            _zoneIdHandle = null;
            _zoneIdFarHandle = null;
            _zoneFieldHandle = null;
            _paintSmoothHandle = null;
            _divergenceHandle = null;
            _shapeNearHandle = null;
            _shapeFarHandle = null;
            _wallClimbHandle = null;
            _wallClimbBackHandle = null;
            _wallMergeHandle = null;
            _splashCellHandle = null;
            _splashSkipHandle = null;

            _lastDensityHandle = _lastVelocityHandle = _lastPressureHandle = _lastUpperHandle = null;

            if (_fogCurveLUT != null)
            {
                Object.DestroyImmediate(_fogCurveLUT);
                _fogCurveLUT = null;
            }

            _lastPaintAsset = null;
            _lastPaintSmoothRadius = -1f;
            s_PaintSmoothDirty = true;
        }
        #endregion
    }
}
#pragma warning restore CS0618
#pragma warning restore CS0672
