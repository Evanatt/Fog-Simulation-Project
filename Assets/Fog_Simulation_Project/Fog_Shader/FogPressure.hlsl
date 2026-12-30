#ifndef FOG_PRESSURE_HLSL
#define FOG_PRESSURE_HLSL

TEXTURE2D(_SourcePressure);
SAMPLER(sampler_SourcePressure);
TEXTURE2D(_DivergenceTex);
SAMPLER(sampler_DivergenceTex);
float _InvVelRes;

float FogPressureTap(float2 uv)
{
    return SAMPLE_TEXTURE2D_LOD(_SourcePressure, sampler_SourcePressure, uv, 0).r;
}

float4 FogPressureNeighbours(float2 uv, float center, float walls)
{
    float2 du = float2(_InvVelRes, 0.0);
    float2 dv = float2(0.0, _InvVelRes);
    float4 p = float4(FogPressureTap(uv + du), FogPressureTap(uv - du), FogPressureTap(uv + dv), FogPressureTap(uv - dv));
    float4 blocked = step(0.5, frac(floor(walls + 0.5) / float4(2.0, 4.0, 8.0, 16.0)));
    return lerp(p, center.xxxx, blocked);
}

#endif
