#ifndef FOG_PAINT_ZONE_HLSL
#define FOG_PAINT_ZONE_HLSL

TEXTURE2D(_PaintMaskTex);
SAMPLER(sampler_PaintMaskTex);
float2 _PaintWorldMin, _PaintWorldMax;
float4 _PaintTexelSize;
float _PaintZone, _ZoneBlend;

float FogPaintMask(float2 worldXZ)
{
    float2 uv = (worldXZ - _PaintWorldMin) / max(_PaintWorldMax - _PaintWorldMin, float2(0.001, 0.001));
    float2 edge = min(uv, 1.0 - uv);
    float value = SAMPLE_TEXTURE2D_LOD(_PaintMaskTex, sampler_PaintMaskTex, saturate(uv), 0).r;
    return min(edge.x, edge.y) >= 0.0 ? saturate(value) : 0.0;
}

float FogPaintInfluence(float2 worldXZ, float mask)
{
    float2 texel = (_PaintWorldMax - _PaintWorldMin) * _PaintTexelSize.xy;
    float radius = max(_ZoneBlend, max(texel.x, texel.y) * 2.0);
    float sum = mask;
    for (int i = 0; i < 16; i++)
    {
        float turn = (float)i * 2.39996323;
        float reach = radius * sqrt(((float)i + 0.5) / 16.0);
        sum += FogPaintMask(worldXZ + float2(cos(turn), sin(turn)) * reach);
    }
    return max(mask, sum / 17.0);
}

float FogZoneInfluence(float sd, float ramp)
{
    return 1.0 - smoothstep(-ramp, max(_ZoneBlend - ramp, 0.0), sd);
}

#endif
