#ifndef FOG_TINT_HLSL
#define FOG_TINT_HLSL

TEXTURE2D(_TintNearTex);
SAMPLER(sampler_TintNearTex);
TEXTURE2D(_TintFarTex);
SAMPLER(sampler_TintFarTex);
TEXTURE2D(_FogLightFarTex);
SAMPLER(sampler_FogLightFarTex);
float _UseTint, _LightTint;

float FogLuminance(float3 color)
{
    return dot(color, float3(0.2126, 0.7152, 0.0722));
}

float3 FogApplyLightTint(float3 color, float3 lit, float height)
{
    float level = max(lit.r, max(lit.g, lit.b));
    float reach = level * _LightTint;
    float amount = 0.9 * reach / (reach + 0.8);
    amount *= lerp(0.35, 1.0, smoothstep(0.1, 0.7, height));
    float3 hue = lit / max(level, 1e-4);
    float peak = max(color.r, max(color.g, color.b));
    float scale = min(FogLuminance(color) / max(FogLuminance(hue), 1e-3), peak * 1.35);
    return lerp(color, hue * scale, amount);
}

float3 FogTintedColor(float2 worldXZ, float height)
{
    float3 color = _FogColor.rgb;
    if (_UseTint < 0.5 && _LightTint < 0.001) return color;

    float2 nearUV = (worldXZ - _FogWorldMin) / max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
    float2 farUV = (worldXZ - _ShapeFarRect.xy) * _ShapeFarRect.zw;
    float2 edge = min(nearUV, 1.0 - nearUV);
    float nearWeight = smoothstep(0.0, 0.06, min(edge.x, edge.y));

    if (_UseTint > 0.5)
    {
        float4 tint = lerp(
            SAMPLE_TEXTURE2D_LOD(_TintFarTex, sampler_TintFarTex, farUV, 0),
            SAMPLE_TEXTURE2D_LOD(_TintNearTex, sampler_TintNearTex, nearUV, 0), nearWeight);
        color = color * saturate(1.0 - tint.a) + tint.rgb;
    }
    if (_LightTint > 0.001)
    {
        float3 lit = lerp(
            SAMPLE_TEXTURE2D_LOD(_FogLightFarTex, sampler_FogLightFarTex, farUV, 0).rgb,
            SAMPLE_TEXTURE2D_LOD(_FogLightTex, sampler_FogLightTex, nearUV, 0).rgb, nearWeight);
        color = FogApplyLightTint(color, lit, height);
    }
    return color;
}

#endif
