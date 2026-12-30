#ifndef FOG_FORCES_HLSL
#define FOG_FORCES_HLSL

#define FOG_MAX_FORCES 16
#define FOG_FORCE_VORTEX 2.0
#define FOG_FORCE_EMITTER 3.0
#define FOG_FORCE_ATTRACTOR 4.0
#define FOG_FORCE_JET 5.0

int _ForceCount;
float4 _ForcePos[FOG_MAX_FORCES];
float4 _ForceShape[FOG_MAX_FORCES];
float4 _ForcePower[FOG_MAX_FORCES];

float FogVortexArm(float2 offset, float dist, float radius, float phase, float turn, float arms)
{
    float angle = atan2(offset.y, offset.x) * (turn < 0.0 ? -1.0 : 1.0);
    float wave = cos((angle - phase + log(max(dist / radius, 0.05)) * 2.2) * arms);
    float ring = smoothstep(0.12, 0.35, dist / radius) * (1.0 - smoothstep(0.6, 0.95, dist / radius));
    return smoothstep(-0.2, 0.9, wave) * ring;
}

float FogForceEnvelope(float dist, float radius, float falloff)
{
    return pow(saturate(1.0 - dist / radius), falloff);
}

float FogForceCore(float dist, float radius)
{
    return smoothstep(0.0, radius * 0.3, dist);
}

float2 FogForceRadial(float2 uv, float2 range)
{
    float2 sum = float2(0.0, 0.0);
    for (int i = 0; i < _ForceCount; i++)
    {
        float radius = _ForcePos[i].z;
        float2 offset = (uv - _ForcePos[i].xy) * range;
        float dist = length(offset);
        if (_ForcePos[i].w > FOG_FORCE_JET - 0.5 || dist >= radius || dist < 0.001) continue;
        sum += offset / dist * _ForcePower[i].y * FogForceCore(dist, radius) * FogForceEnvelope(dist, radius, _ForceShape[i].z);
    }
    return sum / range;
}

float FogForceSource(float2 uv, float2 range, float cell)
{
    if (_ForceCount < 1) return 0.0;
    float2 du = float2(cell, 0.0);
    float2 dv = float2(0.0, cell);
    return 0.5 * (FogForceRadial(uv + du, range).x - FogForceRadial(uv - du, range).x
        + FogForceRadial(uv + dv, range).y - FogForceRadial(uv - dv, range).y);
}

float FogJetMask(float2 offset, float4 shape, float width, out float along)
{
    along = dot(offset, shape.xy) / max(shape.w, 0.01);
    float side = abs(dot(offset, float2(-shape.y, shape.x)));
    float spread = width * (0.6 + 0.9 * saturate(along));
    return smoothstep(-0.05, 0.03, along) * pow(saturate(1.0 - along), shape.z) * exp(-side * side / (spread * spread));
}

float2 FogApplyForces(float2 vel, float2 uv, float2 range, float dt)
{
    for (int i = 0; i < _ForceCount; i++)
    {
        float radius = _ForcePos[i].z;
        float4 shape = _ForceShape[i];
        float4 power = _ForcePower[i];
        float2 offset = (uv - _ForcePos[i].xy) * range;
        float dist = length(offset);

        if (_ForcePos[i].w > FOG_FORCE_JET - 0.5)
        {
            float along;
            float mask = FogJetMask(offset, shape, radius, along);
            vel = lerp(vel, shape.xy * power.x / range, mask * (1.0 - exp(-dt * 10.0)));
            continue;
        }

        if (dist >= radius || dist < 0.001) continue;
        float2 away = offset / dist;
        float envelope = FogForceEnvelope(dist, radius, shape.z);
        float2 flow = (float2(-away.y, away.x) * power.x + away * power.y) * FogForceCore(dist, radius) * envelope;
        vel = lerp(vel, flow / range, saturate(envelope * 2.0) * (1.0 - exp(-dt * 8.0)));
    }
    return vel;
}

float2 FogForceLift(float2 worldXZ, float2 fogMin, float2 range, out float region)
{
    float height = 0.0;
    float amount = 0.0;
    region = 0.0;
    for (int i = 0; i < _ForceCount; i++)
    {
        float lift = _ForceShape[i].y;
        if (_ForcePos[i].w > FOG_FORCE_JET - 0.5 || lift < 0.01) continue;
        float radius = _ForcePos[i].z;
        float2 offset = worldXZ - (fogMin + _ForcePos[i].xy * range);
        float dist = length(offset);
        region = max(region, 1.0 - smoothstep(radius * 1.3 + 0.5, radius * 2.0 + 2.0, dist));
        if (dist >= radius) continue;

        float mask;
        if (_ForcePos[i].w < FOG_FORCE_VORTEX + 0.5)
        {
            float arms = floor(_ForcePower[i].w);
            float arm = FogVortexArm(offset, dist, radius, _ForceShape[i].x, _ForcePower[i].x, max(arms, 1.0));
            float ring = smoothstep(0.1, 0.32, dist / radius) * (1.0 - smoothstep(0.32, 0.85, dist / radius));
            mask = ring * (1.0 - arm * frac(_ForcePower[i].w));
        }
        else
        {
            mask = FogForceEnvelope(dist, radius, _ForceShape[i].z) * saturate(_ForcePower[i].w);
        }
        height = max(height, lift * pow(max(mask, 0.0), 0.7));
        amount = max(amount, smoothstep(0.0, 0.7, mask));
    }
    return float2(height, amount);
}

float2 FogApplyForceDensity(float2 state, float2 uv, float2 range, float dt)
{
    for (int i = 0; i < _ForceCount; i++)
    {
        float radius = _ForcePos[i].z;
        float4 shape = _ForceShape[i];
        float4 power = _ForcePower[i];
        float2 offset = (uv - _ForcePos[i].xy) * range;
        float dist = length(offset);

        if (_ForcePos[i].w > FOG_FORCE_JET - 0.5)
        {
            float along;
            float mask = FogJetMask(offset, shape, radius * 0.7, along);
            state *= exp(-mask * power.z * dt * 6.0);
            continue;
        }

        if (dist >= radius) continue;
        float inner = 1.0 - smoothstep(shape.w * 0.45, shape.w, dist / radius);
        state *= exp(-inner * power.z * dt * float2(10.0, 12.0));
        if (_ForcePos[i].w < FOG_FORCE_VORTEX + 0.5)
        {
            float arms = floor(power.w);
            if (arms < 0.5) continue;
            float arm = FogVortexArm(offset, dist, radius, shape.x, power.x, arms);
            float hold = (1.0 - smoothstep(0.6, 0.95, dist / radius)) * smoothstep(0.12, 0.35, dist / radius);
            state = lerp(state, float2(1.0 - arm, (1.0 - arm) * 0.6), frac(power.w) * hold * (1.0 - exp(-dt * 3.0)));
            continue;
        }
        float fill = 1.0 - exp(-FogForceEnvelope(dist, radius, shape.z) * power.w * dt * 5.0);
        state = lerp(state, float2(1.0, 1.0), fill);
    }
    return state;
}

#endif
