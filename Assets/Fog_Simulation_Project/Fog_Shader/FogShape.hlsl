#ifndef FOG_SHAPE_HLSL
#define FOG_SHAPE_HLSL

TEXTURE2D(_FogNoiseTex);
SAMPLER(sampler_FogNoiseTex);
float _UseNoiseTex, _NoiseScale, _NoiseTiling, _CurlStrength;
float _FogThreshold, _BillowStrength, _TurbulenceScroll;

float FogNoiseTap(float2 uv)
{
    float n;
    [branch]
    if (_UseNoiseTex > 0.5) n = SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, uv, 0).r;
    else n = FBM2(uv * 9.0);
    return n;
}

float FogContrastNoise(float n)
{
    return saturate((n - 0.5) * 1.5 + 0.5);
}

float2 FogWarp(float2 p, float baseScale)
{
    float2 uv = p * baseScale * 0.5;
    float2 n = float2(FogNoiseTap(uv), FogNoiseTap(uv + 0.37)) - 0.5;
    return n * _CurlStrength * 0.15;
}

float FogBillowNoise(float2 p, float2 warp, float drift)
{
    float baseScale = _NoiseTiling * 0.025;
    float oct = 1.0 + _NoiseScale * 0.5;
    float base = FogNoiseTap((p - float2(drift, 0.0)) * baseScale + warp);
    float medium = FogNoiseTap((p + float2(drift, drift) * 0.7071) * (baseScale * oct) + warp * 0.8);
    float detail = FogNoiseTap((p - float2(drift, drift) * 0.7071) * (baseScale * oct * oct) + warp * 1.2);
    return FogContrastNoise(base * 0.32 + medium * 0.43 + detail * 0.25);
}

void FogLayerNoise(float2 worldXZ, float2 scroll, float2 flow, float shear, out float lower, out float upper)
{
    float2 p = worldXZ - scroll - flow;
    float2 q = worldXZ - scroll - flow * shear;
    float2 warp = FogWarp(p, _NoiseTiling * 0.025);
    float2 lean = float2(cos(_TurbulenceScroll * 0.35), sin(_TurbulenceScroll * 0.27)) * (shear - 1.0) * 3.2;
    lower = FogBillowNoise(p, warp, _TurbulenceScroll);
    upper = FogBillowNoise(q + lean, warp, _TurbulenceScroll * shear);
}

#endif
