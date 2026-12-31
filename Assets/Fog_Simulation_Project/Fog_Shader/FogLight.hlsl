#ifndef FOG_LIGHT_HLSL
#define FOG_LIGHT_HLSL

TEXTURE2D(_FogLightTex);
SAMPLER(sampler_FogLightTex);
float _LightInfluence, _LightThicken, _LightThreshold, _LightFull;

float FogLightFactor(float2 uv)
{
    if (_LightInfluence < 0.001) return 1.0;
    float exposure = SAMPLE_TEXTURE2D_LOD(_FogLightTex, sampler_FogLightTex, uv, 0).a;
    float lit = smoothstep(_LightThreshold, max(_LightFull, _LightThreshold + 0.01), exposure);
    return 1.0 - _LightInfluence * (_LightThicken > 0.5 ? 1.0 - lit : lit);
}

#endif
