#pragma warning disable CS0672
#pragma warning disable CS0618
using System.Collections.Generic;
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
        private RTHandle _paintMergeHandle;
        private RTHandle _paintSmoothHandle;
        private RTHandle _tintNearHandle;
        private RTHandle _tintFarHandle;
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
        private class PaintLayerSet
        {
            public int maskCount;
            public int colorCount;
            public readonly Texture[] masks = new Texture[FogPaintLayer.MaxLayers];
            public readonly Texture[] colors = new Texture[FogPaintLayer.MaxLayers * 2];
            public readonly float[] maskStrength = new float[FogPaintLayer.MaxLayers];
            public readonly float[] colorStrength = new float[FogPaintLayer.MaxLayers * 2];
        }

        private Texture2D _fogCurveLUT;
        private readonly Color32[] _lutPixels = new Color32[256];
        private int _curveHash;
        private int _lastPaintHash;
        private int _confirmSteps;
        private float _nextConfirm;
        private readonly PaintLayerSet _layers = new PaintLayerSet();
        private static bool s_PaintDirty = true;
        private static int s_PaintVersion;
        private static int s_WallMapVersion;
        #endregion

        #region Constants
        private const int ZONE_MAP_RES = 512;
        private const int ZONE_FAR_RES = 1024;
        private const int TINT_MAP_RES = 512;
        private const int MAX_FLUID_RES = 768;
        private const int SHAPE_FAR_RES = 512;
        private const int CONFIRM_COUNT = 6;
        private const float CONFIRM_DELAY = 0.25f;
        private const int PAINT_MERGE_PASS = 18;
        private const int ZONE_TINT_PASS = 19;
        private const int PAINT_TINT_PASS = 20;
        #endregion

        #region PublicPreviewAccessors
        public Texture DensityTexture => _lastDensityHandle;
        public Texture ZoneMapTexture => _zoneMapHandle;
        #endregion

        #region StaticSignals
        public static void MarkWallMapDirty()
        {
            s_WallMapVersion++;
        }

        public static void MarkPaintMaskDirty()
        {
            s_PaintDirty = true;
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

        #region ContentRecovery
        private static bool IsLost(RTHandle handle)
        {
            return handle == null || handle.rt == null || !handle.rt.IsCreated();
        }

        private void InvalidateBakes()
        {
            _bakedZoneHash = 0;
            _bakedFarHash = 0;
            _shapeDirty = true;
            _farBakeCamera = null;
            s_PaintDirty = true;
            _confirmSteps = 0;
            _nextConfirm = Time.realtimeSinceStartup + CONFIRM_DELAY;
        }

        private void ConfirmBakes(float now)
        {
            if (_confirmSteps >= CONFIRM_COUNT || now < _nextConfirm) return;
            _nextConfirm = now + CONFIRM_DELAY * (2 << _confirmSteps++);
            _bakedZoneHash = 0;
            _bakedFarHash = 0;
            s_PaintDirty = true;
        }

#if UNITY_EDITOR
        private int _compileTries;

        private void FinishShaderCompilation()
        {
            if (_compileTries >= 3) return;
            bool compiled = false;
            for (int i = 0; i < _material.passCount; i++)
            {
                if (UnityEditor.ShaderUtil.IsPassCompiled(_material, i)) continue;
                UnityEditor.ShaderUtil.CompilePass(_material, i, true);
                compiled = true;
            }
            if (!compiled)
            {
                _compileTries = 0;
                return;
            }
            _compileTries++;
            _resetPending = true;
            InvalidateBakes();
        }
#endif
        #endregion

        #region RenderTextureAllocation
        public void EnsureRenderTextures(int areaSize)
        {
            EnsureLightMaps();
            int densRes = Mathf.Clamp(Mathf.RoundToInt(areaSize * Settings.texelsPerMeter), 128, MAX_FLUID_RES);
            int velRes = Mathf.Clamp(Settings.velocityResolution, 64, 256);

            bool reallocDens = IsLost(_densityHandleA) || IsLost(_densityHandleB) || IsLost(_upperHandleA) || IsLost(_upperHandleB) || IsLost(_shapeNearHandle) || _densityHandleA.rt.width != densRes;
            bool reallocVel = IsLost(_velocityHandleA) || IsLost(_velocityHandleB) || IsLost(_pressureHandleA) || IsLost(_pressureHandleB) || IsLost(_divergenceHandle) || _velocityHandleA.rt.width != velRes;
            bool reallocZone = IsLost(_zoneMapHandle);
            bool reallocField = IsLost(_zoneFieldHandle) || IsLost(_zoneFarHandle) || IsLost(_zoneIdHandle) || IsLost(_zoneIdFarHandle) || IsLost(_shapeFarHandle) || IsLost(_tintNearHandle) || IsLost(_tintFarHandle)
                || IsLost(_wallMergeHandle) || IsLost(_wallClimbHandle) || IsLost(_wallClimbBackHandle) || IsLost(_splashCellHandle) || IsLost(_splashSkipHandle);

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

                var zoneFarDesc = new RenderTextureDescriptor(ZONE_FAR_RES, ZONE_FAR_RES, GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _zoneFarHandle, zoneFarDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogZoneFar");

                var idDesc = new RenderTextureDescriptor(ZONE_MAP_RES, ZONE_MAP_RES, GraphicsFormat.R8_UNorm, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _zoneIdHandle, idDesc, FilterMode.Point, TextureWrapMode.Clamp, name: "FogZoneId");

                var idFarDesc = new RenderTextureDescriptor(ZONE_FAR_RES, ZONE_FAR_RES, GraphicsFormat.R8_UNorm, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _zoneIdFarHandle, idFarDesc, FilterMode.Point, TextureWrapMode.Clamp, name: "FogZoneIdFar");

                var tintDesc = new RenderTextureDescriptor(TINT_MAP_RES, TINT_MAP_RES, GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.None)
                { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
                RenderingUtils.ReAllocateHandleIfNeeded(ref _tintNearHandle, tintDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogTintNear");
                RenderingUtils.ReAllocateHandleIfNeeded(ref _tintFarHandle, tintDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogTintFar");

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

            InvalidateBakes();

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
                initCmd.SetRenderTarget(_tintNearHandle);
                initCmd.ClearRenderTarget(false, true, Color.clear);
                initCmd.SetRenderTarget(_tintFarHandle);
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

        private bool EnsurePaintBuffers(bool consumeDirty)
        {
            _layers.maskCount = 0;
            _layers.colorCount = 0;
            if (!Settings.enablePaintMask) return false;

            List<FogPaintLayer> layers = Settings.PaintLayers;
            int res = 64;
            for (int i = 0; i < layers.Count; i++)
            {
                FogPaintLayer layer = layers[i];
                if (layer.AddsFog && _layers.maskCount < FogPaintLayer.MaxLayers)
                {
                    res = Mathf.Max(res, layer.mask.width);
                    _layers.masks[_layers.maskCount] = layer.mask;
                    _layers.maskStrength[_layers.maskCount++] = layer.strength;
                }
                if (layer.AddsZoneColor) AddColorLayer(layer.zoneColor, layer.strength);
                if (layer.AddsColor) AddColorLayer(layer.color, layer.strength);
            }
            if (_layers.maskCount == 0) return false;

            res = Mathf.Min(res, 1024);
            bool created = EnsurePaintBuffer(ref _paintMergeHandle, res, "FogPaintMerge");
            if (Settings.smoothPaintEdges) created |= EnsurePaintBuffer(ref _paintSmoothHandle, res, "FogPaintSmooth");
            if (created) s_PaintDirty = true;

            int hash = Settings.smoothPaintEdges ? HashPaint(Settings) * 31 + Settings.paintSmoothRadius.GetHashCode() : HashPaint(Settings);
            if (hash != _lastPaintHash)
            {
                _lastPaintHash = hash;
                s_PaintDirty = true;
            }

            bool needsBake = s_PaintDirty;
            if (consumeDirty) s_PaintDirty = false;
            return needsBake;
        }

        private void AddColorLayer(Texture2D texture, float strength)
        {
            if (_layers.colorCount >= _layers.colors.Length) return;
            _layers.colors[_layers.colorCount] = texture;
            _layers.colorStrength[_layers.colorCount++] = strength;
        }

        private static bool EnsurePaintBuffer(ref RTHandle handle, int res, string name)
        {
            if (!IsLost(handle) && handle.rt.width == res) return false;

            var desc = new RenderTextureDescriptor(res, res, GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.None)
            { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
            RenderingUtils.ReAllocateHandleIfNeeded(ref handle, desc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: name);
            var initCmd = CommandBufferPool.Get("FogPaintInit");
            initCmd.SetRenderTarget(handle);
            initCmd.ClearRenderTarget(false, true, Color.black);
            Graphics.ExecuteCommandBuffer(initCmd);
            CommandBufferPool.Release(initCmd);
            return true;
        }

        private static int HashPaint(FogSimulationSettings settings)
        {
            List<FogPaintLayer> layers = settings.PaintLayers;
            int hash = 17 + s_PaintVersion;
            for (int i = 0; i < layers.Count; i++)
            {
                FogPaintLayer layer = layers[i];
                hash = hash * 31 + (layer.Visible ? layer.strength.GetHashCode() : 0);
                hash = hash * 31 + (layer.mask != null ? layer.mask.GetInstanceID() : 0);
                hash = hash * 31 + (layer.color != null ? layer.color.GetInstanceID() : 0);
                hash = hash * 31 + (layer.AddsZoneColor ? layer.zoneColor.GetInstanceID() : 0);
            }
            return hash;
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
            _paintMergeHandle?.Release();
            _paintSmoothHandle?.Release();
            _tintNearHandle?.Release();
            _tintFarHandle?.Release();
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
            _paintMergeHandle = null;
            _paintSmoothHandle = null;
            _tintNearHandle = null;
            _tintFarHandle = null;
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

            _lastPaintHash = 0;
            s_PaintDirty = true;
            for (int i = 0; i < FogPaintLayer.MaxLayers; i++)
                _layers.masks[i] = null;
            for (int i = 0; i < _layers.colors.Length; i++)
                _layers.colors[i] = null;
        }
        #endregion
    }
}
#pragma warning restore CS0618
#pragma warning restore CS0672
