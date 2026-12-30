#ifndef FOG_HALF_RES_HLSL
#define FOG_HALF_RES_HLSL

float4 _FogFullSize, _FogHalfSize;

float FogLoadDepth(int2 pixel)
{
    float raw = LoadSceneDepth((uint2)clamp(pixel, int2(0, 0), (int2)_FogFullSize.xy - 1));
    #if defined(UNITY_REVERSED_Z)
        return raw;
    #else
        return 1.0 - raw;
    #endif
}

float2 FogDepthGradient(int2 pixel, int stride, float center)
{
    float r = FogLoadDepth(pixel + int2(stride, 0)) - center;
    float l = center - FogLoadDepth(pixel - int2(stride, 0));
    float u = FogLoadDepth(pixel + int2(0, stride)) - center;
    float d = center - FogLoadDepth(pixel - int2(0, stride));
    return float2(abs(r) < abs(l) ? r : l, abs(u) < abs(d) ? u : d) / (float)stride;
}

float FogDepthWeight(float depth, float predicted, float center)
{
    float rel = 12.0 * (depth - predicted) / max(max(depth, center), 1e-6);
    float w = 1.0 / (1.0 + rel * rel);
    return w * w;
}

float FogOrderedJitter(int2 pixel)
{
    int2 low = pixel & 1;
    int2 high = (pixel >> 1) & 1;
    int fine = ((low.x ^ low.y) << 1) | low.y;
    int coarse = ((high.x ^ high.y) << 1) | high.y;
    return ((float)(fine * 4 + coarse) + 0.5) / 16.0;
}

#endif
