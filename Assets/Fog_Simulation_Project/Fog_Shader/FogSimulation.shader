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
            #include "FogForces.hlsl"
            #include "FogWalls.hlsl"

            TEXTURE2D(_WallClimbTex);
            SAMPLER(sampler_WallClimbTex);
            float _SplashHeight;

            TEXTURE2D(_DensityBuffer);
            SAMPLER(sampler_DensityBuffer);
            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            float _RecoveryRate, _DeltaTime;
            float2 _SimCenterDeltaUV;
            float _PlayerSpeed, _PlayerRadius, _PlayerHeightFactor, _JumpShockwave, _JumpWaveProgress, _JumpWaveMaxRadius;
            float2 _PlayerUV, _JumpOriginUV, _JumpInertiaVel;
            float _ResetFrame, _WallPileUp;
            float4 _DensityTexel;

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
                return v;
            }

            float4 SampleDensityBicubic(float2 uv)
            {
                if (min(uv.x, uv.y) < 0.0 || max(uv.x, uv.y) > 1.0) return float4(0, 0, 1, 0);
                return FogSampleCatmullRom(TEXTURE2D_ARGS(_DensityBuffer, sampler_DensityBuffer), uv, _DensityTexel);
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
                float2 windVel = field.rg * _WindToUV;
                float2 carry = FogApplyWall(vel + windVel, uv, field.b);
                float2 back = carry * dt;
                if (FogCrossesWall(field.b, FogSampleField(uv - back).b)) back = float2(0.0, 0.0);

                float4 advected = SampleDensityBicubic(baseUV - back);
                float rim = saturate(advected.a);
                float density = saturate(advected.b);
                float2 worldRange = max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                float2 carried = SAMPLE_TEXTURE2D_LOD(_DensityBuffer, sampler_DensityBuffer, saturate(baseUV - back), 0).rg;
                float2 flow = (carried + vel * worldRange * dt) * exp(-lerp(0.2, 0.45, saturate(abs(field.b) * 0.5)) * dt);
                flow *= min(1.0, 3.0 / max(length(flow), 1e-4));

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
                density = lerp(density, 1.0, saturate(_RecoveryRate * (1.0 + idle * 1.0) * dt)) + 0.0005;

                rim *= exp(-3.0 * dt);
                float2 forced = FogApplyForceDensity(float2(density, rim), uv, worldRange, dt);
                if (_WallDecode.w > 0.5) forced = FogSweepWalls(forced, uv, field, worldRange, dt);
                density = forced.x;
                rim = forced.y;

                if (abs(field.b) < 6.0 && field.a > -0.5)
                {
                    float2 range = max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                    float2 n = FogWallNormal(uv) * (field.b < 0.0 ? 1.0 : -1.0);
                    float2 incoming = SampleVelWorldLocked(uv - n * FogWallBand() / range) + windVel;
                    float speed = dot(incoming, n) * range.x;
                    float reach = exp(-abs(field.b));
                    rim = saturate(rim + max(speed, 0.0) * reach * 2.0 * _WallPileUp * dt * (1.0 - rim));
                    density = lerp(density, min(density, 0.35), saturate(max(-speed, 0.0) * reach * 1.6 * _WallPileUp * dt));
                }

                if (_SplashHeight > 0.001)
                {
                    float2 lifted = SAMPLE_TEXTURE2D_LOD(_WallClimbTex, sampler_WallClimbTex, saturate(baseUV), 0).rg;
                    float landing = lifted.y * saturate(lifted.x);
                    density = lerp(density, 1.0, saturate(landing * 1.2 * dt));
                    rim = saturate(rim + landing * 1.6 * dt * (1.0 - rim));
                }

                float ob = StaticObstacle(uv);
                density = lerp(density, 1.0, ob);
                rim = lerp(rim, 0.0, ob);

                return float4(flow * (1.0 - ob), saturate(density), saturate(rim));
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
            #include "FogZoneShapes.hlsl"
            #include "FogRelief.hlsl"
            #include "FogHalfRes.hlsl"

            TEXTURE2D(_ShapeNearTex);
            SAMPLER(sampler_ShapeNearTex);
            TEXTURE2D(_ShapeFarTex);
            SAMPLER(sampler_ShapeFarTex);
            TEXTURE2D(_ZoneMapTex);
            SAMPLER(sampler_ZoneMapTex);
            TEXTURE2D(_ZoneFarTex);
            SAMPLER(sampler_ZoneFarTex);
            TEXTURE2D(_ZoneIdTex);
            TEXTURE2D(_ZoneIdFarTex);
            TEXTURE2D(_PaintMaskTex);
            SAMPLER(sampler_PaintMaskTex);

            float _UpperLayerStrength, _LayerBlendLow, _LayerBlendHigh;
            float4 _FogColor;
            float _FogDensityGlobal, _FogContrast, _FogSoftEdge, _FogFloor, _FogHeight, _FogHeightFalloff;
            float _UseTerrainFog, _FogFarDistance, _FogNearDistance;
            float2 _FogWorldMin, _FogWorldMax;
            float4 _ShapeFarRect;
            TEXTURE2D(_WallClimbTex);
            SAMPLER(sampler_WallClimbTex);
            float _SplashHeight, _WallClimbWidth;
            TEXTURE2D(_SplashSkipTex);
            #include "FogWalls.hlsl"
            #include "FogSplash.hlsl"
            #include "FogLight.hlsl"
            #include "FogTint.hlsl"

            float _UseZones, _ZonesMinY, _ZonesMaxY, _ZoneViewDistance;
            float2 _ZoneFarMin, _ZoneFarMax;
            float4 _ZoneBoundsMin[FOG_MAX_ZONES];
            float4 _ZoneBoundsMax[FOG_MAX_ZONES];
            float _UsePaintMask, _PaintBlend;
            int _AreaCount;
            float2 _PaintWorldMin, _PaintWorldMax;

            float _UseDistanceLOD, _HeightFalloffMode, _ParallaxStrength, _DepthSoftness, _SoftShadowStrength;
            float _PremultiplyAlpha, _HeightFromDensity, _MaxFogStep, _IsHalfRes;
            int _DebugMode, _VolumeSamples;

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
                float2 nearUV = (worldXZ - _FogWorldMin) / max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                float2 farUV = (worldXZ - _ZoneFarMin) / max(_ZoneFarMax - _ZoneFarMin, float2(0.001, 0.001));
                float2 nearEdge = min(nearUV, 1.0 - nearUV);
                float2 farEdge = min(farUV, 1.0 - farUV);
                float2 texelShift = float2(ditherOffset, -ditherOffset) * 2.0;
                float4 value = float4(0.0, 0.0, 0.0, 0.0);
                float id = 0.0;

                if (min(nearEdge.x, nearEdge.y) > 0.002)
                {
                    int2 cell = clamp((int2)(nearUV * 512.0 + texelShift), 0, 511);
                    id = LOAD_TEXTURE2D_LOD(_ZoneIdTex, cell, 0).r;
                    value = SAMPLE_TEXTURE2D_LOD(_ZoneMapTex, sampler_ZoneMapTex, nearUV, 0);
                }
                else if (min(farEdge.x, farEdge.y) > 0.0)
                {
                    int2 farCell = clamp((int2)(farUV * 1024.0 + texelShift), 0, 1023);
                    id = LOAD_TEXTURE2D_LOD(_ZoneIdFarTex, farCell, 0).r;
                    value = SAMPLE_TEXTURE2D_LOD(_ZoneFarTex, sampler_ZoneFarTex, farUV, 0);
                }

                zoneIndex = clamp((int)(id * 255.0 + 0.5) - 1, 0, FOG_MAX_ZONES - 1);
                return value;
            }

            float4 SampleShape(float2 worldXZ)
            {
                float2 nearUV = (worldXZ - _FogWorldMin) / max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                float2 nearEdge = min(nearUV, 1.0 - nearUV);
                float4 shape;
                if (min(nearEdge.x, nearEdge.y) > 0.001)
                    shape = SAMPLE_TEXTURE2D_LOD(_ShapeNearTex, sampler_ShapeNearTex, nearUV, 0);
                else
                    shape = SAMPLE_TEXTURE2D_LOD(_ShapeFarTex, sampler_ShapeFarTex, (worldXZ - _ShapeFarRect.xy) * _ShapeFarRect.zw, 0);
                return shape;
            }

            float4 MarchSplash(float3 scenePos, float jitter)
            {
                float3 origin = _WorldSpaceCameraPos;
                float3 toScene = scenePos - origin;
                float sceneDist = length(toScene);
                float3 dir = toScene / max(sceneDist, 0.0001);
                dir = float3(
                    abs(dir.x) < 1e-5 ? 1e-5 : dir.x,
                    abs(dir.y) < 1e-5 ? 1e-5 : dir.y,
                    abs(dir.z) < 1e-5 ? 1e-5 : dir.z);

                bool zoned = _UseZones > 0.5;
                bool relief = _UseRelief > 0.5;
                float low = zoned ? _ZonesMinY : _FogFloor;
                float high = (zoned ? _ZonesMaxY : _FogFloor + max(_FogHeight, 0.05)) + _SplashHeight;
                if (relief)
                {
                    low = min(low + min(_ReliefRange.x, 0.0), _FixedZonesY.x);
                    high = max(high + max(_ReliefRange.x + _ReliefRange.y, 0.0), _FixedZonesY.y + _SplashHeight);
                }

                float3 boxA = (float3(_FogWorldMin.x, low, _FogWorldMin.y) - origin) / dir;
                float3 boxB = (float3(_FogWorldMax.x, high, _FogWorldMax.y) - origin) / dir;
                float3 boxNear = min(boxA, boxB);
                float3 boxFar = max(boxA, boxB);
                float tEnd = min(min(boxFar.x, min(boxFar.y, boxFar.z)), sceneDist);
                float t = max(max(boxNear.x, max(boxNear.y, boxNear.z)), 0.0);
                float2 range = max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                float width = max(_WallClimbWidth, 0.1);
                float fine = max(width * 0.2, 0.14);

                float3 light = float3(0.0, 0.0, 0.0);
                float through = 1.0;
                t += jitter * fine;
                float2 cellSize = range / FOG_SPLASH_CELLS;

                [loop]
                for (int i = 0; i < FOG_SPLASH_STEPS; i++)
                {
                    if (t >= tEnd || through < 0.03) break;
                    float3 p = origin + dir * t;
                    int2 cell = clamp((int2)floor((p.xz - _FogWorldMin) / cellSize), 0, (int)FOG_SPLASH_CELLS - 1);
                    float skip = floor(LOAD_TEXTURE2D_LOD(_SplashSkipTex, cell, 0).r * 255.0 + 0.5);
                    if (skip > 0.5)
                    {
                        float2 emptyMin = _FogWorldMin + ((float2)cell - skip + 1.0) * cellSize;
                        float2 emptyMax = _FogWorldMin + ((float2)cell + skip) * cellSize;
                        float2 leave = max((emptyMin - p.xz) / dir.xz, (emptyMax - p.xz) / dir.xz);
                        t += max(min(leave.x, leave.y), 0.0) + 0.01 + jitter * fine;
                        continue;
                    }

                    float4 state = FogSplashState(p.xz, range);
                    float stepLen = fine * (1.0 + t * 0.02 + (float)i * 0.025);
                    if (state.y < 0.01)
                    {
                        t += stepLen;
                        continue;
                    }

                    float mask = 1.0;
                    float ground = _FogFloor;
                    float fogHeight = max(_FogHeight, 0.05);
                    bool warped = false;
                    if (zoned)
                    {
                        int zoneIndex;
                        float4 zone = SampleZoneMap(p.xz, 0.0, zoneIndex);
                        mask = saturate(zone.a * 2.0) * saturate(zone.r);
                        ground = _FogFloor + zone.b * fogHeight;
                        fogHeight = max((zone.g - zone.b) * fogHeight, 0.05);
                        warped = relief && _ZoneBoundsMin[zoneIndex].w > 0.5;
                    }
                    if (warped) ground += FogReliefShift(p.xz);

                    float top = fogHeight * 0.5 + state.x;
                    float above = p.y - ground - top;
                    float drop = max(abs(dir.y), 0.05);
                    float thin = max(top * 0.1, 0.035) / drop;
                    stepLen = min(stepLen, above > 0.0 ? max(above / drop, thin) : thin);

                    float shade;
                    float density = FogSplashDensity(p, p.y - ground, fogHeight, range, state, shade) * mask;
                    density *= saturate((sceneDist - t) * 6.0) * FogLightFactor((p.xz - _FogWorldMin) / range);
                    float stepAlpha = 1.0 - exp(-density * _FogDensityGlobal * 0.9 * stepLen);
                    light += FogTintedColor(p.xz, saturate((p.y - ground) / top)) * (through * stepAlpha * lerp(0.8, 1.08, shade));
                    through *= 1.0 - stepAlpha;
                    t += stepLen;
                }

                float alpha = (1.0 - through) * _FogColor.a;
                return float4(light * _FogColor.a, alpha);
            }

            float4 FogBody(Varyings IN)
            {
                bool halfRes = _IsHalfRes > 0.5;
                int2 halfPixel = (int2)floor(IN.uv * _FogHalfSize.xy);
                float2 screenUV = halfRes ? ((float2)(halfPixel * 2) + 0.5) * _FogFullSize.zw : IN.uv;
                float rawDepth = halfRes ? LoadSceneDepth((uint2)(halfPixel * 2)) : SampleSceneDepth(screenUV);
                #if defined(UNITY_REVERSED_Z)
                    bool isSky = rawDepth <= 0.0001;
                #else
                    bool isSky = rawDepth >= 0.9999;
                #endif
                bool zoned = _UseZones > 0.5;
                bool relief = _UseRelief > 0.5;
                if (isSky && !zoned) return float4(0, 0, 0, 0);

                float3 worldPos = ComputeWorldSpacePosition(screenUV, rawDepth, UNITY_MATRIX_I_VP);
                float3 rayOrigin = _WorldSpaceCameraPos;
                float3 rayVec = worldPos - rayOrigin;
                float sceneDist = length(rayVec);
                float3 rayDir = rayVec / max(sceneDist, 0.0001);

                if (!zoned && _FogFarDistance > 0.0 && sceneDist > _FogFarDistance)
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
                    for (int zi = 0; zi < _AreaCount; zi++)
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

                    int zoneCap = clamp(_VolumeSamples * 3, 8, 48);
                    if (_UseDistanceLOD > 0.5)
                    {
                        if (spanStart[0] > 85.0) zoneCap = min(zoneCap, 10);
                        else if (spanStart[0] > 45.0) zoneCap = min(zoneCap, 14);
                        else if (spanStart[0] > 18.0) zoneCap = min(zoneCap, 20);
                    }
                    sampleCount = clamp((int)ceil(pathLen / desiredStep), 4, zoneCap);
                }
                else
                {
                    pathLen = min(pathLen, (float)sampleCount * desiredStep);
                }
                float stepLen = pathLen / (float)sampleCount;

                float jitter = halfRes ? FogOrderedJitter(halfPixel) : InterleavedGradientNoise(IN.posCS.xy);

                float midDist = relief ? spanStart[0] + spanLength[0] * 0.5 : (tStart + tEnd) * 0.5;
                float3 midPos = rayOrigin + rayDir * midDist;
                float groundLevel = relief ? shellMin + FogReliefShift(worldPos.xz) : yMin;
                float2 paintRange = max(_PaintWorldMax - _PaintWorldMin, float2(0.001, 0.001));
                float2 lightDirXZ = normalize(_MainLightPosition.xz + float2(0.0001, 0.0001));

                float transmittance = 1.0;
                float3 accumColor = float3(0.0, 0.0, 0.0);

                [loop]
                for (int i = 0; i < sampleCount; i++)
                {
                    float t = tStart + ((float)i + jitter) * stepLen;
                    if (zoned)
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

                    float areaMask = 1.0;
                    float columnMask = 1.0;
                    float areaDensityMul = 1.0;
                    float localTop = baseFogTop;
                    float localFloor = yMin;
                    float sampleY = samplePos.y;

                    if (zoned)
                    {
                        int zoneIndex;
                        float4 zm = SampleZoneMap(samplePos.xz, jitter - 0.5, zoneIndex);
                        float4 zh = _ZoneHeights[zoneIndex];
                        areaMask = saturate(zm.a);
                        columnMask = zh.w > 0.0 ? step(0.001, areaMask) : areaMask;
                        areaDensityMul = max(zm.r, 0.0) * (1.0 - smoothstep(_ZoneViewDistance * 0.8, _ZoneViewDistance, t));
                        localTop = _FogFloor + zm.g * max(_FogHeight, 0.05);
                        localFloor = max(yMin, _FogFloor + zm.b * max(_FogHeight, 0.05));
                        bool warped = relief && _ZoneBoundsMin[zoneIndex].w > 0.5;
                        if (warped) sampleY -= FogReliefShift(samplePos.xz);
                        if (sampleY < localFloor - (warped ? _ReliefTolerance : 0.0)) continue;
                    }

                    if (_UsePaintMask > 0.5)
                    {
                        float2 pUV = (samplePos.xz - _PaintWorldMin) / paintRange;
                        float4 paint = (pUV.x >= 0.0 && pUV.x <= 1.0 && pUV.y >= 0.0 && pUV.y <= 1.0)
                            ? SAMPLE_TEXTURE2D_LOD(_PaintMaskTex, sampler_PaintMaskTex, pUV, 0)
                            : float4(0.0, 0.0, 0.0, 1.0);
                        float painted = _PaintBlend > 1.5 ? 1.0 - saturate(paint.r) : (_PaintBlend > 0.5 ? 1.0 : saturate(paint.r));
                        areaMask *= painted;
                        columnMask *= painted;
                        areaDensityMul *= max(paint.a, 0.0);
                    }

                    if (areaMask <= 0.001) continue;

                    float4 shape = SampleShape(parallaxXZ);
                    float localFogHeight = max(localTop - localFloor, 0.05);
                    float level = (sampleY - localFloor) / localFogHeight;
                    float layer = smoothstep(_LayerBlendLow * 0.5, max(lerp(_LayerBlendLow, _LayerBlendHigh, 0.6), _LayerBlendLow * 0.5 + 0.05), level) * _UpperLayerStrength;
                    float2 column = lerp(shape.rg, shape.ba, layer);
                    float top = max(column.r * lerp(1.0, columnMask, _HeightFromDensity), 0.02);
                    if (level > top) continue;

                    float heightNorm = saturate(level / top);
                    float heightCurve;
                    if (_HeightFalloffMode < 0.5)
                        heightCurve = exp(-heightNorm * _FogHeightFalloff) * saturate(1.0 - heightNorm * heightNorm);
                    else
                        heightCurve = pow(saturate(sin(heightNorm * 3.14159265)), _FogHeightFalloff);

                    float body = column.g * heightCurve;
                    if (body <= 0.001) continue;

                    float groundHit = (worldPos.y <= groundLevel + 0.2) ? 1.0 : 0.0;
                    float contactSoft = lerp(max(_DepthSoftness, 0.01), min(max(_DepthSoftness, 0.01) * 0.3, 0.3), groundHit);
                    float depthFade = saturate((sceneDist - t) / contactSoft);

                    float shadowFactor = 1.0;
                    if (_SoftShadowStrength > 0.001)
                    {
                        float reach = max(localFogHeight * 0.6, 0.35);
                        float2 blocker = SampleShape(parallaxXZ + lightDirXZ * reach).rb;
                        float occlusion = saturate((lerp(blocker.x, blocker.y, layer) - level) * 1.4) * 0.6 + saturate(top - level) * 0.4;
                        shadowFactor = 1.0 - _SoftShadowStrength * occlusion;
                    }

                    float localDensity = body * depthFade * areaMask * areaMask * areaDensityMul * _FogDensityGlobal * max(_FogContrast, 0.01);

                    float angleFactor = lerp(1.0, pathLen / slabSpan, 0.3);
                    float stepOptical = zoned
                        ? localDensity * 0.75 * stepLen / max(localFogHeight, 0.25)
                        : localDensity * angleFactor / (float)sampleCount;

                    float stepAlpha = 1.0 - exp(-stepOptical);
                    float3 stepColor = FogTintedColor(samplePos.xz, level) *
                        lerp(0.86, 1.3, saturate(level * 1.3)) * shadowFactor;
                    accumColor += transmittance * stepColor * stepAlpha;
                    transmittance *= (1.0 - stepAlpha);
                    if (transmittance < 0.02) break;
                }

                float rawAlpha = saturate(1.0 - transmittance);
                float alpha = smoothstep(0.0, max(_FogSoftEdge, 0.001), rawAlpha);

                float distFade = 1.0;
                if (!zoned && _FogFarDistance > 0.0)
                {
                    float near = max(_FogNearDistance, 0.1);
                    distFade = 1.0 - saturate((sceneDist - near) / max(_FogFarDistance - near, 0.1));
                }
                alpha *= distFade;

                float3 shadedColor = rawAlpha > 0.0001 ? (accumColor / rawAlpha) : _FogColor.rgb;
                float finalAlpha = saturate(alpha * _FogColor.a);

                float3 outRGB = _PremultiplyAlpha > 0.5 ? (shadedColor * finalAlpha) : shadedColor;
                float4 outCol = float4(outRGB, finalAlpha);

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
            
            float4 CompFrag(Varyings IN) : SV_Target
            {
                float4 body = FogBody(IN);
                if (_SplashHeight < 0.001) return body;

                bool halfRes = _IsHalfRes > 0.5;
                int2 halfPixel = (int2)floor(IN.uv * _FogHalfSize.xy);
                float2 screenUV = halfRes ? ((float2)(halfPixel * 2) + 0.5) * _FogFullSize.zw : IN.uv;
                float rawDepth = halfRes ? LoadSceneDepth((uint2)(halfPixel * 2)) : SampleSceneDepth(screenUV);
                float jitter = halfRes ? FogOrderedJitter(halfPixel) : InterleavedGradientNoise(IN.posCS.xy);
                float3 scenePos = ComputeWorldSpacePosition(screenUV, rawDepth, UNITY_MATRIX_I_VP);
                float4 splash = MarchSplash(scenePos, jitter);

                if (_PremultiplyAlpha > 0.5) return splash + body * (1.0 - splash.a);
                float alpha = splash.a + body.a * (1.0 - splash.a);
                return float4((splash.rgb + body.rgb * body.a * (1.0 - splash.a)) / max(alpha, 0.0001), alpha);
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
            #include "FogPressure.hlsl"

            float2 _SimCenterDeltaUV;
            float _PressureRetention, _ResetFrame;

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float JacobiFrag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float2 divergence = SAMPLE_TEXTURE2D_LOD(_DivergenceTex, sampler_DivergenceTex, uv, 0).rg;
                float2 base = uv + _SimCenterDeltaUV;
                float center = FogPressureTap(base);
                float4 p = FogPressureNeighbours(base, center, divergence.g);
                float result = (dot(p, float4(1.0, 1.0, 1.0, 1.0)) * _PressureRetention - divergence.r) * 0.25;
                return _ResetFrame > 0.5 ? 0.0 : clamp(result, -10.0, 10.0);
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
            #include "FogPressure.hlsl"

            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float2 OpenVelocity(float2 uv, float2 center, float side)
            {
                float4 field = FogSampleField(uv);
                float2 vel = SAMPLE_TEXTURE2D_LOD(_VelocityBuffer, sampler_VelocityBuffer, uv, 0).rg;
                return field.a < -0.5 || FogCrossesWall(side, field.b) ? center : vel;
            }

            float2 GridRipple(float2 uv, float2 axis, float2 center, float side)
            {
                float2 near = OpenVelocity(uv + axis, center, side) + OpenVelocity(uv - axis, center, side);
                float2 far = OpenVelocity(uv + axis * 2.0, center, side) + OpenVelocity(uv - axis * 2.0, center, side);
                return (center * 6.0 - near * 4.0 + far) / 16.0;
            }

            float2 ProjectFrag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float2 vel = SAMPLE_TEXTURE2D_LOD(_VelocityBuffer, sampler_VelocityBuffer, uv, 0).rg;
                float side = FogSampleField(uv).b;
                float nearWall = saturate(2.0 - abs(side));
                [branch]
                if (nearWall > 0.0)
                {
                    float2 ripple = GridRipple(uv, float2(_InvVelRes, 0.0), vel, side) + GridRipple(uv, float2(0.0, _InvVelRes), vel, side);
                    vel -= ripple * 0.4 * nearWall;
                }
                float walls = SAMPLE_TEXTURE2D_LOD(_DivergenceTex, sampler_DivergenceTex, uv, 0).g;
                float4 p = FogPressureNeighbours(uv, FogPressureTap(uv), walls);
                vel -= float2(p.x - p.y, p.z - p.w) * 0.5;
                float4 field = FogSampleField(uv);
                vel = FogCollideWall(vel, field.rg * _WindToUV, uv, field.b);
                vel = field.a < -0.5 ? float2(0.0, 0.0) : vel;
                return vel * min(1.0, 0.6 / max(length(vel), 1e-5));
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
            #include "FogForces.hlsl"
            #include "FogWalls.hlsl"

            TEXTURE2D(_WallClimbTex);
            SAMPLER(sampler_WallClimbTex);
            float _SplashHeight;

            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            float _DeltaTime;
            float2 _SimCenterDeltaUV, _JumpOriginUV, _JumpInertiaVel;
            float _PlayerRadius, _JumpShockwave, _JumpWaveProgress, _JumpWaveMaxRadius, _InvVelRes, _VorticityStrength, _ResetFrame;
            float _FluidDamping, _AmbientEddies, _EddyTime;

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

            float EddyStream(float2 p)
            {
                float t = _EddyTime;
                return ValueNoise(p * 0.22 + float2(t, -t * 0.6)) * 4.0
                    + ValueNoise(p * 0.47 + float2(-t * 1.3, t) + 17.3) * 2.0;
            }

            float2 AmbientEddies(float2 p)
            {
                const float e = 0.4;
                float dx = EddyStream(p + float2(e, 0.0)) - EddyStream(p - float2(e, 0.0));
                float dy = EddyStream(p + float2(0.0, e)) - EddyStream(p - float2(0.0, e));
                return float2(dy, -dx) / (2.0 * e);
            }

            float2 PushFromWalls(float2 vel, float2 uv, float2 worldRange, float dt)
            {
                float2 motion = FogSampleWallMotion(_FogWorldMin + uv * worldRange) / worldRange;
                float speed = length(motion);
                if (speed < 1e-6) return vel;
                float2 direction = motion / speed;
                return vel + direction * max(speed - dot(vel, direction), 0.0) * (1.0 - exp(-dt * 14.0));
            }

            float2 LiftAt(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_WallClimbTex, sampler_WallClimbTex, saturate(uv), 0).rg;
            }

            float2 VelSimFrag(Varyings IN) : SV_Target
            {
                if (_ResetFrame > 0.5) return float2(0.0, 0.0);

                float2 uv = IN.uv;
                float dt = max(_DeltaTime, 0.001);
                float2 baseUV = uv + _SimCenterDeltaUV;
                float2 here = SampleVelWL(baseUV);

                float4 field = FogSampleField(uv);
                float2 windVel = field.rg * _WindToUV;
                float2 vel = SampleVelWL(baseUV - FogApplyWall(here + windVel, uv, field.b) * dt);
                vel *= exp(-_FluidDamping * dt);

                float2 worldRange = max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                vel += AmbientEddies(lerp(_FogWorldMin, _FogWorldMax, uv)) * _AmbientEddies * dt / worldRange;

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

                vel = FogApplyForces(vel, uv, worldRange, dt);
                if (_WallDecode.w > 0.5) vel = PushFromWalls(vel, uv, worldRange, dt);

                float ob = IsObstacle(uv);
                vel = lerp(vel, float2(0, 0), ob);

                float epsV = max(_InvVelRes * 2.0, 0.004);
                float w0 = CurlAt(baseUV, epsV);
                float wR = CurlAt(baseUV + float2(epsV, 0), epsV), wL = CurlAt(baseUV - float2(epsV, 0), epsV);
                float wU = CurlAt(baseUV + float2(0, epsV), epsV), wD = CurlAt(baseUV - float2(0, epsV), epsV);
                float2 gradAbsW = float2(abs(wR) - abs(wL), abs(wU) - abs(wD));
                float gLen = length(gradAbsW);
                float2 N = gLen > 1e-5 ? gradAbsW / gLen : float2(0, 0);
                float2 vortForce = float2(N.y, -N.x) * clamp(w0, -12.0, 12.0) * epsV;

                float obGate = 1.0;
                for (int oi = 0; oi < _ObstacleCount; oi++)
                {
                    float2 o = _ObstaclePos[oi].xy;
                    float r = max(_ObstaclePos[oi].z, 0.002);
                    float d = length(uv - o);
                    obGate = min(obGate, smoothstep(r * 0.8, r * 1.6, d));
                }
                vel += _VorticityStrength * 3.0 * vortForce * dt * obGate;

                if (_SplashHeight > 0.001)
                {
                    float2 lifted = LiftAt(baseUV);
                    float2 texel = 2.0 * _InvVelRes;
                    float2 slope = float2(
                        LiftAt(baseUV + float2(texel.x, 0.0)).x - LiftAt(baseUV - float2(texel.x, 0.0)).x,
                        LiftAt(baseUV + float2(0.0, texel.y)).x - LiftAt(baseUV - float2(0.0, texel.y)).x) / (2.0 * texel * worldRange);
                    slope *= min(1.0, 3.0 / max(length(slope), 0.001));
                    float2 spot = lerp(_FogWorldMin, _FogWorldMax, uv);
                    float swirl = ValueNoise(spot * 0.9 + float2(_EddyTime * 5.0, -_EddyTime * 4.0)) * 2.0 - 1.0;
                    float2 fall = -slope * (0.6 + 0.8 * swirl) + float2(-slope.y, slope.x) * swirl * 1.6;
                    vel += fall * lifted.y * (0.3 + 0.9 * _WallBounce) * dt / worldRange;
                }

                vel = FogCollideWall(vel, windVel, uv, field.b);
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
                float coverage = LOAD_TEXTURE2D_LOD(_FogHalfTex, min(base, lastTexel), 0).a
                    + LOAD_TEXTURE2D_LOD(_FogHalfTex, min(base + int2(1, 0), lastTexel), 0).a
                    + LOAD_TEXTURE2D_LOD(_FogHalfTex, min(base + int2(0, 1), lastTexel), 0).a
                    + LOAD_TEXTURE2D_LOD(_FogHalfTex, min(base + int2(1, 1), lastTexel), 0).a;
                if (coverage <= 0.0) return float4(0.0, 0.0, 0.0, 0.0);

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
            #include "FogForces.hlsl"
            #include "FogWalls.hlsl"

            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            TEXTURE2D(_DensityUpper);
            SAMPLER(sampler_DensityUpper);
            float _RecoveryRate, _DeltaTime, _ResetFrame;
            float2 _SimCenterDeltaUV;
            float _UpperLayerShear, _UpperRecoveryMul;
            float4 _UpperTexel;
            float _PlayerSpeed, _PlayerRadius;
            float _JumpShockwave, _JumpWaveProgress, _JumpWaveMaxRadius;
            float2 _JumpOriginUV, _JumpInertiaVel;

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
                if (min(uv.x, uv.y) < 0.0 || max(uv.x, uv.y) > 1.0) return 1.0;
                return saturate(FogSampleCatmullRom(TEXTURE2D_ARGS(_DensityUpper, sampler_DensityUpper), uv, _UpperTexel).r);
            }

            float2 SampleVelWL6(float2 uv)
            {
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) return float2(0, 0);
                float2 v = SAMPLE_TEXTURE2D(_VelocityBuffer, sampler_VelocityBuffer, uv).rg;
                return v;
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
                float2 velUp = FogApplyWall((vel + field.rg * _WindToUV) * _UpperLayerShear, uv, field.b);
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
                density = lerp(density, 1.0, saturate(_RecoveryRate * _UpperRecoveryMul * (1.0 + idle * 3.0) * dt)) + 0.0005;
                float2 worldRange = max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                density = FogApplyForceDensity(float2(density, 0.0), uv, worldRange, dt).x;
                if (_WallDecode.w > 0.5) density = FogSweepWalls(float2(density, 0.0), uv, field, worldRange, dt).x;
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
            #include "FogPaintZone.hlsl"

            float _FogFloor;
            float _FogHeight;
            float _BakeZoneId;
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
                float3 blended = float3(0.0, 0.0, 0.0);
                float3 nearest = float3(1.0, 1.0, 0.0);
                float nearestDist = 1e10;
                float nearestMask = 0.0;
                float nearestId = 0.0;

                for (int i = 0; i < _ZoneCount; i++)
                {
                    float sd = FogZoneDistance(i, worldXZ);
                    float m = FogZoneMask(i, sd);
                    float ramp = _ZoneHeights[i].w > 0.0 ? 0.02 : max(_ZoneExtent[i].w, 0.02);
                    float w = FogZoneInfluence(sd, ramp);
                    float3 props = float3(_ZoneHeights[i].z, (_ZoneHeights[i].yx - _FogFloor) * invHeight);

                    mask = max(mask, m);
                    blended += props * w;
                    weightSum += w;
                    if (sd < nearestDist)
                    {
                        nearestDist = sd;
                        nearestMask = m;
                        nearest = props;
                        nearestId = ((float)i + 1.0) / 255.0;
                    }
                }

                if (_PaintZone > 0.5)
                {
                    float painted = FogPaintMask(worldXZ);
                    float w = FogPaintInfluence(worldXZ, painted);
                    mask = max(mask, painted);
                    blended += float3(1.0, 1.0, 0.0) * w;
                    weightSum += w;
                    if (_ZoneCount == 0 || max(painted, w * 0.5) > nearestMask) nearestId = ((float)_ZoneCount + 1.0) / 255.0;
                }

                if (_BakeZoneId > 0.5) return float4(nearestId, 0.0, 0.0, 1.0);
                float3 result = weightSum > 0.001 ? blended / weightSum : nearest;
                return float4(result, mask);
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
            #include "FogPaintZone.hlsl"
            #include "FogWalls.hlsl"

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
                if (_PaintZone > 0.5)
                {
                    float w = FogPaintInfluence(worldXZ, FogPaintMask(worldXZ));
                    wind += _WindDir * _WindSpeed * w;
                    weightSum += w;
                }
                wind = weightSum > 1e-10 ? wind / weightSum : _WindDir * _WindSpeed;

                float solid = 0.0;
                for (int oi = 0; oi < _ObstacleCount; oi++)
                {
                    float r = max(_ObstaclePos[oi].z, 0.002);
                    solid = max(solid, 1.0 - smoothstep(r * 0.85, r * 1.05, length(uv - _ObstaclePos[oi].xy)));
                }
                
                wall = clamp(wall, -100.0, 100.0);
                float open = FogSampleWall(worldXZ).x - _WallDecode.z;
                float side = wall < 0.0 ? -1.0 : 1.0;
                float blocked = open < 0.0 ? 1.0 : 0.0;
                return float4(wind, side * min(abs(wall), open), solid - blocked);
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
                return max(sum / max(wSum, 0.0001), 0.0);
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

            float HalfAlpha(float2 texel, float x, float y)
            {
                return SAMPLE_TEXTURE2D_LOD(_FogHalfTex, sampler_LinearClamp, (texel + 0.5 + float2(x, y)) * _FogHalfSize.zw, 0).a;
            }

            float4 HalfResFilterFrag(Varyings IN) : SV_Target
            {
                int2 texel = (int2)floor(IN.uv * _FogHalfSize.xy);
                int2 lastTexel = (int2)_FogHalfSize.xy - 1;
                float coverage = HalfAlpha(texel, 0.0, 0.0)
                    + HalfAlpha(texel, 1.5, 0.0) + HalfAlpha(texel, -1.5, 0.0)
                    + HalfAlpha(texel, 0.0, 1.5) + HalfAlpha(texel, 0.0, -1.5)
                    + HalfAlpha(texel, 1.5, 1.5) + HalfAlpha(texel, -1.5, 1.5)
                    + HalfAlpha(texel, 1.5, -1.5) + HalfAlpha(texel, -1.5, -1.5);
                if (coverage <= 0.0) return float4(0.0, 0.0, 0.0, 0.0);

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

        Pass
        {
            Name "FogDivergence"
            ZWrite Off ZTest Always Cull Off
            Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DivergenceFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FogZoneField.hlsl"
            #include "FogForces.hlsl"

            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            float _InvVelRes;
            float _DivergenceStrength, _PlayerRadius;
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
                return min(src * _DivergenceStrength * 5.0, 0.5);
            }

            float2 DivergenceFrag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float2 du = float2(_InvVelRes, 0.0);
                float2 dv = float2(0.0, _InvVelRes);
                float4 field = FogSampleField(uv);
                float sd = field.b;
                float4 blocked = float4(
                    Blocked(uv + du, sd) ? 1.0 : 0.0,
                    Blocked(uv - du, sd) ? 1.0 : 0.0,
                    Blocked(uv + dv, sd) ? 1.0 : 0.0,
                    Blocked(uv - dv, sd) ? 1.0 : 0.0);
                float2 wind = field.rg * _WindToUV;
                float2 total = SampleVel(uv) + wind;
                float4 faces = float4(SampleVel(uv + du).x + wind.x, SampleVel(uv - du).x + wind.x, SampleVel(uv + dv).y + wind.y, SampleVel(uv - dv).y + wind.y);
                faces = lerp(faces, -total.xxyy, blocked);
                float div = 0.5 * (faces.x - faces.y + faces.z - faces.w);
                div = field.a < -0.5 ? 0.0 : div;
                float walls = dot(blocked, float4(1.0, 2.0, 4.0, 8.0));
                float2 range = max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                return float2(div - DivSource(uv) - FogForceSource(uv, range, _InvVelRes), walls);
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogShapeBake"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ShapeFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FogSimulation.hlsl"
            #include "FogZoneField.hlsl"
            #include "FogShape.hlsl"
            #include "FogLight.hlsl"

            TEXTURE2D(_DensityBuffer);
            SAMPLER(sampler_DensityBuffer);
            TEXTURE2D(_DensityUpper);
            SAMPLER(sampler_DensityUpper);
            TEXTURE2D(_ZoneIdTex);
            TEXTURE2D(_FogCurveTex);
            SAMPLER(sampler_FogCurveTex);
            #define FOG_SCROLL_ZONES 32
            float2 _BakeWorldMin, _BakeWorldMax, _WindScroll;
            float4 _ZoneScroll[FOG_SCROLL_ZONES];
            float _UseZones, _ShapeUseSim, _NoiseDistortion, _WindowFadeContrast, _HeightFromDensity;
            float _UpperLayerShear, _WakeRimStrength;
            float _PlayerRadius, _PlayerHeightFactor;
            float2 _PlayerUV;

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float2 FogColumn(float noise, float fill, float rim)
            {
                float open = _FogThreshold * 0.4;
                float cover = smoothstep(open + 0.12, open + 0.72, noise);
                float puff = lerp(1.0, 0.3 + 0.7 * cover, _BillowStrength);
                float amount = lerp(lerp(0.455, 1.25, noise), 0.08 + cover * 1.35, _BillowStrength);
                float pile = rim * _WakeRimStrength;
                amount = saturate(amount * fill * (1.0 + pile * 0.6));
                amount = SAMPLE_TEXTURE2D_LOD(_FogCurveTex, sampler_FogCurveTex, float2(amount, 0.5), 0).r;
                float top = lerp(1.0, fill, _HeightFromDensity) * puff * (1.0 + pile * 0.25);
                return float2(saturate(top), amount);
            }

            float4 ShapeFrag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float2 worldXZ = lerp(_BakeWorldMin, _BakeWorldMax, uv);
                float texelMeters = length(ddx(worldXZ)) + 1e-4;
                float2 scroll = _WindScroll;
                if (_UseZones > 0.5)
                {
                    float2 idSize;
                    _ZoneIdTex.GetDimensions(idSize.x, idSize.y);
                    int2 cell = clamp((int2)(uv * idSize), 0, (int2)idSize - 1);
                    int zone = clamp((int)(LOAD_TEXTURE2D_LOD(_ZoneIdTex, cell, 0).r * 255.0 + 0.5) - 1, 0, FOG_SCROLL_ZONES - 1);
                    scroll = _ZoneScroll[zone].xy;
                }

                float2 flow = float2(0.0, 0.0);
                float fill = 1.0;
                float fillUpper = 1.0;
                float rim = 0.0;
                float solid = 0.0;
                if (_ShapeUseSim > 0.5)
                {
                    float2 edge = min(uv, 1.0 - uv);
                    float fade = saturate(1.0 - exp(-min(edge.x, edge.y) / 0.08 * max(_WindowFadeContrast, 0.01)));
                    float4 sim = SAMPLE_TEXTURE2D_LOD(_DensityBuffer, sampler_DensityBuffer, uv, 0);
                    float upperSim = SAMPLE_TEXTURE2D_LOD(_DensityUpper, sampler_DensityUpper, uv, 0).r;
                    float distToPlayer = length(uv - _PlayerUV);
                    float airborne = 1.0 - saturate(_PlayerHeightFactor);

                    solid = saturate(FogSampleField(uv).a);
                    float2 soft = ddx(uv).x * float2(1.5, 0.5);
                    float2 smoothFlow = SAMPLE_TEXTURE2D_LOD(_DensityBuffer, sampler_DensityBuffer, uv + soft, 0).rg
                        + SAMPLE_TEXTURE2D_LOD(_DensityBuffer, sampler_DensityBuffer, uv - soft, 0).rg
                        + SAMPLE_TEXTURE2D_LOD(_DensityBuffer, sampler_DensityBuffer, uv + float2(-soft.y, soft.x), 0).rg
                        + SAMPLE_TEXTURE2D_LOD(_DensityBuffer, sampler_DensityBuffer, uv - float2(-soft.y, soft.x), 0).rg;
                    flow = smoothFlow * 0.25 * fade * _NoiseDistortion;
                    fill = lerp(1.0, sim.b, fade);
                    fillUpper = lerp(1.0, upperSim, fade);
                    rim = sim.a * fade * (1.0 - airborne * (1.0 - smoothstep(0.0, _PlayerRadius * 2.2, distToPlayer)));
                }

                float lower;
                float upper;
                FogLayerNoise(worldXZ, scroll, flow, _UpperLayerShear, texelMeters, lower, upper);

                float solidGate = 1.0 - solid;
                float2 low = FogColumn(lower, fill * solidGate, rim);
                float2 high = FogColumn(upper, fillUpper * solidGate, rim);
                float lightFactor = FogLightFactor(uv);
                float2 lightScale = float2(lerp(1.0, lightFactor, 0.5), lightFactor);
                return float4(low * lightScale, high * lightScale);
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogWallClimb"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment WallClimbFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FogSimulation.hlsl"
            #include "FogZoneField.hlsl"
            #include "FogWalls.hlsl"
            #include "FogForces.hlsl"
            #define MAX_SPLATS 24

            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            TEXTURE2D(_WallClimbPrev);
            SAMPLER(sampler_WallClimbPrev);
            float _WallClimbTime, _WallClimbDelta, _WallClimbStep, _WallClimbHeight, _WallClimbWidth, _WallImpactSpeed;
            float2 _WallClimbShift;
            float4 _SplatPos[MAX_SPLATS], _SplatVel[MAX_SPLATS];
            int _SplatCount;
            float2 _JumpOriginUV;
            float _JumpWaveProgress, _JumpWaveMaxRadius, _JumpShockwave;

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float2 VelocityAt(float2 worldXZ, float2 range)
            {
                return SAMPLE_TEXTURE2D_LOD(_VelocityBuffer, sampler_VelocityBuffer, (worldXZ - _FogWorldMin) / range, 0).rg * range;
            }

            float4 PreviousAt(float2 uv)
            {
                float inside = min(min(uv.x, uv.y), min(1.0 - uv.x, 1.0 - uv.y)) > 0.0 ? 1.0 : 0.0;
                return SAMPLE_TEXTURE2D_LOD(_WallClimbPrev, sampler_WallClimbPrev, uv, 0) * inside;
            }

            float OpenPath(float2 a, float2 b)
            {
                float nearest = min(FogSampleWall(lerp(a, b, 0.25)).x, min(FogSampleWall(lerp(a, b, 0.5)).x, FogSampleWall(lerp(a, b, 0.75)).x));
                return smoothstep(-0.12, 0.02, nearest);
            }

            float DirectForce(float2 spot, float2 away, float2 range)
            {
                float force = 0.0;
                for (int i = 0; i < _SplatCount; i++)
                {
                    float2 source = _FogWorldMin + _SplatPos[i].xy * range;
                    float2 offset = (source - spot) / 1.3;
                    float closeness = exp(-dot(offset, offset));
                    if (closeness < 0.01) continue;
                    closeness *= OpenPath(spot + away * 0.15, source);
                    float2 velocity = _SplatVel[i].xy * range;
                    float impact = max(-dot(velocity, away), 0.0);
                    float speed = length(velocity);
                    float hard = smoothstep(0.5, 1.0, impact / max(_WallImpactSpeed, 0.1));
                    float fast = smoothstep(0.5, 1.0, speed / max(_WallImpactSpeed, 0.1));
                    force += closeness * _SplatVel[i].w * (max(impact - 0.3, 0.0) * lerp(0.1, 0.5, hard) + speed * lerp(0.025, 0.045, fast));
                }

                float progress = 1.0 - (1.0 - _JumpWaveProgress) * (1.0 - _JumpWaveProgress);
                float2 origin = _FogWorldMin + _JumpOriginUV * range;
                float2 ring = origin - spot;
                float ringRadius = max(_JumpWaveMaxRadius * range.x, 0.5) * progress;
                float ringOffset = (length(ring) - ringRadius) / 0.7;
                float wave = exp(-ringOffset * ringOffset) * min(max(_JumpShockwave, 0.0), 1.5) * 0.55;
                return force + (wave > 0.01 ? wave * OpenPath(spot + away * 0.15, origin) : 0.0);
            }

            float4 WallClimbFrag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float2 range = max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                float2 worldXZ = _FogWorldMin + uv * range;
                float2 wall = FogSampleWall(worldXZ);
                float region;
                float2 lifted = FogForceLift(worldXZ, _FogWorldMin, range, region);
                if (wall.x > FOG_SPLASH_LIMIT && region <= 0.0) return float4(0.0, 0.0, 0.0, 0.0);

                const float e = 0.35;
                float2 slope = float2(
                    FogSampleWall(worldXZ + float2(e, 0.0)).x - FogSampleWall(worldXZ - float2(e, 0.0)).x,
                    FogSampleWall(worldXZ + float2(0.0, e)).x - FogSampleWall(worldXZ - float2(0.0, e)).x);
                slope = clamp(slope, -1.0, 1.0);
                float slopeLength = length(slope);
                float2 away = slope / max(slopeLength, 0.001);
                float2 previousUV = uv + _WallClimbShift;
                float buried = max(0.12 - wall.x, 0.0);
                float2 surface = worldXZ + away * buried;
                float2 surfaceUV = previousUV + away * buried / range;

                float4 field = FogSampleField((surface - _FogWorldMin) / range);
                float2 windWorld = field.rg * _WindToUV * range.x;
                float2 moving = VelocityAt(surface, range) + windWorld * 0.5;
                float4 here = PreviousAt(surfaceUV);
                moving *= min(1.0, 2.0 / max(length(moving), 0.001));
                float2 drift = moving + away * min(here.x, 2.0) * (0.12 + 0.3 * _WallBounce);
                float2 back = drift * _WallClimbStep;
                if (FogSampleWall(surface - back).x < 0.0) back = float2(0.0, 0.0);

                float2 backUV = surfaceUV - back / range;
                float2 blur = 0.3 / range;
                float4 state = PreviousAt(backUV);
                float4 around = (PreviousAt(backUV + float2(blur.x, 0.0)) + PreviousAt(backUV - float2(blur.x, 0.0))
                    + PreviousAt(backUV + float2(0.0, blur.y)) + PreviousAt(backUV - float2(0.0, blur.y))) * 0.25;
                state = lerp(state, around, saturate(_WallClimbStep * 2.5));
                float2 wide = 0.7 / range;
                float2 smoothFlow = (PreviousAt(backUV + wide).ba + PreviousAt(backUV - wide).ba
                    + PreviousAt(backUV + float2(wide.x, -wide.y)).ba + PreviousAt(backUV + float2(-wide.x, wide.y)).ba + around.ba * 2.0) / 6.0;
                state.ba = lerp(state.ba, smoothFlow, 1.0 - exp(-_WallClimbStep * 12.0));

                float band = FogWallBand();
                float2 nearWall = VelocityAt(surface + away * band * 1.3, range);
                float2 midWall = VelocityAt(surface + away * band * 2.4, range);
                float hit = max(-dot(nearWall, away), -dot(midWall, away));
                float stir = max(length(nearWall), length(midWall));
                float gust = ValueNoise(worldXZ * 0.6 + float2(_WallClimbTime * 0.7, -_WallClimbTime * 0.4));
                float force = max(hit, 0.0) + max(stir - 0.45, 0.0) * 0.6 + max(-dot(windWorld, away) - 0.7, 0.0) * smoothstep(0.45, 0.8, gust) * 0.8;
                force = max(force - 0.6, 0.0) * 1.6 * smoothstep(0.5, 0.65, slopeLength) * (1.0 - smoothstep(0.0, 0.12, max(state.y, around.y))) + DirectForce(surface, away, range);
                if (_WallDecode.w > 0.5) force += max(dot(FogSampleWallMotion(surface), away) - 0.4, 0.0) * 0.3;
                float spread = max(wall.x, 0.0) / (max(_WallClimbWidth, 0.1) * 0.8);
                float target = saturate(force * lerp(1.0, 1.9, _WallBounce)) * exp(-spread * spread) * step(0.05, slopeLength);
                target *= 0.75 + 0.5 * ValueNoise(worldXZ * 1.1 + float2(-_WallClimbTime * 0.5, _WallClimbTime * 0.35) + 7.3);

                float dt = _WallClimbDelta;
                float puffs = ValueNoise(worldXZ * 1.3 + float2(_WallClimbTime * 0.8, -_WallClimbTime * 0.55) + 3.1);
                lifted.x *= 0.45 + 0.75 * puffs;
                lifted.y *= saturate(0.5 + puffs);
                float reach = max(min(saturate(target) * _WallClimbHeight, wall.y + 0.3), lifted.x);
                float height = reach > state.x
                    ? lerp(state.x, reach, 1.0 - exp(-dt * (lifted.x >= reach ? 2.5 : 7.0)))
                    : state.x * exp(-dt * 0.6);
                float amount = lerp(state.y * exp(-dt * 0.55), 1.0, saturate(target * 2.0) * (1.0 - exp(-dt * 12.0)));
                amount = max(amount, lerp(state.y, lifted.y, 1.0 - exp(-dt * 3.0)));
                float2 edge = min(uv, 1.0 - uv);
                amount = min(amount, smoothstep(0.0, 0.05, min(edge.x, edge.y)));
                amount = min(amount, max(1.0 - smoothstep(FOG_SPLASH_LIMIT * 0.85, FOG_SPLASH_LIMIT, wall.x), region));
                float thinning = smoothstep(0.6, 3.0, wall.x + (ValueNoise(worldXZ * 0.9 + _WallClimbTime * 0.3) - 0.5) * 1.6);
                amount = max(amount * exp(-dt * thinning * lerp(2.6, 0.9, region) * (1.0 - lifted.y)) - 0.0004, 0.0);

                float2 carried = (state.ba + drift * _WallClimbStep) * exp(-_WallClimbStep * 0.8);
                carried *= min(1.0, 1.5 / max(length(carried), 0.001));
                return float4(height, amount, carried);
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogSplashCells"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment SplashCellsFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FogWalls.hlsl"

            TEXTURE2D(_WallClimbTex);
            SAMPLER(sampler_WallClimbTex);

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float4 SplashCellsFrag(Varyings IN) : SV_Target
            {
                float2 corner = floor(IN.uv * FOG_SPLASH_CELLS) / FOG_SPLASH_CELLS;
                float most = 0.0;
                [loop]
                for (int i = 0; i < 16; i++)
                {
                    float2 tap = (float2((uint)i % 4u, (uint)i / 4u) * 2.0 + 1.0) / 8.0;
                    most = max(most, SAMPLE_TEXTURE2D_LOD(_WallClimbTex, sampler_WallClimbTex, corner + tap / FOG_SPLASH_CELLS, 0).g);
                }
                return most > 0.004 ? 1.0 : 0.0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogSplashSkip"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment SplashSkipFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FogWalls.hlsl"

            TEXTURE2D(_SplashCellTex);

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float4 SplashSkipFrag(Varyings IN) : SV_Target
            {
                int2 cell = (int2)floor(IN.uv * FOG_SPLASH_CELLS);
                int last = (int)FOG_SPLASH_CELLS - 1;
                float nearest = FOG_SPLASH_FAR;
                [loop]
                for (int y = -FOG_SPLASH_RADIUS; y <= FOG_SPLASH_RADIUS; y++)
                {
                    [loop]
                    for (int x = -FOG_SPLASH_RADIUS; x <= FOG_SPLASH_RADIUS; x++)
                    {
                        float used = LOAD_TEXTURE2D_LOD(_SplashCellTex, clamp(cell + int2(x, y), 0, last), 0).r;
                        float ring = (float)max(abs(x), abs(y));
                        nearest = min(nearest, used > 0.5 ? ring : FOG_SPLASH_FAR);
                    }
                }
                return nearest / 255.0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogLightBake"
            ZWrite Off ZTest Always Cull Off
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment LightFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FogZoneShapes.hlsl"
            #include "FogRelief.hlsl"

            TEXTURE2D(_ZoneMapTex);
            TEXTURE2D(_FogLightCookie);
            SAMPLER(sampler_FogLightCookie);
            TEXTURECUBE(_FogLightCookieCube);
            SAMPLER(sampler_FogLightCookieCube);
            TEXTURE2D_FLOAT(_MainLightShadowmapTexture);
            float4x4 _MainLightWorldToShadow[5];
            float4 _CascadeShadowSplitSpheres0, _CascadeShadowSplitSpheres1, _CascadeShadowSplitSpheres2, _CascadeShadowSplitSpheres3;
            float4 _CascadeShadowSplitSphereRadii, _MainLightShadowParams;
            float4x4 _FogLightCookieMatrix;
            float4 _FogLightPos, _FogLightDir, _FogLightCone, _FogLightCookieInfo, _FogLightColor;
            float2 _BakeWorldMin, _BakeWorldMax;
            float _FogFloor, _FogHeight, _UseZones;
            int _AreaCount;

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float ShadowTap(int2 texel, int2 last, float depth)
            {
                float stored = LOAD_TEXTURE2D_LOD(_MainLightShadowmapTexture, clamp(texel, 0, last), 0).r;
                #if defined(UNITY_REVERSED_Z)
                    return depth >= stored ? 1.0 : 0.0;
                #else
                    return depth <= stored ? 1.0 : 0.0;
                #endif
            }

            float SunShadow(float3 worldPos)
            {
                int cascade = 0;
                if (_FogLightCookieInfo.z > 1.5)
                {
                    float3 d0 = worldPos - _CascadeShadowSplitSpheres0.xyz;
                    float3 d1 = worldPos - _CascadeShadowSplitSpheres1.xyz;
                    float3 d2 = worldPos - _CascadeShadowSplitSpheres2.xyz;
                    float3 d3 = worldPos - _CascadeShadowSplitSpheres3.xyz;
                    float4 inside = float4(dot(d0, d0), dot(d1, d1), dot(d2, d2), dot(d3, d3)) < _CascadeShadowSplitSphereRadii ? 1.0 : 0.0;
                    inside.yzw = saturate(inside.yzw - inside.xyz);
                    cascade = (int)(4.5 - dot(inside, float4(4.0, 3.0, 2.0, 1.0)));
                }

                float3 coord = mul(_MainLightWorldToShadow[cascade], float4(worldPos, 1.0)).xyz;
                if (coord.z <= 0.0 || coord.z >= 1.0) return 1.0;

                float2 size;
                _MainLightShadowmapTexture.GetDimensions(size.x, size.y);
                int2 last = (int2)size - 1;
                float2 texel = coord.xy * size - 0.5;
                int2 cell = (int2)floor(texel);
                float2 f = texel - (float2)cell;
                float lit = 0.0;
                [unroll]
                for (int y = -1; y <= 2; y++)
                {
                    float wy = y < 0 ? 1.0 - f.y : (y > 1 ? f.y : 1.0);
                    [unroll]
                    for (int x = -1; x <= 2; x++)
                    {
                        float wx = x < 0 ? 1.0 - f.x : (x > 1 ? f.x : 1.0);
                        lit += ShadowTap(cell + int2(x, y), last, coord.z) * wx * wy;
                    }
                }
                lit /= 9.0;

                float3 toCamera = worldPos - _WorldSpaceCameraPos;
                float fade = saturate(dot(toCamera, toCamera) * _MainLightShadowParams.z + _MainLightShadowParams.w);
                return lerp(1.0, lerp(lit, 1.0, fade), _MainLightShadowParams.x);
            }

            float CookieLevel(float4 cookie)
            {
                return _FogLightCookieInfo.y > 0.5 ? cookie.a : max(cookie.r, max(cookie.g, cookie.b));
            }

            float4 LightFrag(Varyings IN) : SV_Target
            {
                float2 worldXZ = lerp(_BakeWorldMin, _BakeWorldMax, IN.uv);
                float ground = _FogFloor;
                float height = max(_FogHeight, 0.05);
                bool warped = _UseRelief > 0.5;
                if (_UseZones > 0.5)
                {
                    float2 mapSize;
                    _ZoneMapTex.GetDimensions(mapSize.x, mapSize.y);
                    float4 zone = LOAD_TEXTURE2D_LOD(_ZoneMapTex, clamp((int2)(IN.uv * mapSize), 0, (int2)mapSize - 1), 0);
                    if (_AreaCount < 1) return float4(0.0, 0.0, 0.0, 0.0);
                    ground += zone.b * height;
                    height = max((zone.g - zone.b) * height, 0.05);
                }
                if (warped) ground += FogReliefShift(worldXZ);

                float3 p = float3(worldXZ.x, ground + min(height * 0.4, 1.0), worldXZ.y);
                float level = _FogLightDir.w;
                float kind = _FogLightPos.w;
                bool hasCookie = _FogLightCookieInfo.x > 0.5;

                if (kind < 0.5)
                {
                    if (hasCookie)
                    {
                        float2 cookieUV = mul(_FogLightCookieMatrix, float4(p, 1.0)).xy * 0.5 + 0.5;
                        level *= CookieLevel(SAMPLE_TEXTURE2D_LOD(_FogLightCookie, sampler_FogLightCookie, cookieUV, 0));
                    }
                    if (_FogLightCookieInfo.z > 0.5) level *= SunShadow(p);
                    return float4(0.0, 0.0, 0.0, level);
                }

                float3 toLight = _FogLightPos.xyz - p;
                float distSq = max(dot(toLight, toLight), 0.01);
                float window = saturate(1.0 - pow(distSq * _FogLightCone.x, 2.0));
                level *= window * window / distSq;
                float3 local = mul(_FogLightCookieMatrix, float4(p, 1.0)).xyz;

                if (kind < 1.5)
                {
                    float angle = saturate((dot(-toLight * rsqrt(distSq), _FogLightDir.xyz) - _FogLightCone.y) * _FogLightCone.z);
                    level *= angle * angle;
                    if (hasCookie)
                    {
                        float w = mul(_FogLightCookieMatrix, float4(p, 1.0)).w;
                        float2 cookieUV = saturate(local.xy / max(w, 0.001) * 0.5 + 0.5);
                        level *= CookieLevel(SAMPLE_TEXTURE2D_LOD(_FogLightCookie, sampler_FogLightCookie, cookieUV, 0));
                    }
                }
                else if (hasCookie)
                {
                    level *= CookieLevel(SAMPLE_TEXTURECUBE_LOD(_FogLightCookieCube, sampler_FogLightCookieCube, local, 0));
                }
                return float4(_FogLightColor.rgb * level, level);
            }
            ENDHLSL
        }
        Pass
        {
            Name "FogWallMerge"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment WallMergeFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #define MAX_MOVING_WALLS 16

            TEXTURE2D(_WallBaseTex);
            SAMPLER(sampler_WallBaseTex);
            float4 _WallBaseRect, _WallDecode;
            float _UseWallBase;
            float2 _BakeWorldMin, _BakeWorldMax;
            float4 _MovingWallPos[MAX_MOVING_WALLS], _MovingWallSize[MAX_MOVING_WALLS], _MovingWallMotion[MAX_MOVING_WALLS];
            int _MovingWallCount;

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float4 WallMergeFrag(Varyings IN) : SV_Target
            {
                float2 worldXZ = lerp(_BakeWorldMin, _BakeWorldMax, IN.uv);
                float2 baseUV = (worldXZ - _WallBaseRect.xy) * _WallBaseRect.zw;
                float2 edge = min(baseUV, 1.0 - baseUV);
                float2 fixedWall = SAMPLE_TEXTURE2D_LOD(_WallBaseTex, sampler_WallBaseTex, saturate(baseUV), 0).rg;
                float4 result = _UseWallBase > 0.5 && min(edge.x, edge.y) > 0.0 ? float4(fixedWall, 0.0, 0.0) : float4(1.0, 0.0, 0.0, 0.0);

                for (int i = 0; i < _MovingWallCount; i++)
                {
                    float2 offset = worldXZ - _MovingWallPos[i].xy;
                    float2 axis = _MovingWallPos[i].zw;
                    float2 outside = abs(float2(dot(offset, axis), dot(offset, float2(-axis.y, axis.x)))) - _MovingWallSize[i].xy;
                    float gap = length(max(outside, 0.0)) + min(max(outside.x, outside.y), 0.0);
                    float encoded = saturate(gap / _WallDecode.x * 0.5 + 0.5);
                    if (encoded < result.r) result.rg = float2(encoded, _MovingWallSize[i].z / _WallDecode.y);

                    float reach = max(gap, 0.0) / 0.7;
                    float2 speed = _MovingWallMotion[i].xy + _MovingWallMotion[i].z * float2(offset.y, -offset.x);
                    speed *= exp(-reach * reach) * smoothstep(0.02, 0.15, length(speed));
                    if (dot(speed, speed) > dot(result.ba, result.ba)) result.ba = speed;
                }
                return result;
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogPaintMerge"
            ZWrite Off ZTest Always Cull Off
            Blend One One, Zero SrcAlpha
            BlendOp Max, Add
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment PaintMergeFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_PaintMaskTex);
            SAMPLER(sampler_PaintMaskTex);
            float _PaintLayerStrength;
            #define FOG_PAINT_UNSET 0.97
            #define FOG_PAINT_DENSITY_SCALE (255.0 / 80.0)

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float4 PaintMergeFrag(Varyings IN) : SV_Target
            {
                float4 paint = SAMPLE_TEXTURE2D_LOD(_PaintMaskTex, sampler_PaintMaskTex, IN.uv, 0);
                float density = paint.a > FOG_PAINT_UNSET ? 1.0 : paint.a * FOG_PAINT_DENSITY_SCALE;
                return float4(paint.rrr * _PaintLayerStrength, lerp(1.0, density, _PaintLayerStrength));
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogZoneTint"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ZoneTintFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FogZoneShapes.hlsl"
            #include "FogPaintZone.hlsl"

            float4 _ZoneTint[FOG_MAX_ZONES];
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

            float4 ZoneTintFrag(Varyings IN) : SV_Target
            {
                float2 worldXZ = lerp(_BakeWorldMin, _BakeWorldMax, IN.uv);
                float4 blended = float4(0.0, 0.0, 0.0, 0.0);
                float4 nearest = float4(0.0, 0.0, 0.0, 0.0);
                float weightSum = 0.0;
                float nearestDist = 1e10;

                for (int i = 0; i < _ZoneCount; i++)
                {
                    float sd = FogZoneDistance(i, worldXZ);
                    float ramp = _ZoneHeights[i].w > 0.0 ? 0.02 : max(_ZoneExtent[i].w, 0.02);
                    float w = FogZoneInfluence(sd, ramp);
                    float4 tint = float4(_ZoneTint[i].rgb * _ZoneTint[i].a, _ZoneTint[i].a);
                    blended += tint * w;
                    weightSum += w;
                    if (sd < nearestDist)
                    {
                        nearestDist = sd;
                        nearest = tint;
                    }
                }
                if (_PaintZone > 0.5) weightSum += FogPaintInfluence(worldXZ, FogPaintMask(worldXZ));
                return weightSum > 0.001 ? blended / weightSum : nearest;
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogPaintTint"
            ZWrite Off ZTest Always Cull Off Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment PaintTintFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_PaintColorTex);
            SAMPLER(sampler_PaintColorTex);
            float2 _PaintWorldMin, _PaintWorldMax;
            float2 _BakeWorldMin, _BakeWorldMax;
            float _PaintLayerStrength, _PaintColorSoftness;
            #define FOG_COLOR_TAPS 24

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float4 PaintColorAt(float2 worldXZ)
            {
                float2 uv = (worldXZ - _PaintWorldMin) / max(_PaintWorldMax - _PaintWorldMin, float2(0.001, 0.001));
                float2 edge = min(uv, 1.0 - uv);
                float4 color = SAMPLE_TEXTURE2D_LOD(_PaintColorTex, sampler_PaintColorTex, saturate(uv), 0);
                color.rgb *= color.a;
                return min(edge.x, edge.y) >= 0.0 ? color : float4(0.0, 0.0, 0.0, 0.0);
            }

            float4 PaintTintFrag(Varyings IN) : SV_Target
            {
                float2 worldXZ = lerp(_BakeWorldMin, _BakeWorldMax, IN.uv);
                float texel = (_BakeWorldMax.x - _BakeWorldMin.x) * abs(ddx(IN.uv.x));
                float radius = max(_PaintColorSoftness, texel * 0.75);
                float4 sum = PaintColorAt(worldXZ);
                float weightSum = 1.0;
                for (int i = 0; i < FOG_COLOR_TAPS; i++)
                {
                    float spread = ((float)i + 0.5) / (float)FOG_COLOR_TAPS;
                    float turn = (float)i * 2.39996323;
                    float w = exp(-spread * 2.0);
                    sum += PaintColorAt(worldXZ + float2(cos(turn), sin(turn)) * radius * sqrt(spread)) * w;
                    weightSum += w;
                }
                return sum / weightSum * _PaintLayerStrength;
            }
            ENDHLSL
        }
    }
}
