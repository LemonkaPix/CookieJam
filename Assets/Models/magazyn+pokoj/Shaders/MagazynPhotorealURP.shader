Shader "Custom/MagazynPhotorealURP"
{
    Properties
    {
        [Header(Height and Blending)]
        _GroundY ("Ground Y (meters)", Float) = 0.05
        _BrickHeight ("Cinderblock Height (meters)", Float) = 2.60
        _RustIntensity ("Rust Intensity", Range(0, 1)) = 0.35
        _BumpScale ("Normal Strength", Range(0, 2)) = 0.85

        [Header(Asphalt and Puddles)]
        _AsphaltCol ("Asphalt Albedo", 2D) = "gray" {}
        [Normal] _AsphaltNrm ("Asphalt Normal", 2D) = "bump" {}
        _PuddleThreshold ("Puddle Threshold", Range(0.3, 0.8)) = 0.56

        [Header(Lower Wall Cinderblock)]
        _CinderCol ("Cinderblock Albedo", 2D) = "gray" {}
        [Normal] _CinderNrm ("Cinderblock Normal", 2D) = "bump" {}
        _CinderRough ("Cinderblock Roughness", 2D) = "white" {}

        [Header(Upper Wall and Rust)]
        _WallCol ("Wall Albedo", 2D) = "gray" {}
        [Normal] _WallNrm ("Wall Normal", 2D) = "bump" {}
        _WallRough ("Wall Roughness", 2D) = "white" {}
        _RustCol ("Rust Albedo", 2D) = "gray" {}
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 positionWS  : TEXCOORD1;
                float3 normalWS    : TEXCOORD2;
                float4 tangentWS   : TEXCOORD3;
                float  fogFactor   : TEXCOORD4;
            };

            TEXTURE2D(_AsphaltCol);   SAMPLER(sampler_AsphaltCol);
            TEXTURE2D(_AsphaltNrm);   SAMPLER(sampler_AsphaltNrm);
            TEXTURE2D(_CinderCol);    SAMPLER(sampler_CinderCol);
            TEXTURE2D(_CinderNrm);    SAMPLER(sampler_CinderNrm);
            TEXTURE2D(_CinderRough);  SAMPLER(sampler_CinderRough);
            TEXTURE2D(_WallCol);      SAMPLER(sampler_WallCol);
            TEXTURE2D(_WallNrm);      SAMPLER(sampler_WallNrm);
            TEXTURE2D(_WallRough);    SAMPLER(sampler_WallRough);
            TEXTURE2D(_RustCol);      SAMPLER(sampler_RustCol);

            CBUFFER_START(UnityPerMaterial)
                float _GroundY;
                float _BrickHeight;
                float _RustIntensity;
                float _BumpScale;
                float _PuddleThreshold;
            CBUFFER_END

            // 3D value noise + FBM (matches Blender Noise Texture behavior)
            float hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float noise3D(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = hash31(i + float3(0, 0, 0));
                float n100 = hash31(i + float3(1, 0, 0));
                float n010 = hash31(i + float3(0, 1, 0));
                float n110 = hash31(i + float3(1, 1, 0));
                float n001 = hash31(i + float3(0, 0, 1));
                float n101 = hash31(i + float3(1, 0, 1));
                float n011 = hash31(i + float3(0, 1, 1));
                float n111 = hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);

                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);

                return lerp(nxy0, nxy1, f.z);
            }

            float fbm3D(float3 p, float roughness)
            {
                float value = 0.0;
                float amp = 0.5;
                float norm = 0.0;
                for (int i = 0; i < 4; i++)
                {
                    value += amp * noise3D(p);
                    norm += amp;
                    p = p * 2.03 + float3(17.1, 31.7, 13.3);
                    amp *= roughness;
                }
                return value / norm;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs nrmInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS   = nrmInputs.normalWS;
                output.tangentWS  = float4(nrmInputs.tangentWS, input.tangentOS.w);
                output.uv         = input.uv;
                output.fogFactor  = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 posWS = input.positionWS;
                float3 nrmWS = normalize(input.normalWS);
                float2 uv = input.uv;

                // Rotated & scaled UV for asphalt (17 deg, 1.35 scale)
                float c17 = 0.95630475;
                float s17 = 0.29237170;
                float2 asphUV = float2(uv.x * c17 - uv.y * s17, uv.x * s17 + uv.y * c17) * 1.35;

                // Sample base textures
                half3 cinderCol = SAMPLE_TEXTURE2D(_CinderCol, sampler_CinderCol, uv).rgb;
                half  cinderRgh = SAMPLE_TEXTURE2D(_CinderRough, sampler_CinderRough, uv).r;
                half3 cinderNrm = UnpackNormalScale(SAMPLE_TEXTURE2D(_CinderNrm, sampler_CinderNrm, uv), _BumpScale);

                half3 wallCol   = SAMPLE_TEXTURE2D(_WallCol, sampler_WallCol, uv).rgb;
                half  wallRgh   = SAMPLE_TEXTURE2D(_WallRough, sampler_WallRough, uv).r;
                half3 wallNrm   = UnpackNormalScale(SAMPLE_TEXTURE2D(_WallNrm, sampler_WallNrm, uv), _BumpScale);
                half3 rustCol   = SAMPLE_TEXTURE2D(_RustCol, sampler_RustCol, uv).rgb;

                half3 asphCol   = SAMPLE_TEXTURE2D(_AsphaltCol, sampler_AsphaltCol, asphUV).rgb;
                half3 asphNrm   = UnpackNormalScale(SAMPLE_TEXTURE2D(_AsphaltNrm, sampler_AsphaltNrm, asphUV), _BumpScale);

                // --- A. ASPHALT + MACRO DIRT + WET PUDDLES ---
                float asphMega = fbm3D(posWS * 0.055, 0.62);
                float megaT = saturate((asphMega - 0.28) / (0.72 - 0.28));
                half3 megaTint = lerp(half3(0.52, 0.54, 0.56), half3(1.28, 1.22, 1.12), megaT);
                half3 asphDirtCol = lerp(asphCol, asphCol * megaTint, 0.90);

                float puddleNoise = fbm3D(posWS * 0.13, 0.58);
                float puddleMask = smoothstep(_PuddleThreshold, _PuddleThreshold + 0.055, puddleNoise);
                float dampRim    = smoothstep(_PuddleThreshold - 0.06, _PuddleThreshold + 0.03, puddleNoise);

                half3 asphFinalCol = lerp(asphDirtCol, asphDirtCol * half3(0.38, 0.40, 0.43), dampRim);
                half  asphRgh      = lerp(lerp(0.86, 0.30, dampRim), 0.035, puddleMask);
                half3 asphFinalNrm = normalize(lerp(asphNrm, half3(0, 0, 1), puddleMask));

                // --- B. WALLS: RUST + VERTICAL RAIN/SOOT STREAKS ---
                float3 rustPos = float3(posWS.x * 0.095, posWS.y * 0.05, posWS.z * 0.095);
                float rustBig  = fbm3D(rustPos * 1.6, 0.65);
                float rustFine = fbm3D(rustPos * 7.2, 0.62);
                float rustVal  = rustBig * rustFine;
                float lowPos   = clamp(0.42 - _RustIntensity * 0.60, 0.18, 0.46);
                float highPos  = min(0.64, lowPos + 0.12);
                float rustMask = smoothstep(lowPos, highPos, rustVal) * 0.90;

                half3 wallRustCol = lerp(wallCol, rustCol, rustMask);

                // Vertical rain/soot streaks (stretched vertically along Y)
                float3 streakPos = float3(posWS.x * 0.28, posWS.y * 0.045, posWS.z * 0.28);
                float sootNoise = fbm3D(streakPos * 1.8, 0.65);
                float sootT = saturate((sootNoise - 0.34) / (0.70 - 0.34));
                half3 sootTint = lerp(half3(0.48, 0.49, 0.50), half3(1.12, 1.12, 1.12), sootT);

                half3 upperWallCol = lerp(wallRustCol, wallRustCol * sootTint, 0.85);

                // --- C. HEIGHT & NORMAL MASKS (Unity Y-up) ---
                float relY = posWS.y - _GroundY;

                // Ground rising damp (0..1.6m)
                float dampT = saturate(relY / 1.6);
                half3 dampTint = lerp(half3(0.42, 0.44, 0.43), half3(1.0, 1.0, 1.0), saturate(dampT / 0.95));

                half3 lowerWallCol = lerp(cinderCol, cinderCol * sootTint, 0.85);
                lowerWallCol = lerp(lowerWallCol, lowerWallCol * dampTint, 0.90);

                float isFlatHoriz  = smoothstep(0.75, 0.82, nrmWS.y);
                float isVeryBottom = 1.0 - smoothstep(0.08, 0.16, relY);
                float isParking    = max(isFlatHoriz, isVeryBottom);

                float isUpperWall  = smoothstep(_BrickHeight - 0.04, _BrickHeight + 0.04, relY);
                float steelBeam    = 1.0 - smoothstep(0.08, 0.13, abs(relY - _BrickHeight));

                // --- FINAL BLEND ---
                half3 wallBlendCol = lerp(lowerWallCol, upperWallCol, isUpperWall);
                wallBlendCol       = lerp(wallBlendCol, half3(0.04, 0.045, 0.05), steelBeam);
                half3 finalAlbedo  = lerp(wallBlendCol, asphFinalCol, isParking);

                half wallMetallic  = lerp(0.22, 0.03, rustMask) * isUpperWall;
                half finalMetallic = max(wallMetallic, steelBeam * 0.75) * (1.0 - isParking);

                half upperRgh      = lerp(wallRgh, 0.92, rustMask);
                half wallBlendRgh  = lerp(cinderRgh, upperRgh, isUpperWall);
                half finalRough    = lerp(wallBlendRgh, asphRgh, isParking);

                half3 wallBlendNrm = normalize(lerp(cinderNrm, wallNrm, isUpperWall));
                half3 finalNrmTS   = normalize(lerp(wallBlendNrm, asphFinalNrm, isParking));

                // Transform tangent-space normal to world space
                float3 bitangentWS = cross(nrmWS, input.tangentWS.xyz) * input.tangentWS.w;
                float3x3 tbn = float3x3(normalize(input.tangentWS.xyz), normalize(bitangentWS), nrmWS);
                float3 finalNrmWS = normalize(mul(finalNrmTS, tbn));

                // URP PBR InputData & SurfaceData
                InputData inputData = (InputData)0;
                inputData.positionWS = posWS;
                inputData.normalWS = finalNrmWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(posWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(posWS);
                inputData.fogCoord = input.fogFactor;
                inputData.bakedGI = SampleSH(finalNrmWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = finalAlbedo;
                surfaceData.metallic = finalMetallic;
                surfaceData.smoothness = saturate(1.0 - finalRough);
                surfaceData.normalTS = finalNrmTS;
                surfaceData.occlusion = 1.0;
                surfaceData.alpha = 1.0;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    output.positionCS.z = min(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    output.positionCS.z = max(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
