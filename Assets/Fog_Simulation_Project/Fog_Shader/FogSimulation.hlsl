#ifndef FOG_SIMULATION_HLSL
#define FOG_SIMULATION_HLSL

float Hash12(float2 p)
{
    float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float ValueNoise(float2 uv)
{
    float2 i = floor(uv);
    float2 f = frac(uv);
    float2 u = f * f * (3.0 - 2.0 * f);

    float a = Hash12(i + float2(0.0, 0.0));
    float b = Hash12(i + float2(1.0, 0.0));
    float c = Hash12(i + float2(0.0, 1.0));
    float d = Hash12(i + float2(1.0, 1.0));

    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float FBM2(float2 uv)
{
    return 0.6667 * ValueNoise(uv) + 0.3333 * ValueNoise(uv * 2.15);
}

float4 FogSampleCatmullRom(TEXTURE2D_PARAM(tex, texSampler), float2 uv, float4 texel)
{
    float2 position = uv * texel.zw;
    float2 center = floor(position - 0.5) + 0.5;
    float2 f = position - center;
    float2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f));
    float2 w1 = 1.0 + f * f * (-2.5 + 1.5 * f);
    float2 w2 = f * (0.5 + f * (2.0 - 1.5 * f));
    float2 w3 = f * f * (-0.5 + 0.5 * f);
    float2 w12 = w1 + w2;
    float2 uv0 = (center - 1.0) * texel.xy;
    float2 uv3 = (center + 2.0) * texel.xy;
    float2 uv12 = (center + w2 / w12) * texel.xy;

    float4 middle = SAMPLE_TEXTURE2D_LOD(tex, texSampler, uv12, 0);
    float4 sum = middle * (w12.x * w12.y);
    sum += SAMPLE_TEXTURE2D_LOD(tex, texSampler, float2(uv12.x, uv0.y), 0) * (w12.x * w0.y);
    sum += SAMPLE_TEXTURE2D_LOD(tex, texSampler, float2(uv0.x, uv12.y), 0) * (w0.x * w12.y);
    sum += SAMPLE_TEXTURE2D_LOD(tex, texSampler, float2(uv3.x, uv12.y), 0) * (w3.x * w12.y);
    sum += SAMPLE_TEXTURE2D_LOD(tex, texSampler, float2(uv12.x, uv3.y), 0) * (w12.x * w3.y);
    float weight = w12.x * w12.y + w12.x * w0.y + w0.x * w12.y + w3.x * w12.y + w12.x * w3.y;
    return sum / weight;
}

#endif
