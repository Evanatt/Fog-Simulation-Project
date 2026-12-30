#ifndef FOG_SHAPE_HLSL
#define FOG_SHAPE_HLSL

TEXTURE2D(_FogNoiseTex);
SAMPLER(sampler_FogNoiseTex);
float4 _FogNoiseTex_TexelSize;
float _UseNoiseTex, _NoiseScale, _NoiseTiling, _CurlStrength;
float _FogThreshold, _BillowStrength, _TurbulenceScroll;

float FogNoiseTap(float2 uv, float footprint)
{
    float n;
    [branch]
    if (_UseNoiseTex > 0.5)
    {
        float texel = max(_FogNoiseTex_TexelSize.x, 1.0 / 4096.0);
        float width = max(footprint, texel * 1.5);
        float lod = max(log2(width / texel) - 1.0, 0.0);
        float2 a = float2(0.375, 0.125) * width;
        float2 b = float2(-0.125, 0.375) * width;
        n = SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, uv + a, lod).r
            + SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, uv - a, lod).r
            + SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, uv + b, lod).r
            + SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, uv - b, lod).r;
        n *= 0.25;
    }
    else
    {
        n = FBM2(uv * 9.0);
    }
    return n;
}

float FogContrastNoise(float n)
{
    return saturate((n - 0.5) * 1.5 + 0.5);
}

float2 FogWarp(float2 p, float baseScale)
{
    float2 cell = p * baseScale * 2.5;
    float2 n = float2(ValueNoise(cell), ValueNoise(cell + 41.7)) * 0.75
        + float2(ValueNoise(cell * 2.1 + 13.1), ValueNoise(cell * 2.1 + 71.9)) * 0.25 - 0.5;
    return n * _CurlStrength * 0.15;
}

float FogBillowNoise(float2 p, float2 warp, float drift, float footprint)
{
    float baseScale = _NoiseTiling * 0.025;
    float oct = 1.0 + _NoiseScale * 0.5;
    float width = footprint * baseScale;
    float base = FogNoiseTap((p - float2(drift, 0.0)) * baseScale + warp, width);
    float medium = FogNoiseTap((p + float2(drift, drift) * 0.7071) * (baseScale * oct) + warp * 0.8, width * oct);
    float detail = FogNoiseTap((p - float2(drift, drift) * 0.7071) * (baseScale * oct * oct) + warp * 1.2, width * oct * oct);
    return FogContrastNoise(base * 0.32 + medium * 0.43 + detail * 0.25);
}

void FogLayerNoise(float2 worldXZ, float2 scroll, float2 flow, float shear, float texelMeters, out float lower, out float upper)
{
    float2 p = worldXZ - scroll - flow;
    float2 q = worldXZ - scroll - flow * shear;
    float2 warp = FogWarp(p, _NoiseTiling * 0.025);
    float2 lean = float2(cos(_TurbulenceScroll * 0.35), sin(_TurbulenceScroll * 0.27)) * (shear - 1.0) * 3.2;
    float footprint = max(texelMeters * 2.5, 0.2) * (1.0 + _CurlStrength * 0.5);
    lower = FogBillowNoise(p, warp, _TurbulenceScroll, footprint);
    upper = FogBillowNoise(q + lean, warp, _TurbulenceScroll * shear, footprint);
}

#endif
