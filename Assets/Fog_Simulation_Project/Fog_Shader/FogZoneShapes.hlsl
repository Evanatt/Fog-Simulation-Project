#ifndef FOG_ZONE_SHAPES_HLSL
#define FOG_ZONE_SHAPES_HLSL

#define FOG_MAX_ZONES 32
#define FOG_MAX_SEGMENTS 256

int _ZoneCount;
float4 _ZoneShape[FOG_MAX_ZONES];
float4 _ZoneExtent[FOG_MAX_ZONES];
float4 _ZoneHeights[FOG_MAX_ZONES];
float4 _ZoneWind[FOG_MAX_ZONES];
float4 _ZoneSegments[FOG_MAX_SEGMENTS];

float FogSdCylinder(float2 p, float radius)
{
    return length(p) - radius;
}

float FogSdBox(float2 p, float2 halfSize)
{
    float2 q = abs(p) - halfSize;
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0);
}

float FogSdPolygon(float2 p, int first, int count)
{
    float d = 1e10;
    float s = 1.0;
    for (int i = 0; i < count; i++)
    {
        float4 seg = _ZoneSegments[first + i];
        float2 a = seg.xy;
        float2 b = seg.zw;
        float2 e = b - a;
        float2 w = p - a;
        float2 q = w - e * saturate(dot(w, e) / max(dot(e, e), 1e-6));
        d = min(d, dot(q, q));
        bool c0 = p.y >= a.y;
        bool c1 = p.y < b.y;
        bool c2 = e.x * w.y > e.y * w.x;
        if ((c0 && c1 && c2) || (!c0 && !c1 && !c2)) s = -s;
    }
    return s * sqrt(d);
}

float FogZoneDistance(int i, float2 worldXZ)
{
    float4 shape = _ZoneShape[i];
    float4 extent = _ZoneExtent[i];
    float2 d = worldXZ - shape.xy;
    float2 p = float2(d.x * shape.z - d.y * shape.w, d.x * shape.w + d.y * shape.z);

    if (extent.z < 0.5) return FogSdCylinder(p, extent.x);
    if (extent.z < 2.5) return FogSdBox(p, extent.xy);
    return FogSdPolygon(p, (int)(extent.x + 0.5), (int)(extent.y + 0.5));
}

float FogZoneMask(int i, float sd)
{
    float wall = _ZoneHeights[i].w;
    if (wall > 0.0)
    {
        float x = 1.0 - saturate(-sd / wall);
        return 1.0 - x * x * x;
    }
    return 1.0 - smoothstep(-max(_ZoneExtent[i].w, 0.02), 0.0, sd);
}

#endif
