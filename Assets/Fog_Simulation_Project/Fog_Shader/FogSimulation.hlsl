// =============================================================================
// FogSimulation.hlsl  –  Pure Math Library (no Unity texture macros)
// Unity 6 / URP 17 (6000.0.x)
//
// This file contains ONLY math utilities: hash, noise, curl, geometry helpers.
// All texture sampling is done directly in the shader passes (FogSimulation.shader)
// where textures are already declared as globals, so TEXTURE2D_PARAM/ARGS are
// References:
//   Jos Stam, "Stable Fluids", SIGGRAPH 1999
//   Jos Stam, "Real-Time Fluid Dynamics for Games", GDC 2003
//   Robert Bridson et al., "Curl-Noise for Procedural Fluid Flow", SIGGRAPH 2007
//   Ronald Fedkiw, Jos Stam, H.W. Jensen, "Visual Simulation of Smoke", 2001

#ifndef FOG_SIMULATION_HLSL
#define FOG_SIMULATION_HLSL

// ----------------------------------------------------------------------------
// Hash / Value Noise
// ----------------------------------------------------------------------------

float Hash12(float2 p)
{
    float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}


float ValueNoise(float2 uv)
{
    float2 i = floor(uv);
    float2 f = frac(uv);
    float2 u = f * f * (3.0 - 2.0 * f); 

    float a = Hash12(i + float2(0.0, 0.0));
    float b = Hash12(i + float2(1.0, 0.0));
    float c = Hash12(i + float2(0.0, 1.0));
    float d = Hash12(i + float2(1.0, 1.0));

    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}


float FBM(float2 uv)
{
    float v = 0.0;
    v += 0.5000 * ValueNoise(uv * 1.0);
    v += 0.2500 * ValueNoise(uv * 2.1);
    v += 0.1250 * ValueNoise(uv * 4.41);
    v += 0.0625 * ValueNoise(uv * 9.261);
    return v;
}

// Fast 2-octave FBM for multi-sample raymarching
float FBM2(float2 uv)
{
    return 0.6667 * ValueNoise(uv) + 0.3333 * ValueNoise(uv * 2.15);
}

float2 CurlNoise2D(float2 uv, float eps)
{
    float n1 = FBM(uv + float2(0.0,  eps));
    float n2 = FBM(uv - float2(0.0,  eps));
    float n3 = FBM(uv + float2(eps,  0.0));
    float n4 = FBM(uv - float2(eps,  0.0));

    float dPdy = (n1 - n2) / (2.0 * eps);
    float dPdx = (n3 - n4) / (2.0 * eps);

    return float2(dPdy, -dPdx);  
}

float2 PlayerVelocityField(
    float2 fogUV,
    float2 playerUV,
    float  playerSpeed,
    float  displacementRadius,
    float  displacementStrength)
{
    float2 toPlayer = playerUV - fogUV;
    float  dist     = length(toPlayer) + 0.0001;
    float  r        = max(displacementRadius, 0.001);
    float  falloff  = saturate(1.0 - dist / r);
    falloff *= falloff;                           

    float2 dir = -normalize(toPlayer);           
    return dir * falloff * playerSpeed * displacementStrength;
}


float HeightFalloff(float worldY, float fogFloor, float fogHeight, float falloffSharpness)
{
    float t = saturate((worldY - fogFloor) / max(fogHeight, 0.001));
    return pow(saturate(1.0 - t), falloffSharpness);
}

float ProceduralDensity(float2 uv, float time, float2 windDir, float windSpeed,
                        float noiseScale, float noiseScale2)
{
    float2 uv2  = uv * noiseScale  + windDir * windSpeed * time * 0.03;
    float  fbm1 = FBM(uv2);

    float2 uv3  = uv * noiseScale2 + windDir * windSpeed * time * 0.07 + float2(1.3, 0.7);
    float  fbm2 = FBM(uv3);

    return saturate(fbm1 * 0.6 + fbm2 * 0.4);
}

float ComputeFogAlpha(float baseDensity, float heightFalloffMask,
float fogDensityGlobal, float fogContrast)
{
    float opticalDepth = baseDensity * heightFalloffMask * fogDensityGlobal * max(fogContrast, 0.01);
    return 1.0 - exp(-opticalDepth);
}


float4 CatmullRomWeights(float t)
{
    float t2 = t * t;
    float t3 = t2 * t;
    return float4(
        -0.5 * t3 + t2 - 0.5 * t,
         1.5 * t3 - 2.5 * t2 + 1.0,
        -1.5 * t3 + 2.0 * t2 + 0.5 * t,
         0.5 * t3 - 0.5 * t2
    );
}

#endif 
