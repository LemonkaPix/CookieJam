Shader "Seiko/URP/WarehouseWetPuddleFloor"
{
    Properties
    {
        _BaseMap ("Albedo 2K (sRGB)", 2D) = "white" {}
        _BaseColor ("Base Tint", Color) = (1, 1, 1, 1)
        _ORMMap ("ORM Map (R=AO G=Rough B=Met)", 2D) = "white" {}
        _BumpMap ("Normal Map 2K", 2D) = "bump" {}
        _BumpScale ("Dry Normal Strength", Range(0.0, 2.5)) = 1.25
        _AOStrength ("AO Multiply Strength", Range(0.0, 1.0)) = 0.65

        [Header(World Space Puddles)]
        _MacroNoiseScale ("Macro Grunge Scale", Float) = 0.45
        _MacroGrungeStrength ("Macro Grunge Strength", Range(0.0, 1.0)) = 0.82
        _PuddleScale ("Puddle Noise Scale", Float) = 0.38
        _PuddleThresholdMin ("Puddle Edge Min", Range(0.0, 1.0)) = 0.50
        _PuddleThresholdMax ("Puddle Edge Max", Range(0.0, 1.0)) = 0.60
        _DampHaloMin ("Damp Halo Min", Range(0.0, 1.0)) = 0.42
        _DampHaloMax ("Damp Halo Max", Range(0.0, 1.0)) = 0.55
        _PuddleStrength ("Puddle Amount", Range(0.0, 1.0)) = 1.0
        _WetDarkColor ("Wet Darkening Tint", Color) = (0.34, 0.37, 0.42, 1.0)
        _PuddleRoughness ("Puddle Water Roughness", Range(0.005, 0.15)) = 0.014
        _DampRoughness ("Damp Halo Roughness", Range(0.05, 0.6)) = 0.24
        _PuddleNormalStrength ("Puddle Flat Normal", Range(0.0, 0.25)) = 0.015

        [Header(Planar Reflection Mirror)]
        _PlanarReflSlot ("Planar Slot (0=Interior, 1=Exterior)", Float) = 0.0
        _PlanarReflStrength ("Planar Reflection Strength", Range(0.0, 2.0)) = 1.15
        _PlanarDistortion ("Water Ripple Distortion", Range(0.0, 0.05)) = 0.006
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _EXPOSURE
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "WarehouseNoiseTriplanar.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_ORMMap); SAMPLER(sampler_ORMMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            // Global planar reflection textures populated by MagazynPlanarReflection.cs
            TEXTURE2D(_InteriorPlanarReflTex); SAMPLER(sampler_InteriorPlanarReflTex);
            TEXTURE2D(_ExteriorPlanarReflTex); SAMPLER(sampler_ExteriorPlanarReflTex);
            float _InteriorPlanarReflReady;
            float _ExteriorPlanarReflReady;
            float _RenderingPlanarReflection;

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _BumpScale;
                float _AOStrength;
                float _MacroNoiseScale;
                float _MacroGrungeStrength;
                float _PuddleScale;
                float _PuddleThresholdMin;
                float _PuddleThresholdMax;
                float _DampHaloMin;
                float _DampHaloMax;
                float _PuddleStrength;
                half4 _WetDarkColor;
                float _PuddleRoughness;
                float _DampRoughness;
                float _PuddleNormalStrength;
                float _PlanarReflSlot;
                float _PlanarReflStrength;
                float _PlanarDistortion;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float2 lightmapUV : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                float4 screenPos : TEXCOORD4;
                half3 vertexSH : TEXCOORD5;
                float2 lightmapUV : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            void EvaluatePuddleMasks(float3 posWS, half3 geoNormalWS, out float dampMask, out float puddleMask)
            {
                float upMask = saturate((geoNormalWS.y - 0.65) / 0.25);
                // Reconstruct Blender-like world coordinates for organic puddle distribution
                float3 nCoord = float3(posWS.x, posWS.z, posWS.y * 0.5) * _PuddleScale;
                float n = wh_fbm3D(nCoord + float3(1.7, 3.1, 0.4), 0.55);
                // Subtle spatial bias toward center/aisle of room so puddles cluster naturally like Blender
                float bias = wh_mapRange(posWS.x, -36.0, -27.0, -0.06, 0.12);
                float h = n + bias;
                dampMask = wh_mapRange(h, _DampHaloMin, _DampHaloMax, 0.0, 1.0) * upMask * _PuddleStrength;
                puddleMask = wh_mapRange(h, _PuddleThresholdMin, _PuddleThresholdMax, 0.0, 1.0) * upMask * _PuddleStrength;
            }

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs vn = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = vp.positionCS;
                output.positionWS = vp.positionWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalWS = vn.normalWS;
                output.tangentWS = half4(vn.tangentWS.xyz, input.tangentOS.w * GetOddNegativeScale());
                output.screenPos = ComputeScreenPos(vp.positionCS);
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(vp.positionWS);
                output.vertexSH = SampleProbeSHVertex(vp.positionWS, vn.normalWS, viewDirWS);
                output.lightmapUV = input.lightmapUV * unity_LightmapST.xy + unity_LightmapST.zw;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 geoN = normalize(input.normalWS);
                float dampMask, puddleMask;
                EvaluatePuddleMasks(input.positionWS, geoN, dampMask, puddleMask);

                half4 colTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                half3 orm = SAMPLE_TEXTURE2D(_ORMMap, sampler_ORMMap, input.uv).rgb;
                half ao = orm.r;
                half baseRough = orm.g;
                half met = orm.b;

                // Multiply AO into albedo just like Blender Mix(MULTIPLY, 0.65)
                half3 albedo = lerp(colTex.rgb, colTex.rgb * ao, _AOStrength);

                // Macro world-space variation (matches Blender Noise Scale=0.45, ColorRamp 0.44..1.16)
                float macroN = wh_fbm3D(input.positionWS * _MacroNoiseScale, 0.65);
                half3 macroTint = lerp(half3(0.46, 0.45, 0.42), half3(1.14, 1.10, 1.02), saturate((macroN - 0.24) / 0.54));
                albedo = lerp(albedo, albedo * macroTint, _MacroGrungeStrength);

                // Wet darkening halo + deeper puddle darkening
                albedo *= lerp(half3(1, 1, 1), _WetDarkColor.rgb, dampMask);
                albedo *= lerp(1.0h, 0.72h, puddleMask);

                // Roughness: dry -> damp halo -> mirror puddle
                half rough = lerp(baseRough, _DampRoughness, dampMask);
                rough = lerp(rough, _PuddleRoughness, puddleMask);
                half smoothness = saturate(1.0h - rough);

                // Normal flattens dramatically inside puddles
                float nrmStr = lerp(_BumpScale, _PuddleNormalStrength, puddleMask);
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), nrmStr);
                half3 bitangent = input.tangentWS.w * cross(geoN, input.tangentWS.xyz);
                half3 normalWS = normalize(TransformTangentToWorld(normalTS, half3x3(input.tangentWS.xyz, bitangent, geoN)));
                // In deep puddle, blend straight toward crisp level water plane normal (0,1,0)
                normalWS = normalize(lerp(normalWS, half3(0, 1, 0), puddleMask * 0.92));

                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = met;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = smoothness;
                surfaceData.normalTS = normalTS;
                surfaceData.occlusion = lerp(1.0h, ao, 0.85h);
                surfaceData.emission = half3(0, 0, 0);
                surfaceData.alpha = 1.0h;
                surfaceData.clearCoatMask = puddleMask;
                surfaceData.clearCoatSmoothness = 0.988h;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = viewDirWS;
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS, false);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.preExposureMultiplier = GetPreExposureMultiplier();

                GIParams giParams = (GIParams)0;
                giParams.positionWS = inputData.positionWS;
                giParams.normalWS = inputData.normalWS;
                giParams.viewDirWS = inputData.viewDirectionWS;
                giParams.positionSS = input.positionCS.xy;
                giParams.isSurfaceTypeTransparent = false;
                giParams.vertexSH = input.vertexSH;
                #if defined(LIGHTMAP_ON)
                giParams.staticLightmapUV = input.lightmapUV;
                #endif
                InitializeBakedGI(giParams, inputData.bakedGI, inputData.shadowMask);

                // Evaluate full URP 17.7 PBR (Forward+ lights, shadows, SSAO, Box-Projected Probes, Native SSR, ClearCoat!)
                URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(inputData, surfaceData, false, true, false, true, true, false, true);

                // Blend real-time Planar Reflection inside puddles for razor-sharp off-screen ceiling skylight & lamp reflections!
                float reflReady = (_PlanarReflSlot < 0.5) ? _InteriorPlanarReflReady : _ExteriorPlanarReflReady;
                if (_RenderingPlanarReflection < 0.5 && reflReady > 0.5 && puddleMask > 0.01)
                {
                    float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 1e-5);
                    float2 reflUV = float2(screenUV.x, 1.0 - screenUV.y) + normalWS.xz * _PlanarDistortion;
                    reflUV = saturate(reflUV);
                    half3 planarCol = (_PlanarReflSlot < 0.5)
                        ? SAMPLE_TEXTURE2D(_InteriorPlanarReflTex, sampler_InteriorPlanarReflTex, reflUV).rgb
                        : SAMPLE_TEXTURE2D(_ExteriorPlanarReflTex, sampler_ExteriorPlanarReflTex, reflUV).rgb;

                    half fresnel = wh_waterFresnel(normalWS, viewDirWS);
                    // Mix mirror water reflection smoothly over wet dark concrete floor (preserves puddle edge & direct specular)
                    half reflWeight = saturate(puddleMask * lerp(0.32h, 0.94h, fresnel));
                    color.rgb = lerp(color.rgb, color.rgb * 0.25h + planarCol * _PlanarReflStrength, reflWeight);
                }

                color.rgb = ClampExposed(inputData.preExposureMultiplier * BlendDistanceFog(color.rgb, input.positionCS));
                return half4(color.rgb, 1.0h);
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
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
                float3 lightDir = _LightDirection;
                output.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, nrmWS, lightDir));
                #if UNITY_REVERSED_Z
                output.positionCS.z = min(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                output.positionCS.z = max(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_TARGET { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings DepthVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }
            half DepthFrag(Varyings i) : SV_TARGET { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #pragma multi_compile_fragment _ _WRITE_SMOOTHNESS
            #pragma multi_compile_fragment _ _WRITE_RENDERING_LAYERS
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "WarehouseNoiseTriplanar.hlsl"

            TEXTURE2D(_ORMMap); SAMPLER(sampler_ORMMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _BumpScale;
                float _AOStrength;
                float _MacroNoiseScale;
                float _MacroGrungeStrength;
                float _PuddleScale;
                float _PuddleThresholdMin;
                float _PuddleThresholdMax;
                float _DampHaloMin;
                float _DampHaloMax;
                float _PuddleStrength;
                half4 _WetDarkColor;
                float _PuddleRoughness;
                float _DampRoughness;
                float _PuddleNormalStrength;
                float _PlanarReflSlot;
                float _PlanarReflStrength;
                float _PlanarDistortion;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; half3 normalWS : TEXCOORD2; half4 tangentWS : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings DNVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs vn = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                o.positionCS = vp.positionCS;
                o.positionWS = vp.positionWS;
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.normalWS = vn.normalWS;
                o.tangentWS = half4(vn.tangentWS.xyz, input.tangentOS.w * GetOddNegativeScale());
                return o;
            }

            void DNFrag(Varyings input, out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                half3 geoN = normalize(input.normalWS);
                float upMask = saturate((geoN.y - 0.65) / 0.25);
                float3 nCoord = float3(input.positionWS.x, input.positionWS.z, input.positionWS.y * 0.5) * _PuddleScale;
                float n = wh_fbm3D(nCoord + float3(1.7, 3.1, 0.4), 0.55) + wh_mapRange(input.positionWS.x, -36.0, -27.0, -0.06, 0.12);
                float dampMask = wh_mapRange(n, _DampHaloMin, _DampHaloMax, 0.0, 1.0) * upMask * _PuddleStrength;
                float puddleMask = wh_mapRange(n, _PuddleThresholdMin, _PuddleThresholdMax, 0.0, 1.0) * upMask * _PuddleStrength;

                half baseRough = SAMPLE_TEXTURE2D(_ORMMap, sampler_ORMMap, input.uv).g;
                half rough = lerp(lerp(baseRough, _DampRoughness, dampMask), _PuddleRoughness, puddleMask);
                half smoothness = saturate(1.0h - rough);

                float nrmStr = lerp(_BumpScale, _PuddleNormalStrength, puddleMask);
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), nrmStr);
                half3 bitangent = input.tangentWS.w * cross(geoN, input.tangentWS.xyz);
                half3 normalWS = normalize(TransformTangentToWorld(normalTS, half3x3(input.tangentWS.xyz, bitangent, geoN)));
                normalWS = normalize(lerp(normalWS, half3(0, 1, 0), puddleMask * 0.92));

                outNormalWS = half4(PackNormalWSToTexture(normalWS), 0.0);
                #if defined(_WRITE_SMOOTHNESS)
                    outNormalWS.a = smoothness;
                #endif
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
}
