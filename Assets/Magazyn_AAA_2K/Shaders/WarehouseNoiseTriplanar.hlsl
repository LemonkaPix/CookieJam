#ifndef SEIKO_WAREHOUSE_NOISE_TRIPLANAR_INCLUDED
#define SEIKO_WAREHOUSE_NOISE_TRIPLANAR_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

// Fast 3D hash and smooth value noise (matches Blender world-space organic weathering & puddles)
float wh_hash31(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

float wh_noise3D(float3 p)
{
    float3 i = floor(p);
    float3 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);

    float n000 = wh_hash31(i + float3(0, 0, 0));
    float n100 = wh_hash31(i + float3(1, 0, 0));
    float n010 = wh_hash31(i + float3(0, 1, 0));
    float n110 = wh_hash31(i + float3(1, 1, 0));
    float n001 = wh_hash31(i + float3(0, 0, 1));
    float n101 = wh_hash31(i + float3(1, 0, 1));
    float n011 = wh_hash31(i + float3(0, 1, 1));
    float n111 = wh_hash31(i + float3(1, 1, 1));

    float nx00 = lerp(n000, n100, f.x);
    float nx10 = lerp(n010, n110, f.x);
    float nx01 = lerp(n001, n101, f.x);
    float nx11 = lerp(n011, n111, f.x);

    float nxy0 = lerp(nx00, nx10, f.y);
    float nxy1 = lerp(nx01, nx11, f.y);

    return lerp(nxy0, nxy1, f.z);
}

float wh_fbm3D(float3 p, float roughness)
{
    float sum = 0.0;
    float amp = 0.5;
    float norm = 0.0;
    float freq = 1.0;
    [unroll]
    for (int i = 0; i < 5; i++)
    {
        sum += amp * wh_noise3D(p * freq);
        norm += amp;
        freq *= 2.03;
        amp *= roughness;
    }
    return sum / max(norm, 1e-4);
}

float wh_mapRange(float v, float inMin, float inMax, float outMin, float outMax)
{
    float t = saturate((v - inMin) / max(inMax - inMin, 1e-5));
    return lerp(outMin, outMax, t);
}

float3 wh_triplanarWeights(float3 normalWS, float sharpness)
{
    float3 w = pow(abs(normalWS) + 1e-4, sharpness);
    return w / (w.x + w.y + w.z);
}

half4 wh_sampleTriplanar(TEXTURE2D_PARAM(tex, samp), float3 posWS, float3 w, float scale)
{
    float2 uvX = posWS.zy * scale;
    float2 uvY = posWS.xz * scale;
    float2 uvZ = posWS.xy * scale;
    half4 cx = SAMPLE_TEXTURE2D(tex, samp, uvX);
    half4 cy = SAMPLE_TEXTURE2D(tex, samp, uvY);
    half4 cz = SAMPLE_TEXTURE2D(tex, samp, uvZ);
    return cx * w.x + cy * w.y + cz * w.z;
}

// Whiteout world-space triplanar normal blending (works cleanly even on photogrammetry scans without tangents!)
half3 wh_sampleTriplanarNormalWS(TEXTURE2D_PARAM(nrmTex, samp), float3 posWS, float3 normalWS, float3 w, float scale, float strength)
{
    float2 uvX = posWS.zy * scale;
    float2 uvY = posWS.xz * scale;
    float2 uvZ = posWS.xy * scale;

    half3 tnX = UnpackNormalScale(SAMPLE_TEXTURE2D(nrmTex, samp, uvX), strength);
    half3 tnY = UnpackNormalScale(SAMPLE_TEXTURE2D(nrmTex, samp, uvY), strength);
    half3 tnZ = UnpackNormalScale(SAMPLE_TEXTURE2D(nrmTex, samp, uvZ), strength);

    // Swizzle tangent normals into world space using Whiteout blend
    half3 nX = half3(tnX.z * sign(normalWS.x), tnX.y + normalWS.y, tnX.x + normalWS.z);
    half3 nY = half3(tnY.x + normalWS.x, tnY.z * sign(normalWS.y), tnY.y + normalWS.z);
    half3 nZ = half3(tnZ.x + normalWS.x, tnZ.y + normalWS.y, tnZ.z * sign(normalWS.z));

    return normalize(nX * w.x + nY * w.y + nZ * w.z);
}

// Physical Schlick Fresnel for water (IOR 1.333 -> F0 = 0.0204, boosted slightly at grazing angles for crisp puddle reflections)
half wh_waterFresnel(half3 normalWS, half3 viewDirWS)
{
    half NdotV = saturate(dot(normalWS, viewDirWS));
    half f0 = 0.06h;
    return f0 + (1.0h - f0) * pow(1.0h - NdotV, 4.0h);
}

#endif
