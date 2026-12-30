Shader "FogSimulation/FlatFogNS"
{
    Properties
    {
        _FogNoiseTex ("Fog Noise", 2D) = "white" {}
        _DensityBuffer ("Density Buffer", 2D) = "white" {}
        [HideInInspector] _FogSrcBlend ("Src Blend", Int) = 5
        [HideInInspector] _FogDstBlend ("Dst Blend", Int) = 10
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "FogSimulate"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment SimFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FogSimulation.hlsl"
            #include "FogZoneField.hlsl"

            TEXTURE2D(_DensityBuffer);
            SAMPLER(sampler_DensityBuffer);
            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            float _Time_Fog, _WindSpeed, _RecoveryRate, _DeltaTime;
            float2 _WindDir, _SimCenterDeltaUV;
            float _PlayerSpeed, _PlayerRadius, _PlayerHeightFactor, _JumpShockwave, _JumpWaveProgress, _JumpWaveMaxRadius;
            float2 _PlayerUV, _JumpOriginUV, _JumpInertiaVel;
            float2 _PlayerGroundUV;
            float _ResetFrame;

            #define MAX_SPLATS 24
            #define MAX_OBSTACLES 24
            int _SplatCount, _ObstacleCount;
            float4 _SplatPos[MAX_SPLATS], _SplatVel[MAX_SPLATS], _ObstaclePos[MAX_OBSTACLES];

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float2 SampleVelWorldLocked(float2 uv)
            {
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) return float2(0, 0);
                float2 v = SAMPLE_TEXTURE2D(_VelocityBuffer, sampler_VelocityBuffer, uv).rg;
                if (!isfinite(v.x) || !isfinite(v.y)) return float2(0, 0);
                return v;
            }

            float4 SampleDensityBicubic(float2 uv)
            {
                if (uv.x < -0.01 || uv.x > 1.01 || uv.y < -0.01 || uv.y > 1.01) return float4(0, 0, 1, 0);
                float texel = 1.0 / 512.0;
                float2 f = frac(uv / texel);
                float2 i = floor(uv / texel);
                float4 wx = CatmullRomWeights(f.x);
                float4 wy = CatmullRomWeights(f.y);
                float4 acc = float4(0, 0, 0, 0);
                for (int oy = -1; oy <= 2; oy++)
                {
                    float4 row = float4(0, 0, 0, 0);
                    for (int ox = -1; ox <= 2; ox++)
                    {
                        float2 uvx = (i + float2(ox, oy)) * texel;
                        float4 v = SAMPLE_TEXTURE2D_LOD(_DensityBuffer, sampler_DensityBuffer, uvx, 0);
                        row += v * (wx.x * (ox == -1) + wx.y * (ox == 0) + wx.z * (ox == 1) + wx.w * (ox == 2));
                    }
                    acc += row * (wy.x * (oy == -1) + wy.y * (oy == 0) + wy.z * (oy == 1) + wy.w * (oy == 2));
                }
                if (!isfinite(acc.x) || !isfinite(acc.y) || !isfinite(acc.z) || !isfinite(acc.w)) return float4(0, 0, 1, 0);
                return saturate(acc);
            }

            float StaticObstacle(float2 uv)
            {
                float m = 0.0;
                for (int i = 0; i < _ObstacleCount; i++)
                {
                    float r = max(_ObstaclePos[i].z, 0.002);
                    m = max(m, _ObstaclePos[i].w * (1.0 - step(r * 1.05, length(uv - _ObstaclePos[i].xy))));
                }
                return m;
            }

            float4 SimFrag(Varyings IN) : SV_Target
            {
                if (_ResetFrame > 0.5) return float4(0.0, 0.0, 1.0, 0.0);

                float2 uv = IN.uv;
                float dt = max(_DeltaTime, 0.001);
                float2 baseUV = uv + _SimCenterDeltaUV;

                float2 vel = SampleVelWorldLocked(uv);
                float4 field = FogSampleField(uv);
                float2 windVel = field.rg * FOG_WIND_TO_UV;
                float2 carry = FogApplyWall(vel + windVel, uv, field.b);
                float2 back = carry * dt;
                if (FogCrossesWall(field.b, FogSampleField(uv - back).b)) back = float2(0.0, 0.0);

                float4 advected = SampleDensityBicubic(baseUV - back);
                float rim = advected.a;
                float density = advected.b;

                for (int si = 0; si < _SplatCount; si++)
                {
                    float4 sp = _SplatPos[si], sv = _SplatVel[si];
                    float r = max(sp.z, 0.002);
                    float grounded = sv.w;
                    float speed = sv.z;
                    float2 fromS = uv - sp.xy;
                    float dist = length(fromS);
                    if (dist > r * 2.2) continue;

                    float moveGate = smoothstep(0.05, 0.4, speed);
                    float speedFactor = saturate(speed * 0.25);
                    float bodyMask = 1.0 - smoothstep(r * 0.3, r * 1.1, dist);
                    float wallRing = smoothstep(r * 0.7, r * 1.15, dist) * (1.0 - smoothstep(r * 1.15, r * 1.6, dist));

                    float clearStrength = sp.w * grounded * (0.5 + 0.5 * moveGate);

                    density = lerp(density, 0.0, saturate(bodyMask * clearStrength * dt * 40.0));
                    rim = saturate(rim + wallRing * clearStrength * (0.6 + 0.8 * speedFactor) * dt * 8.0);

                    float wakeRing = saturate(1.0 - abs(dist - r * 1.1) / (r * 0.5)) * moveGate;
                    rim = saturate(rim + (length(vel) * 1.5 + wakeRing * speedFactor) * dt * 2.5);
                }

                if (_PlayerHeightFactor < 0.5)
                {
                    float2 toPlayer = uv - _PlayerUV;
                    float dist = length(toPlayer);
                    float playerMask = 1.0 - smoothstep(0.0, _PlayerRadius * 2.5, dist);
                    rim = lerp(rim, 0.0, saturate(playerMask * dt * 15.0));
                }

                if (_JumpShockwave > 0.001)
                {
                    float easeOut = 1.0 - (1.0 - _JumpWaveProgress) * (1.0 - _JumpWaveProgress);
                    float maxR = max(_JumpWaveMaxRadius, max(_PlayerRadius * 2.0, 0.02));
                    float waveR = lerp(max(_PlayerRadius, 0.006), maxR, easeOut);
                    float ringThickness = maxR * 0.25;

                    float2 inertiaDir = length(_JumpInertiaVel) > 0.001 ? normalize(_JumpInertiaVel) : float2(0.0, 0.0);
                    float inertiaMag = saturate(length(_JumpInertiaVel) * 8.0);
                    float2 center = _JumpOriginUV + inertiaDir * (waveR * 0.35 * inertiaMag);

                    float2 fp = uv - center;
                    float d = length(fp);
                    if (d < waveR + ringThickness * 2.2)
                    {
                        float innerClear = 1.0 - smoothstep(waveR * 0.55, waveR, d);
                        density = lerp(density, 0.0, saturate(innerClear * max(_JumpShockwave, 0.8) * dt * 28.0));
                        rim = lerp(rim, 0.0, saturate(innerClear * dt * 28.0));

                        float ringDist = (d - waveR) / max(ringThickness, 0.002);
                        float ringMask = exp(-(ringDist * ringDist)) * smoothstep(waveR * 0.4, waveR, d) * smoothstep(0.0, 0.35, _JumpWaveProgress);
                        float rimToAdd = ringMask * _JumpShockwave * dt * 7.0;
                        rim = saturate(rim + rimToAdd * (1.0 - saturate(rim * 1.5)));
                    }
                }

                float idle = 1.0 - smoothstep(0.02, 0.35, _PlayerSpeed);
                density = lerp(density, 1.0, saturate(_RecoveryRate * (1.0 + idle * 1.0) * dt));

                rim *= exp(-3.0 * dt);

                if (field.b < 0.0 && field.b > -6.0)
                {
                    float2 range = max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                    float2 n = FogWallNormal(uv);
                    float2 innerVel = SampleVelWorldLocked(uv - n * FogWallBand() / range);
                    float push = max(dot(innerVel + windVel, n), 0.0);
                    rim = saturate(rim + push * exp(field.b) * 500.0 * dt * (1.0 - rim));
                }

                float ob = StaticObstacle(uv);
                density = lerp(density, 1.0, ob);
                rim = lerp(rim, 0.0, ob);

                return float4(vel.x, vel.y, saturate(density), saturate(rim));
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogComposite"
            ZWrite Off ZTest Always Cull Off
            Blend [_FogSrcBlend] [_FogDstBlend]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CompFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "FogSimulation.hlsl"
            #include "FogZoneField.hlsl"
            #include "FogZoneShapes.hlsl"
            #include "FogRelief.hlsl"
            #include "FogHalfRes.hlsl"

            TEXTURE2D(_DensityBuffer);
            SAMPLER(sampler_DensityBuffer);
            TEXTURE2D(_FogNoiseTex);
            SAMPLER(sampler_FogNoiseTex);
            TEXTURE2D(_FogCurveTex);
            SAMPLER(sampler_FogCurveTex);
            TEXTURE2D(_DensityUpper);
            SAMPLER(sampler_DensityUpper);
            TEXTURE2D(_ZoneMapTex);
            SAMPLER(sampler_ZoneMapTex);
            TEXTURE2D(_ZoneFarTex);
            SAMPLER(sampler_ZoneFarTex);
            TEXTURE2D(_PaintMaskTex);
            SAMPLER(sampler_PaintMaskTex);

            float _UpperLayerStrength, _LayerBlendLow, _LayerBlendHigh;
            float _CurlStrength;
            float4 _FogColor;
            float _FogDensityGlobal, _FogContrast, _FogSoftEdge, _WakeRimStrength, _FogFloor, _FogHeight, _FogHeightFalloff;
            float _Time_Fog, _WindSpeed, _NoiseScale, _NoiseScale2, _NoiseTiling, _NoiseDistortion;
            float2 _WindDir;
            float _UseTerrainFog;
            float2 _WindScroll;
            float4 _ZoneScroll[FOG_MAX_ZONES];
            float _WindowFadeContrast;
            float _FogFarDistance, _FogNearDistance;
            float _FogThreshold;

            float _UseZones, _ZonesMinY, _ZonesMaxY, _ZoneViewDistance;
            float2 _ZoneFarMin, _ZoneFarMax;
            float4 _ZoneBoundsMin[FOG_MAX_ZONES];
            float4 _ZoneBoundsMax[FOG_MAX_ZONES];
            float _UsePaintMask;
            float2 _PaintWorldMin, _PaintWorldMax;
            #define FOG_PAINT_UNSET 0.97
            #define FOG_PAINT_DENSITY_SCALE (255.0 / 80.0)

            int _VolumeSamples;
            float _UseDistanceLOD;
            float _HeightFalloffMode;
            float _ParallaxStrength;
            float _DepthSoftness;
            float _SoftShadowStrength;
            float _PremultiplyAlpha;
            float2 _PlayerUV;
            float _PlayerRadius;
            float _PlayerHeightFactor;
            float _HeightFromDensity;
            float _MaxFogStep;
            int _DebugMode;
            float _IsHalfRes;
            float _UseNoiseTex;

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float InterleavedGradientNoise(float2 pixelPos)
            {
                float3 magic = float3(0.06711056, 0.00583715, 52.9829189);
                return frac(magic.z * frac(dot(pixelPos, magic.xy)));
            }

            float4 SampleZoneMap(float2 worldXZ, float ditherOffset, out int zoneIndex)
            {
                zoneIndex = 0;
                float2 nearUV = (worldXZ - _FogWorldMin) / max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                float2 nearEdge = min(nearUV, 1.0 - nearUV);
                float2 texelShift = float2(ditherOffset, -ditherOffset) * 2.0;
                if (min(nearEdge.x, nearEdge.y) > 0.002)
                {
                    int2 cell = clamp((int2)(nearUV * 512.0 + texelShift), 0, 511);
                    zoneIndex = clamp((int)(LOAD_TEXTURE2D_LOD(_ZoneMapTex, cell, 0).b * 32.0 + 0.5) - 1, 0, FOG_MAX_ZONES - 1);
                    return SAMPLE_TEXTURE2D_LOD(_ZoneMapTex, sampler_ZoneMapTex, nearUV, 0);
                }

                float2 farUV = (worldXZ - _ZoneFarMin) / max(_ZoneFarMax - _ZoneFarMin, float2(0.001, 0.001));
                if (farUV.x <= 0.0 || farUV.x >= 1.0 || farUV.y <= 0.0 || farUV.y >= 1.0) return float4(0.0, 0.0, 0.0, 0.0);
                int2 farCell = clamp((int2)(farUV * 512.0 + texelShift), 0, 511);
                zoneIndex = clamp((int)(LOAD_TEXTURE2D_LOD(_ZoneFarTex, farCell, 0).b * 32.0 + 0.5) - 1, 0, FOG_MAX_ZONES - 1);
                return SAMPLE_TEXTURE2D_LOD(_ZoneFarTex, sampler_ZoneFarTex, farUV, 0);
            }

            float SampleWispy(float2 worldXZ, float2 scroll, bool highDetail)
            {
                float baseScale = _NoiseTiling * 0.025;
                float oct = 1.0 + _NoiseScale * 0.5;

                if (_UseNoiseTex < 0.5)
                {
                    float2 uvF = (worldXZ - scroll * oct) * baseScale;
                    if (!highDetail) return saturate(FBM2(uvF * 0.5) * 0.6 + 0.2);
                    return saturate(FBM2(uvF) * 0.55 + 0.45);
                }

                float2 wq = (worldXZ - scroll * 0.94) * baseScale * 0.5;
                float wx = SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, wq, 0).r - 0.5;
                float wy = SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, wq + 0.37, 0).r - 0.5;
                float2 warp = float2(wx, wy) * _CurlStrength * 0.15;

                float2 uvLarge = (worldXZ - scroll * 1.12) * baseScale + warp;
                float large = SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, uvLarge, 0).r;
                if (!highDetail) return saturate(large * 0.75 + 0.15);

                float2 uvMedium = (worldXZ - scroll) * (baseScale * oct) + warp * 0.8;
                float medium = SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, uvMedium, 0).r;

                float2 uvSmall = (worldXZ - scroll * 0.9) * (baseScale * oct * oct) + warp * 1.2;
                float small = SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, uvSmall, 0).r;

                return saturate(large * 0.10 + medium * 0.60 + small * 0.30);
            }

            float4 CompFrag(Varyings IN) : SV_Target
            {
                bool halfRes = _IsHalfRes > 0.5;
                int2 halfPixel = (int2)floor(IN.uv * _FogHalfSize.xy);
                float2 screenUV = halfRes ? ((float2)(halfPixel * 2) + 0.5) * _FogFullSize.zw : IN.uv;
                float rawDepth = halfRes ? LoadSceneDepth((uint2)(halfPixel * 2)) : SampleSceneDepth(screenUV);
                if (!isfinite(rawDepth)) return float4(0, 0, 0, 0);
                #if defined(UNITY_REVERSED_Z)
                    bool isSky = rawDepth <= 0.0001;
                #else
                    bool isSky = rawDepth >= 0.9999;
                #endif
                bool zoned = _UseZones > 0.5;
                bool relief = _UseRelief > 0.5;
                bool spanned = zoned || relief;
                if (isSky && !spanned) return float4(0, 0, 0, 0);

                float3 worldPos = ComputeWorldSpacePosition(screenUV, rawDepth, UNITY_MATRIX_I_VP);
                float3 rayOrigin = _WorldSpaceCameraPos;
                float3 rayVec = worldPos - rayOrigin;
                float sceneDist = length(rayVec);
                float3 rayDir = rayVec / max(sceneDist, 0.0001);

                if (!spanned && _FogFarDistance > 0.0 && sceneDist > _FogFarDistance)
                    return float4(0, 0, 0, 0);

                float baseFogTop = _FogFloor + max(_FogHeight, 0.05);
                float fogBottom = zoned ? _ZonesMinY : _FogFloor;
                float fogTop = zoned ? _ZonesMaxY : baseFogTop;
                float shellMin = fogBottom;
                float shellMax = fogTop;
                if (relief)
                {
                    fogBottom = min(shellMin + min(_ReliefRange.x, 0.0) - _ReliefTolerance, _FixedZonesY.x);
                    fogTop = max(shellMax + max(_ReliefRange.x + _ReliefRange.y, 0.0), _FixedZonesY.y);
                }
                float terrainY = clamp(worldPos.y, fogBottom, fogTop);
                float terrainWeight = _UseTerrainFog;
                if (zoned)
                {
                    int hitZone;
                    float hitMask = isSky ? 0.0 : saturate(SampleZoneMap(worldPos.xz, 0.0, hitZone).a);
                    float hitHeight = (terrainY - fogBottom) / max(fogTop - fogBottom, 0.05);
                    terrainWeight *= hitMask * (1.0 - smoothstep(0.6, 1.0, hitHeight));
                }
                float yMin = lerp(fogBottom, terrainY, terrainWeight);
                float yMax = fogTop;

                float tSlabMin, tSlabMax;
                if (abs(rayDir.y) > 0.0001)
                {
                    float t0 = (yMin - rayOrigin.y) / rayDir.y;
                    float t1 = (yMax - rayOrigin.y) / rayDir.y;
                    tSlabMin = min(t0, t1);
                    tSlabMax = max(t0, t1);
                }
                else
                {
                    bool inside = (rayOrigin.y >= yMin && rayOrigin.y <= yMax);
                    tSlabMin = inside ? 0.0 : 1.0;
                    tSlabMax = inside ? sceneDist : 0.0;
                }
                float tStart = max(tSlabMin, 0.0);
                float tEnd = min(tSlabMax, sceneDist);
                float pathLen = max(tEnd - tStart, 0.0);
                if (pathLen <= 0.0001) return float4(0, 0, 0, 0);

                float slabSpan = max(yMax - yMin, 0.05);

                float desiredStep = max(_MaxFogStep, 0.15);
                int sampleCount = clamp((int)ceil(pathLen / desiredStep), 4, 16);
                if (_UseDistanceLOD > 0.5)
                {
                    if (sceneDist > 85.0) sampleCount = min(sampleCount, 4);
                    else if (sceneDist > 45.0) sampleCount = min(sampleCount, 8);
                    else if (sceneDist > 18.0) sampleCount = min(sampleCount, 16);
                }

                float spanStart[FOG_RAY_SPANS];
                float spanLength[FOG_RAY_SPANS];
                [unroll]
                for (int si = 0; si < FOG_RAY_SPANS; si++)
                {
                    spanStart[si] = 1e9;
                    spanLength[si] = 1e9;
                }

                if (zoned)
                {
                    float3 safeDir = float3(
                        abs(rayDir.x) < 1e-5 ? 1e-5 : rayDir.x,
                        abs(rayDir.y) < 1e-5 ? 1e-5 : rayDir.y,
                        abs(rayDir.z) < 1e-5 ? 1e-5 : rayDir.z);
                    float3 invDir = 1.0 / safeDir;
                    float rayLimit = min(sceneDist, _ZoneViewDistance);

                    [loop]
                    for (int zi = 0; zi < _ZoneCount; zi++)
                    {
                        float3 bMin = _ZoneBoundsMin[zi].xyz;
                        float3 bMax = _ZoneBoundsMax[zi].xyz;
                        bMin.y = max(bMin.y, yMin);
                        if (bMax.y <= bMin.y) continue;
                        float3 h0 = (bMin - rayOrigin) * invDir;
                        float3 h1 = (bMax - rayOrigin) * invDir;
                        float3 hNear = min(h0, h1);
                        float3 hFar = max(h0, h1);
                        float enter = max(max(hNear.x, hNear.y), max(hNear.z, 0.0));
                        float leave = min(min(hFar.x, hFar.y), min(hFar.z, rayLimit));
                        if (leave - enter <= 0.0001) continue;
                        AddRaySpan(enter, leave, spanStart, spanLength);
                    }

                }
                else if (relief)
                {
                    float farLimit = _FogFarDistance > 0.0 ? _FogFarDistance : 1e6;
                    AddRaySpan(tStart, min(tEnd, farLimit), spanStart, spanLength);
                }

                if (spanned)
                {
                    pathLen = ResolveRaySpans(spanStart, spanLength);
                    if (pathLen <= 0.0001) return float4(0, 0, 0, 0);

                    if (relief)
                    {
                        float4 starts = float4(spanStart[0], spanStart[1], spanStart[2], spanStart[3]);
                        float4 lengths = float4(spanLength[0], spanLength[1], spanLength[2], spanLength[3]);
                        pathLen = ClipSpansToRelief(rayOrigin, rayDir, shellMin, shellMax, starts, lengths);
                        if (pathLen <= 0.0001) return float4(0, 0, 0, 0);
                        spanStart[0] = starts.x;
                        spanStart[1] = starts.y;
                        spanStart[2] = starts.z;
                        spanStart[3] = starts.w;
                        spanLength[0] = lengths.x;
                        spanLength[1] = lengths.y;
                        spanLength[2] = lengths.z;
                        spanLength[3] = lengths.w;
                    }

                    int zoneCap = 32;
                    if (_UseDistanceLOD > 0.5)
                    {
                        if (spanStart[0] > 85.0) zoneCap = 12;
                        else if (spanStart[0] > 45.0) zoneCap = 16;
                        else if (spanStart[0] > 18.0) zoneCap = 24;
                    }
                    sampleCount = clamp((int)ceil(pathLen / desiredStep), 4, zoneCap);
                }
                else
                {
                    pathLen = min(pathLen, (float)sampleCount * desiredStep);
                }
                float stepLen = pathLen / (float)sampleCount;
                bool highDetailNoise = (sampleCount >= 4);

                float jitter = halfRes ? FogOrderedJitter(halfPixel) : InterleavedGradientNoise(IN.posCS.xy);

                float midDist = relief ? spanStart[0] + spanLength[0] * 0.5 : (tStart + tEnd) * 0.5;
                float3 midPos = rayOrigin + rayDir * midDist;
                float groundLevel = relief ? shellMin + FogReliefShift(worldPos.xz) : yMin;
                float2 range = max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                float2 paintRange = max(_PaintWorldMax - _PaintWorldMin, float2(0.001, 0.001));
                float2 lightDirXZ = normalize(_MainLightPosition.xz + float2(0.0001, 0.0001));

                float transmittance = 1.0;
                float3 accumColor = float3(0.0, 0.0, 0.0);

                [loop]
                for (int i = 0; i < sampleCount; i++)
                {
                    float t = tStart + ((float)i + jitter) * stepLen;
                    if (spanned)
                    {
                        float along = ((float)i + jitter) * stepLen;
                        t = -1.0;
                        [unroll]
                        for (int sk = 0; sk < FOG_RAY_SPANS; sk++)
                        {
                            if (t < 0.0 && along <= spanLength[sk]) t = spanStart[sk] + along;
                            along -= spanLength[sk];
                        }
                        if (t < 0.0) break;
                    }
                    if (t >= sceneDist) break;

                    float3 samplePos = rayOrigin + rayDir * t;
                    float2 parallaxXZ = lerp(midPos.xz, samplePos.xz, _ParallaxStrength);

                    float2 fogUV0 = (parallaxXZ - _FogWorldMin) / range;
                    float2 clampedUV0 = saturate(fogUV0);
                    bool insideWindow = (fogUV0.x >= 0.0 && fogUV0.x <= 1.0 && fogUV0.y >= 0.0 && fogUV0.y <= 1.0);

                    float areaMask = 1.0;
                    float columnMask = 1.0;
                    float areaDensityMul = 1.0;
                    float localTop = baseFogTop;
                    float localFloor = relief ? _FogFloor : yMin;
                    float sampleY = samplePos.y;
                    float2 windScroll = _WindScroll;

                    if (zoned)
                    {
                        int zoneIndex;
                        float4 zm = SampleZoneMap(samplePos.xz, jitter - 0.5, zoneIndex);
                        float4 zh = _ZoneHeights[zoneIndex];
                        areaMask = saturate(zm.a);
                        columnMask = zh.w > 0.0 ? step(0.001, areaMask) : areaMask;
                        areaDensityMul = max(zm.r, 0.0) * (1.0 - smoothstep(_ZoneViewDistance * 0.8, _ZoneViewDistance, t));
                        localTop = _FogFloor + zm.g * max(_FogHeight, 0.05);
                        localFloor = max(yMin, zh.x);
                        windScroll = _ZoneScroll[zoneIndex].xy;
                        bool warped = relief && _ZoneBoundsMin[zoneIndex].w > 0.5;
                        if (warped) sampleY -= FogReliefShift(samplePos.xz);
                        if (sampleY < localFloor - (warped ? _ReliefTolerance : 0.0)) continue;
                    }
                    else if (relief)
                    {
                        sampleY -= FogReliefShift(samplePos.xz);
                        if (sampleY < localFloor - _ReliefTolerance) continue;
                        float fadeStart = max(_FogNearDistance, 0.1);
                        if (_FogFarDistance > 0.0)
                            areaDensityMul = 1.0 - saturate((t - fadeStart) / max(_FogFarDistance - fadeStart, 0.1));
                    }

                    if (_UsePaintMask > 0.5)
                    {
                        float2 pUV = (samplePos.xz - _PaintWorldMin) / paintRange;
                        float4 paint = (pUV.x >= 0.0 && pUV.x <= 1.0 && pUV.y >= 0.0 && pUV.y <= 1.0)
                            ? SAMPLE_TEXTURE2D_LOD(_PaintMaskTex, sampler_PaintMaskTex, pUV, 0)
                            : float4(0.0, 0.0, 0.0, 1.0);
                        areaMask *= saturate(paint.r);
                        columnMask *= saturate(paint.r);
                        areaDensityMul *= paint.a > FOG_PAINT_UNSET ? 1.0 : paint.a * FOG_PAINT_DENSITY_SCALE;
                    }

                    if (areaMask <= 0.001) continue;

                    float2 edgeDist = min(fogUV0, 1.0 - fogUV0);
                    float rawFade = min(edgeDist.x, edgeDist.y) / 0.08;
                    float windowFade = saturate(1.0 - exp(-rawFade * max(_WindowFadeContrast, 0.01)));

                    float colDens = 1.0;
                    float solid = 0.0;
                    if (insideWindow)
                    {
                        colDens = SAMPLE_TEXTURE2D_LOD(_DensityBuffer, sampler_DensityBuffer, clampedUV0, 0).b;
                        if (!isfinite(colDens)) colDens = 1.0;
                        colDens = lerp(1.0, colDens, windowFade);
                        solid = saturate(FogSampleField(clampedUV0).a);
                    }
                    if (solid > 0.99) continue;
                    colDens *= columnMask * (1.0 - solid);

                    float localFogHeight = max(localTop - localFloor, 0.05);
                    float colTop = lerp(localTop, localFloor + colDens * localFogHeight, _HeightFromDensity);
                    if (sampleY > colTop) continue;

                    float colSpan = max(colTop - localFloor, 0.05);
                    float heightNorm = saturate((sampleY - localFloor) / colSpan);
                    float heightCurve;
                    if (_HeightFalloffMode < 0.5)
                        heightCurve = exp(-heightNorm * _FogHeightFalloff) * saturate(1.0 - heightNorm * heightNorm);
                    else
                        heightCurve = pow(saturate(sin(heightNorm * 3.14159265)), _FogHeightFalloff);
                    if (heightCurve <= 0.001) continue;

                    float2 fogUV = fogUV0;
                    float2 clampedUV = clampedUV0;

                    float simDensity = 1.0;
                    float simRim = 0.0;
                    if (insideWindow)
                    {
                        float4 sim = SAMPLE_TEXTURE2D_LOD(_DensityBuffer, sampler_DensityBuffer, clampedUV, 0);
                        if (!isfinite(sim.x) || !isfinite(sim.y) || !isfinite(sim.z) || !isfinite(sim.w))
                            sim = float4(0, 0, 1, 0);
                        simDensity = lerp(1.0, sim.b, windowFade);
                        simRim = sim.a * windowFade;

                        float upper = SAMPLE_TEXTURE2D_LOD(_DensityUpper, sampler_DensityUpper, clampedUV, 0).r;
                        upper = lerp(1.0, upper, windowFade);
                        float layerBlend = smoothstep(_LayerBlendLow, _LayerBlendHigh, heightNorm);
                        simDensity = lerp(simDensity, upper, layerBlend * _UpperLayerStrength);

                        float2 toP = fogUV - _PlayerUV;
                        float dP = length(toP);
                        float airborne = 1.0 - saturate(_PlayerHeightFactor);
                        simRim *= 1.0 - airborne * (1.0 - smoothstep(0.0, _PlayerRadius * 2.2, dP));

                        float pMask = (1.0 - smoothstep(0.0, _PlayerRadius * 1.8, dP)) * (1.0 - airborne);
                        float crater = lerp(0.2, 1.0, heightNorm);
                        simDensity = lerp(simDensity, simDensity * crater, pMask * (1.0 - simDensity));
                    }
                    simDensity *= areaMask * (1.0 - solid);
                    simRim *= 1.0 - solid;

                    float wispyNoise = SampleWispy(parallaxXZ, windScroll, highDetailNoise);
                    float boostedDensity = simDensity * (1.0 + simRim * _WakeRimStrength * 0.6);
                    float combined = boostedDensity * lerp(0.455, 1.25, wispyNoise);
                    float shaped = SAMPLE_TEXTURE2D_LOD(_FogCurveTex, sampler_FogCurveTex, float2(saturate(combined), 0.5), 0).r;

                    float groundHit = (worldPos.y <= groundLevel + 0.2) ? 1.0 : 0.0;
                    float contactSoft = lerp(max(_DepthSoftness, 0.01), min(max(_DepthSoftness, 0.01) * 0.3, 0.3), groundHit);
                    float depthFade = saturate((sceneDist - t) / contactSoft);

                    float shadowFactor = 1.0;
                    if (_SoftShadowStrength > 0.001 && highDetailNoise)
                    {
                        float verticalLight = saturate(heightNorm * 2.0);
                        float2 shadowUV = saturate(clampedUV + lightDirXZ * (1.0 / range.x));
                        float shadowD = SAMPLE_TEXTURE2D_LOD(_DensityBuffer, sampler_DensityBuffer, shadowUV, 0).b;
                        float projectedShadow = saturate(0.6 + 0.4 * (1.0 - shadowD));
                        float selfLit = lerp(projectedShadow, verticalLight, 1.0);
                        shadowFactor = lerp(1.0, selfLit, _SoftShadowStrength);
                    }

                    float localDensity = shaped * heightCurve * depthFade * areaMask * areaDensityMul * _FogDensityGlobal * max(_FogContrast, 0.01);

                    float angleFactor = lerp(1.0, pathLen / slabSpan, 0.3);
                    float stepOptical = spanned
                        ? localDensity * 0.75 * stepLen / max(localFogHeight, 0.25)
                        : localDensity * angleFactor / (float)sampleCount;

                    float stepAlpha = 1.0 - exp(-stepOptical);
                    float3 stepColor = _FogColor.rgb *
                        (0.8 + 0.3 * wispyNoise + 0.35 * simRim * simDensity * _WakeRimStrength) * shadowFactor;
                    accumColor += transmittance * stepColor * stepAlpha;
                    transmittance *= (1.0 - stepAlpha);
                    if (transmittance < 0.02) break;
                }

                float rawAlpha = saturate(1.0 - transmittance);
                float alpha = smoothstep(0.0, max(_FogSoftEdge, 0.001), rawAlpha);

                float distFade = 1.0;
                if (!spanned && _FogFarDistance > 0.0)
                {
                    float near = max(_FogNearDistance, 0.1);
                    distFade = 1.0 - saturate((sceneDist - near) / max(_FogFarDistance - near, 0.1));
                }
                alpha *= distFade;

                float3 shadedColor = rawAlpha > 0.0001 ? (accumColor / rawAlpha) : _FogColor.rgb;
                float finalAlpha = saturate(alpha * _FogColor.a);

                float3 outRGB = _PremultiplyAlpha > 0.5 ? (shadedColor * finalAlpha) : shadedColor;
                float4 outCol = float4(outRGB, finalAlpha);

                if (!isfinite(outCol.x) || !isfinite(outCol.y) || !isfinite(outCol.z) || !isfinite(outCol.w))
                    return float4(0, 0, 0, 0);

                if (_DebugMode > 0)
                {
                    if (_DebugMode == 1) return float4(frac(pathLen * 0.25), 0, 0, 1);
                    if (_DebugMode == 2) return float4((float)sampleCount / 16.0, 0, 0, 1);
                    if (_DebugMode == 3) return float4(jitter, jitter, jitter, 1);
                    if (_DebugMode == 4) return float4(rawAlpha, rawAlpha, rawAlpha, 1);
                    if (_DebugMode == 5) return float4(saturate(stepLen * 2.0), 0, 0, 1);
                }
                return outCol;
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogPressure"
            ZWrite Off ZTest Always Cull Off
            Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment JacobiFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FogZoneField.hlsl"

            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            TEXTURE2D(_SourcePressure);
            SAMPLER(sampler_SourcePressure);
            float2 _SimCenterDeltaUV;
            float _InvVelRes;
            float _DivergenceStrength, _PlayerRadius, _ResetFrame;
            float _JumpShockwave, _JumpWaveProgress, _JumpWaveMaxRadius;
            float2 _JumpOriginUV, _JumpInertiaVel;
            #define MAX_OBSTACLES 24
            #define MAX_SPLATS 24
            int _ObstacleCount, _SplatCount;
            float4 _ObstaclePos[MAX_OBSTACLES], _SplatPos[MAX_SPLATS], _SplatVel[MAX_SPLATS];

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float IsObstacle(float2 uv)
            {
                for (int i = 0; i < _ObstacleCount; i++)
                {
                    float2 o = _ObstaclePos[i].xy;
                    float r = max(_ObstaclePos[i].z, 0.002);
                    if (length(uv - o) < r) return 1.0;
                }
                return 0.0;
            }

            bool Blocked(float2 uv, float sd)
            {
                return IsObstacle(uv) > 0.5 || FogCrossesWall(sd, FogSampleField(uv).b);
            }

            float2 SampleVel(float2 uv)
            {
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) return float2(0, 0);
                float2 v = SAMPLE_TEXTURE2D(_VelocityBuffer, sampler_VelocityBuffer, uv).rg;
                if (!isfinite(v.x) || !isfinite(v.y)) return float2(0, 0);
                return v;
            }

            float DivSource(float2 uv)
            {
                float src = 0.0;
                for (int si = 0; si < _SplatCount; si++)
                {
                    float4 sp = _SplatPos[si], sv = _SplatVel[si];
                    float r = max(sp.z, 0.002);
                    float grounded = sv.w, speed = sv.z;
                    float2 fromS = uv - sp.xy;
                    float dist = length(fromS);
                    if (dist > r * 2.2) continue;
                    float moveGate = smoothstep(0.05, 0.4, speed);
                    float bodyMask = 1.0 - smoothstep(r * 0.3, r * 1.1, dist);
                    float clearStrength = sp.w * grounded * moveGate;
                    src += bodyMask * clearStrength;
                }
                if (_JumpShockwave > 0.001)
                {
                    float easeOut = 1.0 - (1.0 - _JumpWaveProgress) * (1.0 - _JumpWaveProgress);
                    float maxR = max(_JumpWaveMaxRadius, max(_PlayerRadius * 2.0, 0.02));
                    float waveR = lerp(max(_PlayerRadius, 0.006), maxR, easeOut);
                    float2 inertiaDir = length(_JumpInertiaVel) > 0.001 ? normalize(_JumpInertiaVel) : float2(0, 0);
                    float inertiaMag = saturate(length(_JumpInertiaVel) * 8.0);
                    float2 center = _JumpOriginUV + inertiaDir * (waveR * 0.35 * inertiaMag);
                    float d = length(uv - center);
                    float innerClear = 1.0 - smoothstep(waveR * 0.55, waveR, d);
                    src += innerClear * max(_JumpShockwave, 0.8);
                }
                return min(src * _DivergenceStrength, 0.5);
            }

            float JacobiFrag(Varyings IN) : SV_Target
            {
                if (_ResetFrame > 0.5) return 0.0;

                float2 uv = IN.uv;
                float dx = _InvVelRes;
                float vR = SampleVel(uv + float2(dx, 0)).x, vL = SampleVel(uv - float2(dx, 0)).x;
                float vU = SampleVel(uv + float2(0, dx)).y, vD = SampleVel(uv - float2(0, dx)).y;
                float div = 0.5 * (vR - vL + vU - vD);

                float2 pUV = uv + _SimCenterDeltaUV;
                float pC = SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, saturate(pUV)).r * 0.985;
                float sd = FogSampleField(uv).b;
                float2 du = float2(dx, 0), dv = float2(0, dx);
                float pR = Blocked(uv + du, sd) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, saturate(pUV + du)).r * 0.985;
                float pL = Blocked(uv - du, sd) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, saturate(pUV - du)).r * 0.985;
                float pU = Blocked(uv + dv, sd) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, saturate(pUV + dv)).r * 0.985;
                float pD = Blocked(uv - dv, sd) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, saturate(pUV - dv)).r * 0.985;

                float src = DivSource(uv);
                float p = (pL + pR + pU + pD - div + src) * 0.25;

                return isfinite(p) ? clamp(p, -10.0, 10.0) : 0.0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogProject"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ProjectFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FogZoneField.hlsl"

            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            TEXTURE2D(_SourcePressure);
            SAMPLER(sampler_SourcePressure);
            float2 _SimCenterDeltaUV;
            float _InvVelRes;
            #define MAX_OBSTACLES 24
            int _ObstacleCount;
            float4 _ObstaclePos[MAX_OBSTACLES];

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float IsObstacle(float2 uv)
            {
                for (int i = 0; i < _ObstacleCount; i++)
                {
                    float2 o = _ObstaclePos[i].xy;
                    float r = max(_ObstaclePos[i].z, 0.002);
                    if (length(uv - o) < r) return 1.0;
                }
                return 0.0;
            }

            bool Blocked(float2 uv, float sd)
            {
                return IsObstacle(uv) > 0.5 || FogCrossesWall(sd, FogSampleField(uv).b);
            }

            float2 ProjectFrag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float dx = _InvVelRes;
                float2 vel = float2(0, 0);
                if (uv.x >= 0.0 && uv.x <= 1.0 && uv.y >= 0.0 && uv.y <= 1.0)
                {
                    vel = SAMPLE_TEXTURE2D(_VelocityBuffer, sampler_VelocityBuffer, uv).rg;
                    if (!isfinite(vel.x) || !isfinite(vel.y)) vel = float2(0, 0);
                }

                float2 pUV = uv;
                float pC = SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, pUV).r;
                float sd = FogSampleField(uv).b;
                float2 du = float2(dx, 0), dv = float2(0, dx);
                float pR = Blocked(uv + du, sd) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, pUV + du).r;
                float pL = Blocked(uv - du, sd) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, pUV - du).r;
                float pU = Blocked(uv + dv, sd) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, pUV + dv).r;
                float pD = Blocked(uv - dv, sd) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, pUV - dv).r;

                float2 gradP = float2(pR - pL, pU - pD) * 0.5;
                vel -= gradP;
                vel = FogApplyWall(vel, uv, sd);
                float vm = length(vel);
                if (vm > 0.6) vel = (vel / vm) * 0.6;
                if (!isfinite(vel.x) || !isfinite(vel.y)) vel = float2(0, 0);
                return vel;
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogVelSimulate"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment VelSimFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FogSimulation.hlsl"
            #include "FogZoneField.hlsl"

            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            float _Time_Fog, _WindSpeed, _NoiseScale, _CurlStrength, _CurlEps, _DeltaTime;
            float2 _WindDir, _SimCenterDeltaUV, _PlayerUV, _JumpOriginUV, _JumpInertiaVel;
            float _PlayerRadius, _JumpShockwave, _JumpWaveProgress, _JumpWaveMaxRadius, _InvVelRes, _VorticityStrength, _ResetFrame, _PlayerSpeed;

            #define MAX_SPLATS 24
            #define MAX_OBSTACLES 24
            int _SplatCount, _ObstacleCount;
            float4 _SplatPos[MAX_SPLATS], _SplatVel[MAX_SPLATS], _ObstaclePos[MAX_OBSTACLES];

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float2 SampleVelWL(float2 uv)
            {
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) return float2(0, 0);
                float2 v = SAMPLE_TEXTURE2D(_VelocityBuffer, sampler_VelocityBuffer, uv).rg;
                if (!isfinite(v.x) || !isfinite(v.y)) return float2(0, 0);
                return v;
            }

            float CurlAt(float2 uv, float eps)
            {
                float2 r = SampleVelWL(uv + float2(eps, 0)), l = SampleVelWL(uv - float2(eps, 0));
                float2 u = SampleVelWL(uv + float2(0, eps)), d = SampleVelWL(uv - float2(0, eps));
                return (r.y - l.y - u.x + d.x) * 0.5 / eps;
            }

            float IsObstacle(float2 uv)
            {
                for (int i = 0; i < _ObstacleCount; i++)
                {
                    float2 o = _ObstaclePos[i].xy;
                    float r = max(_ObstaclePos[i].z, 0.002);
                    if (length(uv - o) < r) return 1.0;
                }
                return 0.0;
            }

            float2 VelSimFrag(Varyings IN) : SV_Target
            {
                if (_ResetFrame > 0.5) return float2(0.0, 0.0);

                float2 uv = IN.uv;
                float dt = max(_DeltaTime, 0.001);
                float2 baseUV = uv + _SimCenterDeltaUV;
                float2 here = SampleVelWL(baseUV);

                float4 field = FogSampleField(uv);
                float2 windVel = field.rg * FOG_WIND_TO_UV;
                float2 vel = SampleVelWL(baseUV - FogApplyWall(here + windVel, uv, field.b) * dt);
                vel *= exp(-2.8 * dt);

                for (int si = 0; si < _SplatCount; si++)
                {
                    float4 sp = _SplatPos[si], sv = _SplatVel[si];
                    float r = max(sp.z, 0.002);
                    float grounded = sv.w;
                    float speed = sv.z;
                    float2 fromS = uv - sp.xy;
                    float dist = length(fromS);
                    if (dist > r * 2.2) continue;

                    float2 outDir = dist > 0.0001 ? (fromS / dist) : float2(1, 0);
                    float moveGate = smoothstep(0.05, 0.4, speed);
                    float speedFactor = saturate(speed * 0.25);
                    float bodyMask = 1.0 - smoothstep(r * 0.3, r * 1.1, dist);
                    float trailStrength = sp.w * grounded * moveGate;

                    vel += outDir * bodyMask * speedFactor * 0.14 * trailStrength * dt * 3.5;
                    vel += sv.xy * bodyMask * 0.22 * trailStrength * dt * 4.0;
                    float2 tangent = float2(-outDir.y, outDir.x);
                    float sideSign = sign(dot(tangent, sv.xy));
                    vel += tangent * bodyMask * speedFactor * sideSign * 0.18 * trailStrength * dt * 4.0;
                }

                if (_JumpShockwave > 0.001)
                {
                    float easeOut = 1.0 - (1.0 - _JumpWaveProgress) * (1.0 - _JumpWaveProgress);
                    float maxR = max(_JumpWaveMaxRadius, max(_PlayerRadius * 2.0, 0.02));
                    float waveR = lerp(max(_PlayerRadius, 0.006), maxR, easeOut);
                    float ringThickness = maxR * 0.25;
                    float2 inertiaDir = length(_JumpInertiaVel) > 0.001 ? normalize(_JumpInertiaVel) : float2(0, 0);
                    float inertiaMag = saturate(length(_JumpInertiaVel) * 8.0);
                    float2 center = _JumpOriginUV + inertiaDir * (waveR * 0.35 * inertiaMag);
                    float2 fp = uv - center;
                    float d = length(fp);
                    if (d < waveR + ringThickness * 2.2)
                    {
                        float2 od = d > 0.0001 ? (fp / d) : float2(1, 0);
                        float ringDist = (d - waveR) / max(ringThickness, 0.002);
                        float ringMask = exp(-(ringDist * ringDist));
                        vel += od * ringMask * _JumpShockwave * 0.65 * dt * 10.0;
                        vel += _JumpInertiaVel * ringMask * _JumpShockwave * dt * 6.0;
                    }
                }

                float ob = IsObstacle(uv);
                vel = lerp(vel, float2(0, 0), ob);

                float epsV = max(_InvVelRes * 2.0, 0.004);
                float w0 = CurlAt(baseUV, epsV);
                float wR = CurlAt(baseUV + float2(epsV, 0), epsV), wL = CurlAt(baseUV - float2(epsV, 0), epsV);
                float wU = CurlAt(baseUV + float2(0, epsV), epsV), wD = CurlAt(baseUV - float2(0, epsV), epsV);
                float2 gradAbsW = float2(abs(wR) - abs(wL), abs(wU) - abs(wD));
                float gLen = length(gradAbsW);
                float2 N = gLen > 1e-5 ? gradAbsW / gLen : float2(0, 0);
                float2 vortForce = float2(N.y, -N.x) * w0;
                float vfLen = length(vortForce);
                if (vfLen > 1.0) vortForce /= vfLen;

                float idle = 1.0 - smoothstep(0.02, 0.35, _PlayerSpeed);
                float act = lerp(1.0, 0.08, idle);
                if (_JumpShockwave > 0.001) act = 1.0;

                float2 toPlayer = uv - _PlayerUV;
                float distToPlayer = length(toPlayer);
                float vortFalloff = exp(-distToPlayer * 6.0);

                float obGate = 1.0;
                for (int oi = 0; oi < _ObstacleCount; oi++)
                {
                    float2 o = _ObstaclePos[oi].xy;
                    float r = max(_ObstaclePos[oi].z, 0.002);
                    float d = length(uv - o);
                    obGate = min(obGate, smoothstep(r * 0.8, r * 1.6, d));
                }
                vel += _VorticityStrength * vortForce * dt * act * vortFalloff * obGate;

                vel = FogApplyWall(vel, uv, field.b);
                float vm = length(vel);
                if (vm > 0.6) vel = (vel / vm) * 0.6;
                return vel;
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogUpscale"
            ZWrite Off ZTest Always Cull Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment UpscaleFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "FogHalfRes.hlsl"

            TEXTURE2D(_FogHalfTex);

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float4 UpscaleFrag(Varyings IN) : SV_Target
            {
                int2 pixel = (int2)floor(IN.uv * _FogFullSize.xy);
                int2 base = pixel >> 1;
                int2 lastTexel = (int2)_FogHalfSize.xy - 1;
                float2 f = (float2)(pixel & 1) * 0.5;
                float center = FogLoadDepth(pixel);
                float2 gradient = FogDepthGradient(pixel, 1, center);

                float4 sum = float4(0.0, 0.0, 0.0, 0.0);
                float weightSum = 0.0;
                [unroll]
                for (int i = 0; i < 4; i++)
                {
                    int2 corner = int2(i & 1, i >> 1);
                    int2 texel = min(base + corner, lastTexel);
                    float2 bilinear = lerp(1.0 - f, f, (float2)corner);
                    float depth = FogLoadDepth(texel * 2);
                    float predicted = center + dot(gradient, (float2)(texel * 2 - pixel));
                    float w = (bilinear.x * bilinear.y + 0.01) * FogDepthWeight(depth, predicted, center) + 1e-6;
                    sum += LOAD_TEXTURE2D_LOD(_FogHalfTex, texel, 0) * w;
                    weightSum += w;
                }
                return sum / weightSum;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DualLayerAdvection"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DualLayerFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FogSimulation.hlsl"
            #include "FogZoneField.hlsl"

            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            TEXTURE2D(_DensityUpper);
            SAMPLER(sampler_DensityUpper);
            float _WindSpeed, _RecoveryRate, _DeltaTime, _ResetFrame;
            float2 _WindDir, _SimCenterDeltaUV;
            float _UpperLayerShear, _UpperRecoveryMul;
            float _PlayerSpeed, _PlayerRadius, _PlayerHeightFactor;
            float _JumpShockwave, _JumpWaveProgress, _JumpWaveMaxRadius;
            float2 _PlayerUV, _JumpOriginUV, _JumpInertiaVel;

            #define MAX_SPLATS 24
            #define MAX_OBSTACLES 24
            int _SplatCount, _ObstacleCount;
            float4 _SplatPos[MAX_SPLATS], _SplatVel[MAX_SPLATS], _ObstaclePos[MAX_OBSTACLES];

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float SampleUpperBicubic(float2 uv)
            {
                if (uv.x < -0.01 || uv.x > 1.01 || uv.y < -0.01 || uv.y > 1.01) return 1.0;
                float texel = 1.0 / 256.0;
                float2 f = frac(uv / texel);
                float2 i = floor(uv / texel);
                float4 wx = CatmullRomWeights(f.x);
                float4 wy = CatmullRomWeights(f.y);
                float acc = 0.0;
                for (int oy = -1; oy <= 2; oy++)
                {
                    float row = 0.0;
                    for (int ox = -1; ox <= 2; ox++)
                    {
                        float2 uvx = (i + float2(ox, oy)) * texel;
                        float v = SAMPLE_TEXTURE2D_LOD(_DensityUpper, sampler_DensityUpper, uvx, 0).r;
                        row += v * (wx.x * (ox == -1) + wx.y * (ox == 0) + wx.z * (ox == 1) + wx.w * (ox == 2));
                    }
                    acc += row * (wy.x * (oy == -1) + wy.y * (oy == 0) + wy.z * (oy == 1) + wy.w * (oy == 2));
                }
                return isfinite(acc) ? saturate(acc) : 1.0;
            }

            float2 SampleVelWL6(float2 uv)
            {
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) return float2(0, 0);
                float2 v = SAMPLE_TEXTURE2D(_VelocityBuffer, sampler_VelocityBuffer, uv).rg;
                return (isfinite(v.x) && isfinite(v.y)) ? v : float2(0, 0);
            }

            float StaticObstacle(float2 uv)
            {
                float m = 0.0;
                for (int i = 0; i < _ObstacleCount; i++)
                {
                    float r = max(_ObstaclePos[i].z, 0.002);
                    m = max(m, _ObstaclePos[i].w * (1.0 - step(r * 1.05, length(uv - _ObstaclePos[i].xy))));
                }
                return m;
            }

            float DualLayerFrag(Varyings IN) : SV_Target
            {
                if (_ResetFrame > 0.5) return 1.0;

                float2 uv = IN.uv;
                float dt = max(_DeltaTime, 0.001);
                float2 baseUV = uv + _SimCenterDeltaUV;

                float2 vel = SampleVelWL6(uv);
                float4 field = FogSampleField(uv);
                float2 velUp = FogApplyWall((vel + field.rg * FOG_WIND_TO_UV) * _UpperLayerShear, uv, field.b);
                float2 back = velUp * dt;
                if (FogCrossesWall(field.b, FogSampleField(uv - back).b)) back = float2(0.0, 0.0);

                float density = SampleUpperBicubic(baseUV - back);

                for (int si = 0; si < _SplatCount; si++)
                {
                    float4 sp = _SplatPos[si], sv = _SplatVel[si];
                    float r = max(sp.z, 0.002);
                    float grounded = sv.w;
                    float speed = sv.z;
                    float2 fromS = uv - sp.xy;
                    float dist = length(fromS);
                    if (dist > r * 2.2) continue;
                    float moveGate = smoothstep(0.05, 0.4, speed);
                    float bodyMask = 1.0 - smoothstep(r * 0.3, r * 1.1, dist);
                    float clearStrength = sp.w * grounded * (0.5 + 0.5 * moveGate);
                    density = lerp(density, 0.0, saturate(bodyMask * clearStrength * dt * 40.0));
                }

                if (_JumpShockwave > 0.001)
                {
                    float easeOut = 1.0 - (1.0 - _JumpWaveProgress) * (1.0 - _JumpWaveProgress);
                    float maxR = max(_JumpWaveMaxRadius, max(_PlayerRadius * 2.0, 0.02));
                    float waveR = lerp(max(_PlayerRadius, 0.006), maxR, easeOut);
                    float ringThickness = maxR * 0.25;
                    float2 inertiaDir = length(_JumpInertiaVel) > 0.001 ? normalize(_JumpInertiaVel) : float2(0, 0);
                    float inertiaMag = saturate(length(_JumpInertiaVel) * 8.0);
                    float2 center = _JumpOriginUV + inertiaDir * (waveR * 0.35 * inertiaMag);
                    float d = length(uv - center);
                    if (d < waveR + ringThickness * 2.2)
                    {
                        float innerClear = 1.0 - smoothstep(waveR * 0.55, waveR, d);
                        density = lerp(density, 0.0, saturate(innerClear * max(_JumpShockwave, 0.8) * dt * 28.0));
                    }
                }

                float idle = 1.0 - smoothstep(0.02, 0.35, _PlayerSpeed);
                density = lerp(density, 1.0, saturate(_RecoveryRate * _UpperRecoveryMul * (1.0 + idle * 3.0) * dt));
                density = lerp(density, 1.0, StaticObstacle(uv));
                return saturate(density);
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogZoneBake"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ZoneBakeFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #include "FogZoneShapes.hlsl"

            float _FogFloor;
            float _FogHeight;
            float2 _BakeWorldMin, _BakeWorldMax;

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float4 ZoneBakeFrag(Varyings IN) : SV_Target
            {
                float2 worldXZ = lerp(_BakeWorldMin, _BakeWorldMax, IN.uv);
                float invHeight = 1.0 / max(_FogHeight, 0.05);
                float mask = 0.0;
                float weightSum = 0.0;
                float2 blended = float2(0.0, 0.0);
                float2 nearest = float2(0.0, 0.0);
                float nearestDist = 1e10;
                float nearestId = 0.0;

                for (int i = 0; i < _ZoneCount; i++)
                {
                    float sd = FogZoneDistance(i, worldXZ);
                    float m = FogZoneMask(i, sd);
                    float2 props = float2(_ZoneHeights[i].z, (_ZoneHeights[i].y - _FogFloor) * invHeight);

                    mask = max(mask, m);
                    blended += props * m;
                    weightSum += m;
                    if (sd < nearestDist)
                    {
                        nearestDist = sd;
                        nearest = props;
                        nearestId = ((float)i + 1.0) / 32.0;
                    }
                }

                float2 result = weightSum > 0.001 ? blended / weightSum : nearest;
                return float4(result, nearestId, mask);
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogZoneFieldBake"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ZoneFieldFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #include "FogZoneShapes.hlsl"

            #define MAX_OBSTACLES 24
            int _ObstacleCount;
            float4 _ObstaclePos[MAX_OBSTACLES];
            float2 _WindDir;
            float _WindSpeed;
            float2 _BakeWorldMin, _BakeWorldMax;

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float4 ZoneFieldFrag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float2 worldXZ = lerp(_BakeWorldMin, _BakeWorldMax, uv);
                float2 wind = float2(0.0, 0.0);
                float weightSum = 0.0;
                float wall = 100.0;

                for (int i = 0; i < _ZoneCount; i++)
                {
                    float sd = FogZoneDistance(i, worldXZ);
                    float w = 1.0 / (1.0 + exp(clamp(sd * 2.0, -20.0, 20.0)));
                    wind += _ZoneWind[i].xy * _ZoneWind[i].z * w;
                    weightSum += w;
                    if (_ZoneHeights[i].w > 0.0) wall = min(wall, sd);
                }
                wind = _ZoneCount > 0 ? wind / max(weightSum, 1e-10) : _WindDir * _WindSpeed;

                float solid = 0.0;
                for (int oi = 0; oi < _ObstacleCount; oi++)
                {
                    float r = max(_ObstaclePos[oi].z, 0.002);
                    solid = max(solid, 1.0 - smoothstep(r * 0.85, r * 1.05, length(uv - _ObstaclePos[oi].xy)));
                }
                return float4(wind, clamp(wall, -100.0, 100.0), solid);
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogPaintSmooth"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment PaintSmoothFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_PaintMaskTex);
            SAMPLER(sampler_PaintMaskTex);
            float4 _PaintTexelSize;
            float _PaintSmoothRadius;

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float4 PaintSmoothFrag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float2 t = _PaintTexelSize.xy;
                float sigma = max(_PaintSmoothRadius, 0.5);
                float invTwoSigmaSq = 1.0 / (2.0 * sigma * sigma);

                float4 sum = float4(0.0, 0.0, 0.0, 0.0);
                float wSum = 0.0;

                for (int oy = -2; oy <= 2; oy++)
                {
                    for (int ox = -2; ox <= 2; ox++)
                    {
                        float d2 = (float)(ox * ox + oy * oy);
                        float w = exp(-d2 * invTwoSigmaSq);
                        float4 s = SAMPLE_TEXTURE2D_LOD(_PaintMaskTex, sampler_PaintMaskTex, saturate(uv + float2(ox, oy) * t * sigma), 0);
                        sum += s * w;
                        wSum += w;
                    }
                }
                return saturate(sum / max(wSum, 0.0001));
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogHalfResFilter"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment HalfResFilterFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "FogHalfRes.hlsl"

            TEXTURE2D(_FogHalfTex);

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float4 HalfResFilterFrag(Varyings IN) : SV_Target
            {
                int2 texel = (int2)floor(IN.uv * _FogHalfSize.xy);
                int2 lastTexel = (int2)_FogHalfSize.xy - 1;
                float center = FogLoadDepth(texel * 2);
                float2 gradient = FogDepthGradient(texel * 2, 2, center) * 2.0;

                float4 sum = float4(0.0, 0.0, 0.0, 0.0);
                float weightSum = 0.0;
                [loop]
                for (uint i = 0; i < 25; i++)
                {
                    int2 offset = int2(i % 5, i / 5) - 2;
                    int2 tap = clamp(texel + offset, int2(0, 0), lastTexel);
                    float depth = FogLoadDepth(tap * 2);
                    float predicted = center + dot(gradient, (float2)(tap - texel));
                    float w = (abs(offset.x) == 2 ? 0.5 : 1.0) * (abs(offset.y) == 2 ? 0.5 : 1.0);
                    w *= FogDepthWeight(depth, predicted, center);
                    sum += LOAD_TEXTURE2D_LOD(_FogHalfTex, tap, 0) * w;
                    weightSum += w;
                }
                return sum / max(weightSum, 1e-5);
            }
            ENDHLSL
        }
    }
}
