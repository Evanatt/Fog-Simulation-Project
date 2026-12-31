#pragma warning disable CS0672
#pragma warning disable CS0618
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace FogSimulation
{
    public partial class FogSimulationPass : ScriptableRenderPass
    {
        #region LightConstants
        private const int MAX_FOG_LIGHTS = 32;
        private const int LIGHT_MAP_RES = 256;
        private const int LIGHT_FAR_RES = 512;
        private const int LIGHT_BAKE_PASS = 16;
        private const int AlphaFormatSrgb = 54;
        private const int AlphaFormatUnorm = 55;

        private static readonly int s_FogLightTex = Shader.PropertyToID("_FogLightTex");
        private static readonly int s_FogLightFarTex = Shader.PropertyToID("_FogLightFarTex");
        private static readonly int s_FogLightColor = Shader.PropertyToID("_FogLightColor");
        private static readonly int s_LightTint = Shader.PropertyToID("_LightTint");
        private static readonly int s_LightInfluence = Shader.PropertyToID("_LightInfluence");
        private static readonly int s_LightThicken = Shader.PropertyToID("_LightThicken");
        private static readonly int s_LightThreshold = Shader.PropertyToID("_LightThreshold");
        private static readonly int s_LightFull = Shader.PropertyToID("_LightFull");
        private static readonly int s_FogLightPos = Shader.PropertyToID("_FogLightPos");
        private static readonly int s_FogLightDir = Shader.PropertyToID("_FogLightDir");
        private static readonly int s_FogLightCone = Shader.PropertyToID("_FogLightCone");
        private static readonly int s_FogLightCookieInfo = Shader.PropertyToID("_FogLightCookieInfo");
        private static readonly int s_FogLightCookieMatrix = Shader.PropertyToID("_FogLightCookieMatrix");
        private static readonly int s_FogLightCookie = Shader.PropertyToID("_FogLightCookie");
        private static readonly int s_FogLightCookieCube = Shader.PropertyToID("_FogLightCookieCube");
        private static readonly Matrix4x4 s_CookieProjection = Matrix4x4.Ortho(-0.5f, 0.5f, -0.5f, 0.5f, -0.5f, 0.5f);
        #endregion

        #region LightState
        private class FogLightSet
        {
            public int count;
            public readonly Vector4[] position = new Vector4[MAX_FOG_LIGHTS];
            public readonly Vector4[] direction = new Vector4[MAX_FOG_LIGHTS];
            public readonly Vector4[] color = new Vector4[MAX_FOG_LIGHTS];
            public readonly Vector4[] cone = new Vector4[MAX_FOG_LIGHTS];
            public readonly Vector4[] cookieInfo = new Vector4[MAX_FOG_LIGHTS];
            public readonly Matrix4x4[] cookieMatrix = new Matrix4x4[MAX_FOG_LIGHTS];
            public readonly Texture[] cookie = new Texture[MAX_FOG_LIGHTS];
        }

        private class LightBakePassData
        {
            public Material material;
            public FogLightSet lights;
            public TextureHandle zoneMap;
            public Vector4 bakeMin;
            public Vector4 bakeMax;
        }

        private readonly FogLightSet _lights = new FogLightSet();
        private RTHandle _lightNearHandle;
        private RTHandle _lightFarHandle;
        #endregion

        #region LightBuffers
        private void EnsureLightMaps()
        {
            if (_lightNearHandle != null && _lightNearHandle.rt != null && _lightFarHandle != null && _lightFarHandle.rt != null) return;

            var desc = new RenderTextureDescriptor(LIGHT_MAP_RES, LIGHT_MAP_RES, GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.None)
            { msaaSamples = 1, enableRandomWrite = false, sRGB = false };
            RenderingUtils.ReAllocateHandleIfNeeded(ref _lightNearHandle, desc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogLightNear");
            desc.width = desc.height = LIGHT_FAR_RES;
            RenderingUtils.ReAllocateHandleIfNeeded(ref _lightFarHandle, desc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "FogLightFar");
        }

        private void ReleaseLightMaps()
        {
            _lightNearHandle?.Release();
            _lightFarHandle?.Release();
            _lightNearHandle = _lightFarHandle = null;
            for (int i = 0; i < MAX_FOG_LIGHTS; i++)
                _lights.cookie[i] = null;
        }
        #endregion

        #region LightCollection
        private void ApplyLightUniforms()
        {
            _material.SetFloat(s_LightInfluence, Settings.enableLightReaction ? Settings.lightInfluence : 0f);
            _material.SetFloat(s_LightTint, Settings.LightTintsFog ? Settings.lightTintStrength : 0f);
            _material.SetFloat(s_LightThicken, Settings.lightMode == FogLightMode.Thicken ? 1f : 0f);
            _material.SetFloat(s_LightThreshold, Settings.lightThreshold);
            _material.SetFloat(s_LightFull, Mathf.Max(Settings.lightFull, Settings.lightThreshold + 0.05f));
        }

        private void CollectLights(UniversalLightData lightData, UniversalShadowData shadowData, bool hasShadowMap)
        {
            NativeArray<VisibleLight> visible = lightData.visibleLights;
            int count = 0;
            for (int i = 0; i < visible.Length && count < MAX_FOG_LIGHTS; i++)
            {
                VisibleLight item = visible[i];
                bool directional = item.lightType == LightType.Directional;
                bool spot = item.lightType == LightType.Spot;
                if (!directional && !spot && item.lightType != LightType.Point) continue;
                if (directional && !(Settings.lightUseDirectional && Settings.LightThinsFog)) continue;

                float intensity = item.finalColor.maxColorComponent;
                if (intensity < 0.001f) continue;

                bool baked = !directional && Settings.LightTintsFog && IsLightBaked(item.localToWorldMatrix.GetColumn(3), item.range);
                if (baked && !Settings.LightThinsFog) continue;

                Light light = item.light;
                Matrix4x4 toWorld = item.localToWorldMatrix;
                Vector4 position = toWorld.GetColumn(3);
                Vector4 forward = toWorld.GetColumn(2);
                float kind = directional ? 0f : spot ? 1f : 2f;
                float shadows = directional && i == lightData.mainLightIndex && Settings.lightUseShadows && hasShadowMap && shadowData.supportsMainLightShadows
                    ? Mathf.Max(shadowData.mainLightShadowCascadesCount, 1)
                    : 0f;

                float outer = Mathf.Cos(item.spotAngle * 0.5f * Mathf.Deg2Rad);
                float inner = light != null && spot ? Mathf.Cos(light.innerSpotAngle * 0.5f * Mathf.Deg2Rad) : outer + 0.05f;

                _lights.position[count] = new Vector4(position.x, position.y, position.z, kind);
                _lights.direction[count] = new Vector4(forward.x, forward.y, forward.z, intensity);
                Color tint = item.finalColor / intensity;
                _lights.color[count] = baked ? Vector4.zero : new Vector4(tint.r, tint.g, tint.b, 1f);
                _lights.cone[count] = new Vector4(1f / Mathf.Max(item.range * item.range, 0.0001f), outer, 1f / Mathf.Max(inner - outer, 0.001f), item.range);
                CollectCookie(count, light, item, directional, spot, shadows);
                count++;
            }

            for (int i = count; i < _lights.count; i++)
                _lights.cookie[i] = null;
            _lights.count = count;
        }

        private bool IsLightBaked(Vector3 position, float range)
        {
            if (!Settings.enablePaintMask) return false;
            List<FogPaintLayer> layers = Settings.PaintLayers;
            for (int i = 0; i < layers.Count; i++)
                if (layers[i].ReplacesLights && layers[i].HasBaked(position, range)) return true;
            return false;
        }

        private void CollectCookie(int index, Light light, in VisibleLight item, bool directional, bool spot, float shadows)
        {
            Texture cookie = light != null ? light.cookie : null;
            bool cube = !directional && !spot;
            if (cookie != null && (cookie.dimension == TextureDimension.Cube) != cube) cookie = null;

            Matrix4x4 matrix = item.localToWorldMatrix.inverse;
            if (cookie != null && directional)
            {
                Vector2 size = Vector2.one;
                Vector2 offset = Vector2.zero;
                if (light.TryGetComponent(out UniversalAdditionalLightData extra))
                {
                    size = extra.lightCookieSize;
                    offset = extra.lightCookieOffset;
                }
                Vector2 scale = new Vector2(1f / Mathf.Max(Mathf.Abs(size.x), 0.001f) * Mathf.Sign(size.x), 1f / Mathf.Max(Mathf.Abs(size.y), 0.001f) * Mathf.Sign(size.y));
                Matrix4x4 placement = Matrix4x4.Scale(new Vector3(scale.x, scale.y, 1f));
                placement.SetColumn(3, new Vector4(-offset.x * scale.x, -offset.y * scale.y, 0f, 1f));
                matrix = s_CookieProjection * placement * matrix;
            }
            else if (cookie != null && spot)
            {
                Matrix4x4 projection = Matrix4x4.Perspective(item.spotAngle, 1f, 0.001f, item.range);
                projection.SetColumn(2, projection.GetColumn(2) * -1f);
                matrix = projection * matrix;
            }

            int format = cookie != null ? (int)cookie.graphicsFormat : 0;
            bool alphaOnly = format == AlphaFormatSrgb || format == AlphaFormatUnorm;
            _lights.cookie[index] = cookie;
            _lights.cookieMatrix[index] = matrix;
            _lights.cookieInfo[index] = new Vector4(cookie != null ? 1f : 0f, alphaOnly ? 1f : 0f, shadows, 0f);
        }
        #endregion

        #region LightBake
        private void RecordLightBake(RenderGraph renderGraph, string passName, TextureHandle target, TextureHandle zoneMap, TextureHandle shadowMap, bool hasShadowMap, Vector4 bakeMin, Vector4 bakeMax)
        {
            using (var b = renderGraph.AddRasterRenderPass<LightBakePassData>(passName, out var pdl, profilingSampler))
            {
                pdl.material = _material;
                pdl.lights = _lights;
                pdl.zoneMap = zoneMap;
                pdl.bakeMin = bakeMin;
                pdl.bakeMax = bakeMax;
                b.UseTexture(zoneMap, AccessFlags.Read);
                if (hasShadowMap)
                    b.UseTexture(shadowMap, AccessFlags.Read);
                b.SetRenderAttachment(target, 0, AccessFlags.Write);
                b.SetRenderFunc(static (LightBakePassData d, RasterGraphContext rg) => DrawLights(d, rg.cmd));
            }
        }

        private static void DrawLights(LightBakePassData d, RasterCommandBuffer cmd)
        {
            cmd.ClearRenderTarget(false, true, Color.clear);
            FogLightSet set = d.lights;
            for (int i = 0; i < set.count; i++)
            {
                Vector4 position = set.position[i];
                float range = set.cone[i].w;
                bool local = position.w > 0.5f;
                if (local && (position.x + range < d.bakeMin.x || position.x - range > d.bakeMax.x
                    || position.z + range < d.bakeMin.y || position.z - range > d.bakeMax.y)) continue;

                bool cube = position.w > 1.5f;
                Texture cookie = set.cookie[i];
                s_SharedPropertyBlock.Clear();
                s_SharedPropertyBlock.SetTexture(s_ZoneMapTex, d.zoneMap);
                s_SharedPropertyBlock.SetVector(s_BakeWorldMin, d.bakeMin);
                s_SharedPropertyBlock.SetVector(s_BakeWorldMax, d.bakeMax);
                s_SharedPropertyBlock.SetVector(s_FogLightPos, position);
                s_SharedPropertyBlock.SetVector(s_FogLightDir, set.direction[i]);
                s_SharedPropertyBlock.SetVector(s_FogLightColor, set.color[i]);
                s_SharedPropertyBlock.SetVector(s_FogLightCone, set.cone[i]);
                s_SharedPropertyBlock.SetVector(s_FogLightCookieInfo, set.cookieInfo[i]);
                s_SharedPropertyBlock.SetMatrix(s_FogLightCookieMatrix, set.cookieMatrix[i]);
                s_SharedPropertyBlock.SetTexture(s_FogLightCookie, cookie != null && !cube ? cookie : Texture2D.whiteTexture);
                s_SharedPropertyBlock.SetTexture(s_FogLightCookieCube, cookie != null && cube ? cookie : CoreUtils.whiteCubeTexture);
                cmd.DrawProcedural(Matrix4x4.identity, d.material, LIGHT_BAKE_PASS, MeshTopology.Triangles, 3, 1, s_SharedPropertyBlock);
            }
        }
        #endregion
    }
}
#pragma warning restore CS0618
#pragma warning restore CS0672
