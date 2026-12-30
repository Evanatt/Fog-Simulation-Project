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

            TEXTURE2D(_DensityBuffer);
            SAMPLER(sampler_DensityBuffer);
            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            TEXTURE2D(_ZoneMapTex);
            SAMPLER(sampler_ZoneMapTex);
            TEXTURE2D(_BoundaryMaskTex);
            SAMPLER(sampler_BoundaryMaskTex);
            TEXTURE2D(_PaintMaskTex);
            SAMPLER(sampler_PaintMaskTex);

            float _Time_Fog, _WindSpeed, _RecoveryRate, _DeltaTime;
            float2 _WindDir, _SimCenterDeltaUV;
            float2 _FogWorldMin, _FogWorldMax;
            float2 _PaintWorldMin, _PaintWorldMax;
            float _UseZones, _UseBoundaryMask, _UsePaintMask;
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

            float SampleAreaMaxDensity(float2 uv)
            {
                float maxD = 1.0;
                if (_UseZones > 0.5)
                {
                    float4 zm = SAMPLE_TEXTURE2D_LOD(_ZoneMapTex, sampler_ZoneMapTex, uv, 0);
                    maxD *= saturate(zm.a);
                }
                if (_UseBoundaryMask > 0.5)
                {
                    float bm = SAMPLE_TEXTURE2D_LOD(_BoundaryMaskTex, sampler_BoundaryMaskTex, uv, 0).r;
                    maxD *= saturate(bm);
                }
                if (_UsePaintMask > 0.5)
                {
                    float2 worldXZ = lerp(_FogWorldMin, _FogWorldMax, uv);
                    float2 pRange = max(_PaintWorldMax - _PaintWorldMin, float2(0.001, 0.001));
                    float2 pUV = (worldXZ - _PaintWorldMin) / pRange;
                    float pm = (pUV.x >= 0.0 && pUV.x <= 1.0 && pUV.y >= 0.0 && pUV.y <= 1.0)
                        ? SAMPLE_TEXTURE2D_LOD(_PaintMaskTex, sampler_PaintMaskTex, pUV, 0).r
                        : 0.0;
                    maxD *= saturate(pm);
                }
                return maxD;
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

            float4 SimFrag(Varyings IN) : SV_Target
            {
                if (_ResetFrame > 0.5)
                {
                    float initD = SampleAreaMaxDensity(IN.uv);
                    return float4(0.0, 0.0, initD, 0.0);
                }

                float2 uv = IN.uv;
                float dt = max(_DeltaTime, 0.001);
                float2 baseUV = uv + _SimCenterDeltaUV;

                float2 vel = SampleVelWorldLocked(uv);
                float2 windVel = _WindDir * _WindSpeed * 0.004;

                float4 advected = SampleDensityBicubic(baseUV - (vel + windVel) * dt);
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

                    float heightMod = (si == 0) ? _PlayerHeightFactor : 1.0;
                    float clearStrength = sp.w * grounded * (0.5 + 0.5 * moveGate) * heightMod;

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

                        float ringDist = (d - waveR) / max(ringThickness, 0.002);
                        float ringMask = exp(-(ringDist * ringDist));
                        float rimToAdd = ringMask * _JumpShockwave * dt * 7.0;
                        rim = saturate(rim + rimToAdd * (1.0 - saturate(rim * 1.5)));
                    }
                }

                float ob = IsObstacle(uv);
                vel = lerp(vel, float2(0, 0), ob);
                density = lerp(density, 0.0, ob);
                rim = lerp(rim, 0.0, ob);

                float maxD = SampleAreaMaxDensity(uv);
                float idle = 1.0 - smoothstep(0.02, 0.35, _PlayerSpeed);
                density = lerp(density, maxD, saturate(_RecoveryRate * (1.0 + idle * 1.0) * dt));
                density = min(density, maxD);

                rim *= exp(-3.0 * dt) * saturate(maxD);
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

            TEXTURE2D(_DensityBuffer);
            SAMPLER(sampler_DensityBuffer);
            TEXTURE2D(_FogNoiseTex);
            SAMPLER(sampler_FogNoiseTex);
            TEXTURE2D(_HeightMapTex);
            SAMPLER(sampler_HeightMapTex);
            TEXTURE2D(_FogCurveTex);
            SAMPLER(sampler_FogCurveTex);
            TEXTURE2D(_DensityUpper);
            SAMPLER(sampler_DensityUpper);
            TEXTURE2D(_ZoneMapTex);
            SAMPLER(sampler_ZoneMapTex);
            TEXTURE2D(_BoundaryMaskTex);
            SAMPLER(sampler_BoundaryMaskTex);
            TEXTURE2D(_PaintMaskTex);
            SAMPLER(sampler_PaintMaskTex);

            float _UpperLayerStrength, _LayerBlendLow, _LayerBlendHigh;
            float _CurlStrength;
            float4 _FogColor;
            float _FogDensityGlobal, _FogContrast, _FogSoftEdge, _WakeRimStrength, _FogFloor, _FogHeight, _FogHeightFalloff;
            float _Time_Fog, _WindSpeed, _NoiseScale, _NoiseScale2, _NoiseTiling, _NoiseDistortion;
            float2 _WindDir, _FogWorldMin, _FogWorldMax;
            float _UseHeightMap, _UseTerrainFog;
            float2 _HeightMapWorldMin, _HeightMapWorldSize;
            float _HeightMapMinOff, _HeightMapMaxOff;
            float _WindowFadeContrast;
            float _FogFarDistance, _FogNearDistance;
            float _FogThreshold;

            float _UseZones, _ZonesMaxY;
            float _UseBoundaryMask;
            float _UsePaintMask;
            float2 _PaintWorldMin, _PaintWorldMax;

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

            float SampleWispy(float2 worldXZ, float2 simVel, bool highDetail)
            {
                float baseScale = _NoiseTiling * 0.025;
                float t = _Time_Fog * _WindSpeed * 0.04;

                if (_UseNoiseTex < 0.5)
                {
                    float2 uvF = worldXZ * baseScale + float2(t, 0);
                    if (!highDetail) return saturate(FBM2(uvF * 0.5) * 0.6 + 0.2);
                    return saturate(FBM2(uvF) * 0.55 + 0.45);
                }

                float2 wq = worldXZ * baseScale * 0.5 + float2(t * 0.4, -t * 0.3);
                float wx = SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, wq, 0).r - 0.5;
                float wy = SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, wq + 0.37, 0).r - 0.5;
                float2 warp = float2(wx, wy) * _CurlStrength * 0.15;

                float oct = 1.0 + _NoiseScale * 0.5;
                float2 w = normalize(_WindDir + float2(1e-5, 0));
                float2 dirL = w;
                float2 dirM = float2(-0.7071 * w.x + 0.7071 * w.y, -0.7071 * w.x - 0.7071 * w.y);
                float2 dirS = float2(0.7071 * w.x - 0.7071 * w.y, 0.7071 * w.x + 0.7071 * w.y);

                float2 uvLarge = worldXZ * baseScale + dirL * t + warp;
                float large = SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, uvLarge, 0).r;
                if (!highDetail) return saturate(large * 0.75 + 0.15);

                float2 uvMedium = worldXZ * (baseScale * oct) + dirM * t + warp * 0.8;
                float medium = SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, uvMedium, 0).r;

                float2 uvSmall = worldXZ * (baseScale * oct * oct) + dirS * t + warp * 1.2;
                float small = SAMPLE_TEXTURE2D_LOD(_FogNoiseTex, sampler_FogNoiseTex, uvSmall, 0).r;

                return saturate(large * 0.10 + medium * 0.60 + small * 0.30);
            }

            float4 CompFrag(Varyings IN) : SV_Target
            {
                float2 screenUV = IN.uv;
                float rawDepth = SampleSceneDepth(screenUV);
                if (!isfinite(rawDepth)) return float4(0, 0, 0, 0);
                #if defined(UNITY_REVERSED_Z)
                    bool isSky = rawDepth <= 0.0001;
                #else
                    bool isSky = rawDepth >= 0.9999;
                #endif
                if (isSky) return float4(0, 0, 0, 0);

                float3 worldPos = ComputeWorldSpacePosition(screenUV, rawDepth, UNITY_MATRIX_I_VP);
                float3 rayOrigin = _WorldSpaceCameraPos;
                float3 rayVec = worldPos - rayOrigin;
                float sceneDist = length(rayVec);
                float3 rayDir = rayVec / max(sceneDist, 0.0001);

                if (_FogFarDistance > 0.0 && sceneDist > _FogFarDistance)
                    return float4(0, 0, 0, 0);

                float baseFogTop = _FogFloor + max(_FogHeight, 0.05);
                float fogTop = _UseZones > 0.5 ? max(baseFogTop, _ZonesMaxY) : baseFogTop;
                float terrainY = clamp(worldPos.y, _FogFloor, fogTop);
                float yMin = lerp(_FogFloor, terrainY, _UseTerrainFog);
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
                float tStart0 = max(tSlabMin, 0.0);
                float tEnd0 = min(tSlabMax, sceneDist);
                if (tEnd0 - tStart0 <= 0.0001) return float4(0, 0, 0, 0);

                float heightOffset = 0.0;
                float heightMaskMod = 1.0;
                if (_UseHeightMap > 0.5)
                {
                    float3 probePos = rayOrigin + rayDir * lerp(tStart0, tEnd0, 0.35);
                    float2 hmUV = (probePos.xz - _HeightMapWorldMin) / _HeightMapWorldSize;
                    if (hmUV.x >= 0.0 && hmUV.x <= 1.0 && hmUV.y >= 0.0 && hmUV.y <= 1.0)
                    {
                        float hm = SAMPLE_TEXTURE2D_LOD(_HeightMapTex, sampler_HeightMapTex, hmUV, 0).r;
                        heightOffset = lerp(_HeightMapMinOff, _HeightMapMaxOff, hm);
                        float hmNormalized = saturate((hm - 0.5) / 0.5);
                        heightMaskMod = pow(hmNormalized, 2.5);
                    }
                }
                yMax = max(yMax + heightOffset, yMin + 0.05);

                float tSlabMin2, tSlabMax2;
                if (abs(rayDir.y) > 0.0001)
                {
                    float t0 = (yMin - rayOrigin.y) / rayDir.y;
                    float t1 = (yMax - rayOrigin.y) / rayDir.y;
                    tSlabMin2 = min(t0, t1);
                    tSlabMax2 = max(t0, t1);
                }
                else
                {
                    bool inside = (rayOrigin.y >= yMin && rayOrigin.y <= yMax);
                    tSlabMin2 = inside ? 0.0 : 1.0;
                    tSlabMax2 = inside ? sceneDist : 0.0;
                }
                float tStart = max(tSlabMin2, 0.0);
                float tEnd = min(tSlabMax2, sceneDist);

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

                pathLen = min(pathLen, (float)sampleCount * desiredStep);
                float stepLen = pathLen / (float)sampleCount;
                bool highDetailNoise = (sampleCount >= 4);

                float jitter = InterleavedGradientNoise(IN.posCS.xy);

                float3 midPos = rayOrigin + rayDir * ((tStart + tEnd) * 0.5);
                float2 range = max(_FogWorldMax - _FogWorldMin, float2(0.001, 0.001));
                float2 paintRange = max(_PaintWorldMax - _PaintWorldMin, float2(0.001, 0.001));
                float2 lightDirXZ = normalize(_MainLightPosition.xz + float2(0.0001, 0.0001));

                float transmittance = 1.0;
                float3 accumColor = float3(0.0, 0.0, 0.0);

                [loop]
                for (int i = 0; i < sampleCount; i++)
                {
                    float t = tStart + ((float)i + jitter) * stepLen;
                    if (t >= sceneDist) break;

                    float3 samplePos = rayOrigin + rayDir * t;
                    float2 parallaxXZ = lerp(midPos.xz, samplePos.xz, _ParallaxStrength);

                    float2 fogUV0 = (parallaxXZ - _FogWorldMin) / range;
                    float2 clampedUV0 = saturate(fogUV0);
                    bool insideWindow = (fogUV0.x >= 0.0 && fogUV0.x <= 1.0 && fogUV0.y >= 0.0 && fogUV0.y <= 1.0);

                    float areaMask = 1.0;
                    float zoneDensityMul = 1.0;
                    float localTop = baseFogTop;

                    if (_UseZones > 0.5)
                    {
                        if (!insideWindow) continue;
                        float4 zm = SAMPLE_TEXTURE2D_LOD(_ZoneMapTex, sampler_ZoneMapTex, clampedUV0, 0);
                        areaMask *= saturate(zm.a);
                        zoneDensityMul = max(zm.r, 0.0);
                        localTop = _FogFloor + max(zm.g * max(_FogHeight, 0.05), 0.05);
                    }

                    if (_UseBoundaryMask > 0.5)
                    {
                        if (!insideWindow) continue;
                        float bm = SAMPLE_TEXTURE2D_LOD(_BoundaryMaskTex, sampler_BoundaryMaskTex, clampedUV0, 0).r;
                        areaMask *= saturate(bm);
                    }

                    if (_UsePaintMask > 0.5)
                    {
                        float2 pUV = (parallaxXZ - _PaintWorldMin) / paintRange;
                        float pm = (pUV.x >= 0.0 && pUV.x <= 1.0 && pUV.y >= 0.0 && pUV.y <= 1.0)
                            ? SAMPLE_TEXTURE2D_LOD(_PaintMaskTex, sampler_PaintMaskTex, pUV, 0).r
                            : 0.0;
                        areaMask *= saturate(pm);
                    }

                    if (areaMask <= 0.001) continue;

                    float colDens = 1.0;
                    if (insideWindow)
                    {
                        colDens = SAMPLE_TEXTURE2D_LOD(_DensityBuffer, sampler_DensityBuffer, clampedUV0, 0).b;
                        if (!isfinite(colDens)) colDens = 1.0;
                    }
                    float localFogHeight = max(localTop - yMin, 0.05);
                    float colTop = lerp(localTop, yMin + colDens * localFogHeight, _HeightFromDensity);
                    if (samplePos.y > colTop) continue;

                    float colSpan = max(colTop - yMin, 0.05);
                    float heightNorm = saturate((samplePos.y - yMin) / colSpan);
                    float heightCurve;
                    if (_HeightFalloffMode < 0.5)
                        heightCurve = exp(-heightNorm * _FogHeightFalloff) * saturate(1.0 - heightNorm * heightNorm);
                    else
                        heightCurve = pow(saturate(sin(heightNorm * 3.14159265)), _FogHeightFalloff);
                    heightCurve *= heightMaskMod;
                    if (heightCurve <= 0.001) continue;

                    float2 fogUV = fogUV0;
                    float2 edgeDist = min(fogUV, 1.0 - fogUV);
                    float rawFade = min(edgeDist.x, edgeDist.y) / 0.08;
                    float windowFade = saturate(1.0 - exp(-rawFade * max(_WindowFadeContrast, 0.01)));
                    float2 clampedUV = clampedUV0;

                    float2 simVel = float2(0.0, 0.0);
                    float simDensity = 1.0;
                    float simRim = 0.0;
                    if (insideWindow)
                    {
                        float4 sim = SAMPLE_TEXTURE2D_LOD(_DensityBuffer, sampler_DensityBuffer, clampedUV, 0);
                        if (!isfinite(sim.x) || !isfinite(sim.y) || !isfinite(sim.z) || !isfinite(sim.w))
                            sim = float4(0, 0, 1, 0);
                        simVel = sim.rg * windowFade;
                        simDensity = lerp(1.0, sim.b, windowFade);
                        simRim = sim.a * windowFade;

                        float upper = SAMPLE_TEXTURE2D_LOD(_DensityUpper, sampler_DensityUpper, clampedUV, 0).r;
                        upper = lerp(1.0, upper, windowFade);
                        float layerBlend = smoothstep(_LayerBlendLow, _LayerBlendHigh, heightNorm);
                        simDensity = lerp(simDensity, upper, layerBlend * _UpperLayerStrength);

                        if (_PlayerHeightFactor < 0.5)
                        {
                            float2 toPlayer = clampedUV - _PlayerUV;
                            float distToPlayer = length(toPlayer);
                            float playerMask = 1.0 - smoothstep(0.0, _PlayerRadius * 2.2, distToPlayer);
                            simRim = lerp(simRim, 0.0, playerMask);
                        }

                        float2 toP = fogUV - _PlayerUV;
                        float dP = length(toP);
                        float pMask = 1.0 - smoothstep(0.0, _PlayerRadius * 1.8, dP);
                        if (_PlayerHeightFactor >= 0.5)
                        {
                            float crater = lerp(0.2, 1.0, heightNorm);
                            float hole = 1.0 - simDensity;
                            simDensity = lerp(simDensity, simDensity * crater, pMask * hole);
                        }
                        else
                        {
                            simDensity = lerp(simDensity, 1.0, pMask);
                        }
                    }

                    float wispyNoise = SampleWispy(parallaxXZ, simVel, highDetailNoise);
                    float boostedDensity = simDensity * (1.0 + simRim * _WakeRimStrength * 0.6);
                    float combined = boostedDensity * lerp(0.455, 1.25, wispyNoise);
                    float shaped = SAMPLE_TEXTURE2D_LOD(_FogCurveTex, sampler_FogCurveTex, float2(saturate(combined), 0.5), 0).r;

                    float groundHit = (worldPos.y <= yMin + 0.2) ? 1.0 : 0.0;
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

                    float localDensity = shaped * heightCurve * depthFade * areaMask * zoneDensityMul * _FogDensityGlobal * max(_FogContrast, 0.01);

                    float angleFactor = lerp(1.0, pathLen / slabSpan, 0.3);
                    float stepOptical = localDensity * angleFactor / (float)sampleCount;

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
                if (_FogFarDistance > 0.0)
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

            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            TEXTURE2D(_SourcePressure);
            SAMPLER(sampler_SourcePressure);
            float2 _SimCenterDeltaUV;
            float _InvVelRes;
            float _DivergenceStrength, _PlayerHeightFactor, _PlayerRadius;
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
                    float heightMod = (si == 0) ? _PlayerHeightFactor : 1.0;
                    float clearStrength = sp.w * grounded * moveGate * heightMod;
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
                float2 uv = IN.uv;
                float dx = _InvVelRes;
                float vR = SampleVel(uv + float2(dx, 0)).x, vL = SampleVel(uv - float2(dx, 0)).x;
                float vU = SampleVel(uv + float2(0, dx)).y, vD = SampleVel(uv - float2(0, dx)).y;
                float div = 0.5 * (vR - vL + vU - vD);

                float2 pUV = uv + _SimCenterDeltaUV;
                float pC = SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, saturate(pUV)).r * 0.985;
                float2 du = float2(dx, 0), dv = float2(0, dx);
                float pR = IsObstacle(uv + du) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, saturate(pUV + du)).r * 0.985;
                float pL = IsObstacle(uv - du) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, saturate(pUV - du)).r * 0.985;
                float pU = IsObstacle(uv + dv) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, saturate(pUV + dv)).r * 0.985;
                float pD = IsObstacle(uv - dv) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, saturate(pUV - dv)).r * 0.985;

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
                float2 du = float2(dx, 0), dv = float2(0, dx);
                float pR = IsObstacle(uv + du) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, pUV + du).r;
                float pL = IsObstacle(uv - du) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, pUV - du).r;
                float pU = IsObstacle(uv + dv) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, pUV + dv).r;
                float pD = IsObstacle(uv - dv) ? pC : SAMPLE_TEXTURE2D(_SourcePressure, sampler_SourcePressure, pUV - dv).r;

                float2 gradP = float2(pR - pL, pU - pD) * 0.5;
                vel -= gradP;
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

                float2 windVel = _WindDir * _WindSpeed * 0.004;
                float2 vel = SampleVelWL(baseUV - (here + windVel) * dt);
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

            TEXTURE2D(_FogHalfTex);
            SAMPLER(sampler_FogHalfTex);
            float2 _HalfTexelSize;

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

            float4 UpscaleFrag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float2 t = _HalfTexelSize;
                float4 s = (
                    SAMPLE_TEXTURE2D(_FogHalfTex, sampler_FogHalfTex, uv + float2(-0.5, -0.5) * t) +
                    SAMPLE_TEXTURE2D(_FogHalfTex, sampler_FogHalfTex, uv + float2(0.5, -0.5) * t) +
                    SAMPLE_TEXTURE2D(_FogHalfTex, sampler_FogHalfTex, uv + float2(-0.5, 0.5) * t) +
                    SAMPLE_TEXTURE2D(_FogHalfTex, sampler_FogHalfTex, uv + float2(0.5, 0.5) * t)) * 0.25;
                float d = InterleavedGradientNoise(IN.posCS.xy);
                s.a = saturate(s.a + (d - 0.5) * 0.02);
                return s;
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

            TEXTURE2D(_VelocityBuffer);
            SAMPLER(sampler_VelocityBuffer);
            TEXTURE2D(_DensityUpper);
            SAMPLER(sampler_DensityUpper);
            TEXTURE2D(_ZoneMapTex);
            SAMPLER(sampler_ZoneMapTex);
            TEXTURE2D(_BoundaryMaskTex);
            SAMPLER(sampler_BoundaryMaskTex);
            TEXTURE2D(_PaintMaskTex);
            SAMPLER(sampler_PaintMaskTex);

            float _WindSpeed, _RecoveryRate, _DeltaTime, _ResetFrame;
            float2 _WindDir, _SimCenterDeltaUV;
            float2 _FogWorldMin, _FogWorldMax;
            float2 _PaintWorldMin, _PaintWorldMax;
            float _UseZones, _UseBoundaryMask, _UsePaintMask;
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

            float SampleAreaMax6(float2 uv)
            {
                float maxD = 1.0;
                if (_UseZones > 0.5)
                    maxD *= saturate(SAMPLE_TEXTURE2D_LOD(_ZoneMapTex, sampler_ZoneMapTex, uv, 0).a);
                if (_UseBoundaryMask > 0.5)
                    maxD *= saturate(SAMPLE_TEXTURE2D_LOD(_BoundaryMaskTex, sampler_BoundaryMaskTex, uv, 0).r);
                if (_UsePaintMask > 0.5)
                {
                    float2 worldXZ = lerp(_FogWorldMin, _FogWorldMax, uv);
                    float2 pRange = max(_PaintWorldMax - _PaintWorldMin, float2(0.001, 0.001));
                    float2 pUV = (worldXZ - _PaintWorldMin) / pRange;
                    float pm = (pUV.x >= 0.0 && pUV.x <= 1.0 && pUV.y >= 0.0 && pUV.y <= 1.0)
                        ? SAMPLE_TEXTURE2D_LOD(_PaintMaskTex, sampler_PaintMaskTex, pUV, 0).r
                        : 0.0;
                    maxD *= saturate(pm);
                }
                return maxD;
            }

            float IsObstacle6(float2 uv)
            {
                for (int i = 0; i < _ObstacleCount; i++)
                {
                    float2 o = _ObstaclePos[i].xy;
                    float r = max(_ObstaclePos[i].z, 0.002);
                    if (length(uv - o) < r) return 1.0;
                }
                return 0.0;
            }

            float DualLayerFrag(Varyings IN) : SV_Target
            {
                float maxD = SampleAreaMax6(IN.uv);
                if (_ResetFrame > 0.5) return maxD;

                float2 uv = IN.uv;
                float dt = max(_DeltaTime, 0.001);
                float2 baseUV = uv + _SimCenterDeltaUV;

                float2 vel = SampleVelWL6(uv);
                float2 windVel = _WindDir * _WindSpeed * 0.004;
                float2 velUp = (vel + windVel) * _UpperLayerShear;

                float density = SampleUpperBicubic(baseUV - velUp * dt);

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
                    float heightMod = (si == 0) ? _PlayerHeightFactor : 1.0;
                    float clearStrength = sp.w * grounded * (0.5 + 0.5 * moveGate) * heightMod;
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

                density = lerp(density, 0.0, IsObstacle6(uv));
                float idle = 1.0 - smoothstep(0.02, 0.35, _PlayerSpeed);
                density = lerp(density, maxD, saturate(_RecoveryRate * _UpperRecoveryMul * (1.0 + idle * 3.0) * dt));
                density = min(density, maxD);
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

            #define MAX_ZONES 32
            int _ZoneCount;
            float4 _ZonePosRad[MAX_ZONES];
            float4 _ZoneHeights[MAX_ZONES];
            float _FogFloor;
            float _FogHeight;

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
                float2 uv = IN.uv;
                float outDensity = 0.0;
                float outHeight = 0.0;
                float outId = 0.0;
                float outMask = 0.0;
                float bestW = 0.0;
                float safeFogHeight = max(_FogHeight, 0.05);

                for (int i = 0; i < _ZoneCount; i++)
                {
                    float2 zPos = _ZonePosRad[i].xy;
                    float zRad = max(_ZonePosRad[i].z, 0.001);
                    float zDens = _ZonePosRad[i].w;
                    float zMaxY = _ZoneHeights[i].y;
                    float zId = _ZoneHeights[i].z;
                    float zSoft = max(_ZoneHeights[i].w, zRad * 0.04);

                    float d = length(uv - zPos);
                    float m = 1.0 - smoothstep(max(zRad - zSoft, 0.0), zRad, d);
                    if (m > 0.001)
                    {
                        outMask = max(outMask, m);
                        if (m > bestW || (abs(m - bestW) < 0.001 && zDens > outDensity))
                        {
                            bestW = m;
                            outDensity = zDens;
                            outHeight = max(zMaxY - _FogFloor, 0.05) / safeFogHeight;
                            outId = zId;
                        }
                    }
                }
                return float4(outDensity, outHeight, outId, outMask);
            }
            ENDHLSL
        }

        Pass
        {
            Name "FogBoundaryBake"
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment BoundaryBakeFrag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define MAX_BOUNDARIES 32
            int _BoundaryCount;
            float4 _BoundaryData[MAX_BOUNDARIES];
            float4 _BoundaryRot[MAX_BOUNDARIES];

            struct Attributes { uint vertexID : SV_VertexID; };
            struct Varyings { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.posCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
                OUT.uv = GetFullScreenTriangleTexCoord(IN.vertexID);
                return OUT;
            }

            float BoundaryBakeFrag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float mask = 0.0;

                for (int i = 0; i < _BoundaryCount; i++)
                {
                    float4 bd = _BoundaryData[i];
                    float4 br = _BoundaryRot[i];
                    float2 p = uv - bd.xy;
                    float sd;

                    if (br.z > 0.5)
                    {
                        sd = length(p) - bd.z;
                    }
                    else
                    {
                        float2 lp = float2(p.x * br.x - p.y * br.y, p.x * br.y + p.y * br.x);
                        float2 q = abs(lp) - bd.zw;
                        sd = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0);
                    }

                    float falloff = max(br.w, 0.002);
                    float m = 1.0 - smoothstep(-falloff, 0.0, sd);
                    mask = max(mask, m);
                }
                return saturate(mask);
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

            float PaintSmoothFrag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float2 t = _PaintTexelSize.xy;
                float sigma = max(_PaintSmoothRadius, 0.5);
                float invTwoSigmaSq = 1.0 / (2.0 * sigma * sigma);

                float sum = 0.0;
                float wSum = 0.0;

                for (int oy = -2; oy <= 2; oy++)
                {
                    for (int ox = -2; ox <= 2; ox++)
                    {
                        float d2 = (float)(ox * ox + oy * oy);
                        float w = exp(-d2 * invTwoSigmaSq);
                        float s = SAMPLE_TEXTURE2D_LOD(_PaintMaskTex, sampler_PaintMaskTex, saturate(uv + float2(ox, oy) * t * sigma), 0).r;
                        sum += s * w;
                        wSum += w;
                    }
                }
                return saturate(sum / max(wSum, 0.0001));
            }
            ENDHLSL
        }
    }
}
