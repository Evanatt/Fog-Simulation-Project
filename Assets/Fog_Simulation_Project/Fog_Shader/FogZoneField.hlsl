#ifndef FOG_ZONE_FIELD_HLSL
#define FOG_ZONE_FIELD_HLSL

#define FOG_FIELD_TEXEL (1.0 / 512.0)
#define FOG_WALL_BOUNCE 0.35
#define FOG_WIND_TO_UV 0.004

TEXTURE2D(_ZoneFieldTex);
SAMPLER(sampler_ZoneFieldTex);
float2 _FogWorldMin, _FogWorldMax;

float4 FogSampleField(float2 uv)
{
    return SAMPLE_TEXTURE2D_LOD(_ZoneFieldTex, sampler_ZoneFieldTex, saturate(uv), 0);
}

float FogWallBand()
{
    float2 range = max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
    return max(max(range.x, range.y) / 128.0, 0.4);
}

float2 FogWallNormal(float2 uv)
{
    float e = FOG_FIELD_TEXEL * 1.5;
    float2 g = float2(
        FogSampleField(uv + float2(e, 0.0)).b - FogSampleField(uv - float2(e, 0.0)).b,
        FogSampleField(uv + float2(0.0, e)).b - FogSampleField(uv - float2(0.0, e)).b);
    float len = length(g);
    return len > 1e-4 ? g / len : float2(0.0, 0.0);
}

float2 FogApplyWall(float2 vel, float2 uv, float sd)
{
    float band = FogWallBand();
    if (abs(sd) >= band) return vel;

    float2 n = FogWallNormal(uv) * (sd < 0.0 ? 1.0 : -1.0);
    float into = dot(vel, n);
    if (into <= 0.0) return vel;

    float k = 1.0 - smoothstep(band * 0.4, band, abs(sd));
    return vel - n * into * k * (1.0 + FOG_WALL_BOUNCE);
}

bool FogCrossesWall(float sdA, float sdB)
{
    return (sdA < 0.0) != (sdB < 0.0);
}

#endif
