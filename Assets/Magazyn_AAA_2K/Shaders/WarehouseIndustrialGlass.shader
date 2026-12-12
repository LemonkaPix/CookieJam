Shader "Seiko/URP/WarehouseIndustrialGlass"
{
    Properties
    {
        _BaseColor ("Glass Base Tint", Color) = (0.022, 0.032, 0.045, 1.0)
        _EmissionColor ("Interior Smokey Glow", Color) = (0.35, 0.50, 0.66, 1.0)
        _EmissionMin ("Emission Min", Float) = 0.02
        _EmissionMax ("Emission Max", Float) = 0.18
        _RoughMin ("Clean Glass Roughness", Range(0.01, 0.3)) = 0.04
        _RoughMax ("Grimy Dust Roughness", Range(0.1, 0.9)) = 0.46
        _CoatWeight ("Glass ClearCoat Weight", Range(0.0, 1.0)) = 0.92
        _CoatSmoothness ("Glass ClearCoat Smoothness", Range(0.0, 1.0)) = 0.955
        _GrimeScale ("World Grime Scale", Float) = 1.45
        _MottleScale ("World Mottle Scale", Float) = 0.42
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
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _EXPOSURE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "WarehouseNoiseTriplanar.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EmissionColor;
                float _EmissionMin;
                float _EmissionMax;
                float _RoughMin;
                float _RoughMax;
                float _CoatWeight;
                float _CoatSmoothness;
                float _GrimeScale;
                float _MottleScale;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half3 vertexSH : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = vp.positionCS;
                o.positionWS = vp.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.vertexSH = SampleProbeSHVertex(vp.positionWS, o.normalWS, GetWorldSpaceNormalizeViewDir(vp.positionWS));
                return o;
            }

            half4 frag(Varyings input, half facing : VFACE) : SV_Target
            {
                half3 normalWS = normalize(input.normalWS) * (facing < 0 ? -1.0h : 1.0h);
                float n1 = wh_fbm3D(input.positionWS * _GrimeScale, 0.65);
                float n2 = wh_fbm3D(input.positionWS * _MottleScale + float3(5.1, 2.3, 1.7), 0.5);
                half rough = wh_mapRange(n1, 0.30, 0.72, _RoughMin, _RoughMax);
                half emStrength = wh_mapRange(n1 * n2, 0.14, 0.42, _EmissionMin, _EmissionMax);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = _BaseColor.rgb;
                surfaceData.metallic = 0.08h;
                surfaceData.smoothness = saturate(1.0h - rough);
                surfaceData.occlusion = 1.0h;
                surfaceData.emission = _EmissionColor.rgb * emStrength;
                surfaceData.alpha = 1.0h;
                surfaceData.clearCoatMask = _CoatWeight;
                surfaceData.clearCoatSmoothness = _CoatSmoothness;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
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
                InitializeBakedGI(giParams, inputData.bakedGI, inputData.shadowMask);

                URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(inputData, surfaceData, false, true, false, true, false, false, true);
                color.rgb = ClampExposed(inputData.preExposureMultiplier * BlendDistanceFog(color.rgb, input.positionCS));
                return half4(color.rgb, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DV
            #pragma fragment DF
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 pos : POSITION; };
            struct V { float4 posCS : SV_POSITION; };
            V DV(A i) { V o; o.posCS = TransformObjectToHClip(i.pos.xyz); return o; }
            half DF(V i) : SV_TARGET { return i.posCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DNV
            #pragma fragment DNF
            #pragma multi_compile_fragment _ _WRITE_SMOOTHNESS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            struct A { float4 pos : POSITION; float3 nrm : NORMAL; };
            struct V { float4 posCS : SV_POSITION; half3 nrmWS : TEXCOORD0; };
            V DNV(A i) { V o; o.posCS = TransformObjectToHClip(i.pos.xyz); o.nrmWS = TransformObjectToWorldNormal(i.nrm); return o; }
            void DNF(V i, out half4 outNormalWS : SV_Target0)
            {
                outNormalWS = half4(PackNormalWSToTexture(normalize(i.nrmWS)), 0.0);
                #if defined(_WRITE_SMOOTHNESS)
                    outNormalWS.a = 0.85h;
                #endif
            }
            ENDHLSL
        }
    }
}
