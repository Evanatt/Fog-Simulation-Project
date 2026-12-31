#ifndef FOG_WALLS_HLSL
#define FOG_WALLS_HLSL

#define FOG_SPLASH_LIMIT 3.7
#define FOG_SPLASH_CELLS 64.0
#define FOG_SPLASH_RADIUS 7
#define FOG_SPLASH_FAR 8.0

TEXTURE2D(_WallTex);
SAMPLER(sampler_WallTex);
float _UseWalls;
float4 _WallRect, _WallDecode;

float2 FogSampleWall(float2 worldXZ)
{
    float2 uv = (worldXZ - _WallRect.xy) * _WallRect.zw;
    float2 edge = min(uv, 1.0 - uv);
    float2 raw = SAMPLE_TEXTURE2D_LOD(_WallTex, sampler_WallTex, saturate(uv), 0).rg;
    float inside = min(edge.x, edge.y) > 0.0 && _UseWalls > 0.5 ? 1.0 : 0.0;
    float dist = (raw.r * 2.0 - 1.0) * _WallDecode.x;
    dist = dist > _WallDecode.x * 0.96 ? 100.0 : dist;
    return float2(lerp(100.0, dist, inside), raw.g * _WallDecode.y * inside);
}

float2 FogSampleWallMotion(float2 worldXZ)
{
    float2 uv = (worldXZ - _WallRect.xy) * _WallRect.zw;
    return SAMPLE_TEXTURE2D_LOD(_WallTex, sampler_WallTex, saturate(uv), 0).ba * _WallDecode.w;
}

#ifdef FOG_ZONE_FIELD_HLSL
float2 FogSweepWalls(float2 fog, float2 uv, float4 field, float2 worldRange, float dt)
{
    float2 motion = FogSampleWallMotion(_FogWorldMin + uv * worldRange);
    if (dot(motion, motion) < 0.0025 || field.a < -0.5) return fog;
    float lead = dot(motion, FogWallNormal(uv) * (field.b < 0.0 ? -1.0 : 1.0));
    fog.x = lerp(fog.x, 0.0, saturate(max(-lead, 0.0) * 2.2 * dt));
    fog.y = saturate(fog.y + max(lead, 0.0) * 2.0 * dt * (1.0 - fog.y));
    return fog;
}
#endif

#endif
