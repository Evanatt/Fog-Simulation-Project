#ifndef FOG_RELIEF_HLSL
#define FOG_RELIEF_HLSL

#define FOG_RAY_SPANS 4
#define FOG_RELIEF_STEPS 80

TEXTURE2D(_ReliefTex);
SAMPLER(sampler_ReliefTex);
float _UseRelief, _ReliefTolerance;
float4 _ReliefRect, _ReliefRange, _FixedZonesY;

float FogReliefShift(float2 worldXZ)
{
    float2 uv = (worldXZ - _ReliefRect.xy) * _ReliefRect.zw;
    float2 relief = SAMPLE_TEXTURE2D_LOD(_ReliefTex, sampler_ReliefTex, uv, 0).rg;
    return relief.g > 0.5 ? _ReliefRange.x + relief.r * _ReliefRange.y : 0.0;
}

float FogReliefGap(float3 p, float shellMin, float shellMax)
{
    float y = p.y - FogReliefShift(p.xz);
    float warped = max(y - shellMax, shellMin - _ReliefTolerance - y);
    float fixedZones = max(p.y - _FixedZonesY.y, _FixedZonesY.x - p.y);
    return min(warped, fixedZones);
}

float FogReliefCrossing(float3 origin, float3 dir, float shellMin, float shellMax, float ta, float ga, float tb, float gb)
{
    float tm = lerp(ta, tb, saturate(ga / (ga - gb)));
    float gm = FogReliefGap(origin + dir * tm, shellMin, shellMax);
    bool sameSide = (gm > 0.0) == (ga > 0.0);
    float t0 = sameSide ? tm : ta;
    float g0 = sameSide ? gm : ga;
    float t1 = sameSide ? tb : tm;
    float g1 = sameSide ? gb : gm;
    float span = g0 - g1;
    return abs(span) > 1e-6 ? lerp(t0, t1, saturate(g0 / span)) : tm;
}

void AddRaySpan(float enter, float leave, inout float spanStart[FOG_RAY_SPANS], inout float spanEnd[FOG_RAY_SPANS])
{
    [unroll]
    for (int k = 0; k < FOG_RAY_SPANS; k++)
    {
        if (enter <= spanEnd[k] && leave >= spanStart[k])
        {
            spanStart[k] = min(spanStart[k], enter);
            spanEnd[k] = max(spanEnd[k], leave);
            enter = 1e9;
            leave = -1e9;
        }
        else if (enter < spanStart[k])
        {
            float s = spanStart[k];
            float e = spanEnd[k];
            spanStart[k] = enter;
            spanEnd[k] = leave;
            enter = s;
            leave = e;
        }
    }
}

float ResolveRaySpans(inout float spanStart[FOG_RAY_SPANS], inout float spanEnd[FOG_RAY_SPANS])
{
    float covered = 0.0;
    float total = 0.0;
    [unroll]
    for (int k = 0; k < FOG_RAY_SPANS; k++)
    {
        float from = max(spanStart[k], covered);
        float to = spanEnd[k];
        float len = spanStart[k] < 1e8 ? max(to - from, 0.0) : 0.0;
        spanStart[k] = from;
        spanEnd[k] = len;
        covered = len > 0.0 ? to : covered;
        total += len;
    }
    return total;
}

float FogSpanValue(float4 values, int index)
{
    return dot(values, (float4)(int4(0, 1, 2, 3) == index));
}

void StoreReliefSpan(float enter, float leave, inout int count, inout float4 outStart, inout float4 outLength)
{
    bool4 slot = int4(0, 1, 2, 3) == count;
    outStart = slot ? enter.xxxx : outStart;
    outLength = slot ? max(leave - enter, 0.0).xxxx : outLength;
    count++;
}

float ClipSpansToRelief(float3 origin, float3 dir, float shellMin, float shellMax, inout float4 spanStart, inout float4 spanLength)
{
    float4 outStart = float4(1e9, 1e9, 1e9, 1e9);
    float4 outLength = float4(0.0, 0.0, 0.0, 0.0);
    float slopeScale = 1.0 / (abs(dir.y) + length(dir.xz));
    int count = 0;
    int span = 0;
    float t = spanStart.x;
    float limit = spanStart.x + spanLength.x;
    float gap = FogReliefGap(origin + dir * t, shellMin, shellMax);
    float enter = t;

    [loop]
    for (int i = 0; i < FOG_RELIEF_STEPS; i++)
    {
        bool finished = t >= limit - 1e-4;
        if (finished)
        {
            if (gap <= 0.0) StoreReliefSpan(enter, limit, count, outStart, outLength);
            gap = 1.0;
            span++;
            if (span >= FOG_RAY_SPANS) break;
            t = FogSpanValue(spanStart, span);
            limit = t + FogSpanValue(spanLength, span);
            enter = t;
        }

        float next = finished ? t : min(t + max(abs(gap) * slopeScale, 0.3 + t * 0.03), limit);
        float nextGap = FogReliefGap(origin + dir * next, shellMin, shellMax);
        if (!finished && (nextGap <= 0.0) != (gap <= 0.0))
        {
            float crossing = FogReliefCrossing(origin, dir, shellMin, shellMax, t, gap, next, nextGap);
            if (gap <= 0.0) StoreReliefSpan(enter, crossing, count, outStart, outLength);
            else enter = crossing;
        }
        t = next;
        gap = nextGap;
    }

    if (gap <= 0.0 && span < FOG_RAY_SPANS) StoreReliefSpan(enter, limit, count, outStart, outLength);

    spanStart = outStart;
    spanLength = outLength;
    return dot(outLength, float4(1.0, 1.0, 1.0, 1.0));
}

#endif
