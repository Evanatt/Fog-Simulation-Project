#ifndef FOG_SPLASH_HLSL
#define FOG_SPLASH_HLSL

#define FOG_SPLASH_STEPS 64

float _WallClimbTime;
float _WallBounce;

float FogSplashHash(float3 p)
{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

float FogSplashNoise(float3 p)
{
    float3 cell = floor(p);
    float3 f = p - cell;
    f = f * f * (3.0 - 2.0 * f);
    float4 low = float4(
        FogSplashHash(cell),
        FogSplashHash(cell + float3(1.0, 0.0, 0.0)),
        FogSplashHash(cell + float3(0.0, 1.0, 0.0)),
        FogSplashHash(cell + float3(1.0, 1.0, 0.0)));
    float4 high = float4(
        FogSplashHash(cell + float3(0.0, 0.0, 1.0)),
        FogSplashHash(cell + float3(1.0, 0.0, 1.0)),
        FogSplashHash(cell + float3(0.0, 1.0, 1.0)),
        FogSplashHash(cell + float3(1.0, 1.0, 1.0)));
    float4 mid = lerp(low, high, f.z);
    float2 row = lerp(mid.xz, mid.yw, f.x);
    return lerp(row.x, row.y, f.y);
}

float4 FogSplashState(float2 worldXZ, float2 range)
{
    return SAMPLE_TEXTURE2D_LOD(_WallClimbTex, sampler_WallClimbTex, (worldXZ - _FogWorldMin) / range, 0);
}

float FogSplashDensity(float3 p, float y, float fogHeight, float2 range, float4 state, out float shade)
{
    shade = 0.5;
    float base = fogHeight * 0.5;
    if (y < 0.0 || y > base + _SplashHeight) return 0.0;

    float3 q = float3(p.x - state.b, p.y - _WallClimbTime * 0.9, p.z - state.a) * 1.2;
    float broad = FogSplashNoise(q);
    float side = FogSplashNoise(q * 0.8 + float3(17.3, 5.1, 2.9));
    float3 curl = float3(broad - 0.5, side - 0.5, 0.5 - side);

    float lean = saturate(y / max(base + state.x, 0.05));
    float2 bent = p.xz - (state.ba * 0.3 + curl.xz * 0.75) * lean;
    float4 plume = FogSplashState(bent, range);
    float rise = y / max(base + plume.x, 0.05);
    if (rise > 1.0 || plume.y < 0.01) return 0.0;

    float detail = FogSplashNoise(q * 2.4 + curl * 0.9);
    float puff = broad * 0.55 + detail * 0.45;
    float foot = smoothstep(0.0, 0.25, rise + plume.y * 0.15);
    float shape = sqrt(1.0 - rise) * foot * smoothstep(0.0, 0.7, plume.y);
    float worn = lerp(0.6, 0.26, plume.y);
    shade = saturate((puff - 0.25) * 1.5 + rise * 0.25);
    return saturate((shape * (0.15 + 1.7 * puff) - worn * (0.5 + 0.75 * rise)) * 1.8) * saturate(plume.y * 3.0);
}

#endif
