Shader "Seiko/URP/WarehouseTriplanarPBR2K"
{
    Properties
    {
        _BaseMap ("Albedo 2K (sRGB)", 2D) = "white" {}
        _BaseColor ("Base Tint", Color) = (1, 1, 1, 1)
        _ORMMap ("ORM Map (R=AO G=Rough B=Met)", 2D) = "white" {}
        _BumpMap ("Normal Map 2K", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0.0, 2.5)) = 1.25
        _AOStrength ("AO Multiply Strength", Range(0.0, 1.0)) = 0.65

        [Header(Mapping Mode)]
        _UseTriplanar ("Use World Triplanar (0=UV, 1=Triplanar)", Float) = 1.0
        _WorldScale ("Triplanar World Scale", Float) = 0.45

        [Header(World Weathering and Height Grime)]
        _MacroScale ("Macro Grunge Scale", Float) = 0.18
        _MacroStrength ("Macro Grunge Strength", Range(0.0, 1.0)) = 0.72
        _MacroDark ("Macro Dark Multiplier", Range(0.2, 1.0)) = 0.66
        _MacroLight ("Macro Light Multiplier", Range(1.0, 1.4)) = 1.18
        _EnableHeightGrime ("Enable Bottom Moisture & Ceiling Soot", Float) = 0.0
        _FloorBaseY ("Room Floor Y", Float) = 0.96
        _BottomGrimeHeight ("Bottom Damp Height", Float) = 0.80
        _CeilingSootStart ("Ceiling Soot Start Height Above Floor", Float) = 3.8
        _CeilingSootEnd ("Ceiling Soot End Height Above Floor", Float) = 5.5

        [Header(Damp Clear Coat)]
        _CoatWeight ("Coat Weight", Range(0.0, 1.0)) = 0.14
        _CoatSmoothness ("Coat Smoothness", Range(0.0, 1.0)) = 0.78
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "WarehouseNoiseTriplanar.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_ORMMap); SAMPLER(sampler_ORMMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _BumpScale;
                float _AOStrength;
                float _UseTriplanar;
                float _WorldScale;
                float _MacroScale;
                float _MacroStrength;
                float _MacroDark;
                float _MacroLight;
                float _EnableHeightGrime;
                float _FloorBaseY;
                float _BottomGrimeHeight;
                float _CeilingSootStart;
                float _CeilingSootEnd;
                float _CoatWeight;
                float _CoatSmoothness;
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
                half3 vertexSH : TEXCOORD4;
                float2 lightmapUV : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs vn = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                o.positionCS = vp.positionCS;
                o.positionWS = vp.positionWS;
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.normalWS = vn.normalWS;
                o.tangentWS = half4(vn.tangentWS.xyz, input.tangentOS.w * GetOddNegativeScale());
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(vp.positionWS);
                o.vertexSH = SampleProbeSHVertex(vp.positionWS, vn.normalWS, viewDirWS);
                o.lightmapUV = input.lightmapUV * unity_LightmapST.xy + unity_LightmapST.zw;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 posWS = input.positionWS;
                half3 geoN = normalize(input.normalWS);

                half3 colTex;
                half3 orm;
                half3 normalWS;

                if (_UseTriplanar > 0.5)
                {
                    float3 triW = wh_triplanarWeights(geoN, 4.0);
                    colTex = wh_sampleTriplanar(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), posWS, triW, _WorldScale).rgb * _BaseColor.rgb;
                    orm = wh_sampleTriplanar(TEXTURE2D_ARGS(_ORMMap, sampler_ORMMap), posWS, triW, _WorldScale).rgb;
                    normalWS = wh_sampleTriplanarNormalWS(TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), posWS, geoN, triW, _WorldScale, _BumpScale);
                }
                else
                {
                    colTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                    orm = SAMPLE_TEXTURE2D(_ORMMap, sampler_ORMMap, input.uv).rgb;
                    half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                    half3 bitangent = input.tangentWS.w * cross(geoN, input.tangentWS.xyz);
                    normalWS = normalize(TransformTangentToWorld(normalTS, half3x3(input.tangentWS.xyz, bitangent, geoN)));
                }

                half ao = orm.r;
                half rough = orm.g;
                half met = orm.b;

                half3 albedo = lerp(colTex, colTex * ao, _AOStrength);

                float macroN = wh_fbm3D(posWS * _MacroScale, 0.65);
                half macroMul = lerp(_MacroDark, _MacroLight, saturate((macroN - 0.24) / 0.54));
                albedo = lerp(albedo, albedo * macroMul, _MacroStrength);

                if (_EnableHeightGrime > 0.5)
                {
                    float hAbove = posWS.y - _FloorBaseY;
                    float grimeNoise = wh_fbm3D(posWS * 1.6, 0.5) * 0.38;
                    float botFactor = wh_mapRange(hAbove + grimeNoise, 0.04, _BottomGrimeHeight, 0.32, 1.0);
                    albedo = lerp(albedo, albedo * botFactor, 0.85h);
                    float topFactor = wh_mapRange(hAbove, _CeilingSootStart, _CeilingSootEnd, 1.0, 0.38);
                    albedo = lerp(albedo, albedo * topFactor, 0.80h);
                }

                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(posWS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = met;
                surfaceData.smoothness = saturate(1.0h - rough);
                surfaceData.occlusion = lerp(1.0h, ao, 0.85h);
                surfaceData.alpha = 1.0h;
                surfaceData.clearCoatMask = _CoatWeight;
                surfaceData.clearCoatSmoothness = _CoatSmoothness;

                InputData inputData = (InputData)0;
                inputData.positionWS = posWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = viewDirWS;
                inputData.shadowCoord = TransformWorldToShadowCoord(posWS, false);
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

                URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(inputData, surfaceData, false, true, false, _CoatWeight > 0.01, true, false, true);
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
            #pragma vertex SV
            #pragma fragment SF
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 pos : POSITION; float3 nrm : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 posCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V SV(A i)
            {
                V o = (V)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.posCS = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(i.pos.xyz), TransformObjectToWorldNormal(i.nrm), _LightDirection));
                #if UNITY_REVERSED_Z
                o.posCS.z = min(o.posCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.posCS.z = max(o.posCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 SF(V i) : SV_TARGET { return 0; }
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
            #pragma vertex DV
            #pragma fragment DF
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 posCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V DV(A i) { V o = (V)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.posCS = TransformObjectToHClip(i.pos.xyz); return o; }
            half DF(V i) : SV_TARGET { return i.posCS.z; }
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
            #pragma vertex DNV
            #pragma fragment DNF
            #pragma multi_compile_fragment _ _WRITE_SMOOTHNESS
            #pragma multi_compile_fragment _ _WRITE_RENDERING_LAYERS
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "WarehouseNoiseTriplanar.hlsl"

            TEXTURE2D(_ORMMap); SAMPLER(sampler_ORMMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _BumpScale;
                float _AOStrength;
                float _UseTriplanar;
                float _WorldScale;
                float _MacroScale;
                float _MacroStrength;
                float _MacroDark;
                float _MacroLight;
                float _EnableHeightGrime;
                float _FloorBaseY;
                float _BottomGrimeHeight;
                float _CeilingSootStart;
                float _CeilingSootEnd;
                float _CoatWeight;
                float _CoatSmoothness;
            CBUFFER_END

            struct A { float4 pos : POSITION; float3 nrm : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 posCS : SV_POSITION; float3 posWS : TEXCOORD0; half3 nrmWS : TEXCOORD1; float2 uv : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            V DNV(A i)
            {
                V o = (V)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs vp = GetVertexPositionInputs(i.pos.xyz);
                o.posCS = vp.positionCS; o.posWS = vp.positionWS; o.nrmWS = TransformObjectToWorldNormal(i.nrm); o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }
            void DNF(V i, out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                half3 geoN = normalize(i.nrmWS);
                half rough = (_UseTriplanar > 0.5)
                    ? wh_sampleTriplanar(TEXTURE2D_ARGS(_ORMMap, sampler_ORMMap), i.posWS, wh_triplanarWeights(geoN, 4.0), _WorldScale).g
                    : SAMPLE_TEXTURE2D(_ORMMap, sampler_ORMMap, i.uv).g;
                outNormalWS = half4(PackNormalWSToTexture(geoN), 0.0);
                #if defined(_WRITE_SMOOTHNESS)
                    outNormalWS.a = saturate(1.0h - rough);
                #endif
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
}
