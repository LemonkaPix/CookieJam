Shader "Seiko/URP/WarehouseExteriorTriplanar2K"
{
    Properties
    {
        [Header(Brick Plinth 2K)]
        _BrickCol ("Brick Albedo 2K", 2D) = "white" {}
        _BrickORM ("Brick ORM 2K", 2D) = "white" {}
        _BrickNrm ("Brick Normal 2K", 2D) = "bump" {}
        _BrickScale ("Brick World Scale", Float) = 0.44

        [Header(Concrete Facade 2K)]
        _ConcreteCol ("Concrete Albedo 2K", 2D) = "white" {}
        _ConcreteORM ("Concrete ORM 2K", 2D) = "white" {}
        _ConcreteNrm ("Concrete Normal 2K", 2D) = "bump" {}
        _ConcreteScale ("Concrete World Scale", Float) = 0.23
        _PlinthHeightMin ("Plinth Transition Min Y", Float) = 2.85
        _PlinthHeightMax ("Plinth Transition Max Y", Float) = 3.15

        [Header(Wet Courtyard Asphalt 2K)]
        _AsphaltCol ("Asphalt Albedo 2K", 2D) = "white" {}
        _AsphaltORM ("Asphalt ORM 2K", 2D) = "white" {}
        _AsphaltNrm ("Asphalt Normal 2K", 2D) = "bump" {}
        _AsphaltScale ("Asphalt World Scale", Float) = 0.24
        _GroundMaxY ("Ground Max Y", Float) = 1.15

        [Header(Weathering and Mirror Rain Puddles)]
        _WallNormalStrength ("Wall Normal Strength", Range(0.0, 2.5)) = 1.3
        _AsphaltNormalStrength ("Asphalt Normal Strength", Range(0.0, 2.5)) = 1.15
        _PuddleScale ("Puddle Noise Scale", Float) = 0.14
        _PuddleMin ("Puddle Threshold Min", Range(0.0, 1.0)) = 0.49
        _PuddleMax ("Puddle Threshold Max", Range(0.0, 1.0)) = 0.55
        _DampMin ("Damp Halo Min", Range(0.0, 1.0)) = 0.40
        _DampMax ("Damp Halo Max", Range(0.0, 1.0)) = 0.51
        _PlanarReflStrength ("Exterior Planar Refl Strength", Range(0.0, 2.0)) = 1.1
        _PlanarDistortion ("Water Distortion", Range(0.0, 0.05)) = 0.005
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

            TEXTURE2D(_BrickCol); SAMPLER(sampler_BrickCol);
            TEXTURE2D(_BrickORM); SAMPLER(sampler_BrickORM);
            TEXTURE2D(_BrickNrm); SAMPLER(sampler_BrickNrm);

            TEXTURE2D(_ConcreteCol); SAMPLER(sampler_ConcreteCol);
            TEXTURE2D(_ConcreteORM); SAMPLER(sampler_ConcreteORM);
            TEXTURE2D(_ConcreteNrm); SAMPLER(sampler_ConcreteNrm);

            TEXTURE2D(_AsphaltCol); SAMPLER(sampler_AsphaltCol);
            TEXTURE2D(_AsphaltORM); SAMPLER(sampler_AsphaltORM);
            TEXTURE2D(_AsphaltNrm); SAMPLER(sampler_AsphaltNrm);

            TEXTURE2D(_ExteriorPlanarReflTex); SAMPLER(sampler_ExteriorPlanarReflTex);
            float _ExteriorPlanarReflReady;
            float _RenderingPlanarReflection;

            CBUFFER_START(UnityPerMaterial)
                float _BrickScale;
                float _ConcreteScale;
                float _PlinthHeightMin;
                float _PlinthHeightMax;
                float _AsphaltScale;
                float _GroundMaxY;
                float _WallNormalStrength;
                float _AsphaltNormalStrength;
                float _PuddleScale;
                float _PuddleMin;
                float _PuddleMax;
                float _DampMin;
                float _DampMax;
                float _PlanarReflStrength;
                float _PlanarDistortion;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                half3 vertexSH : TEXCOORD3;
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
                o.positionCS = vp.positionCS;
                o.positionWS = vp.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.screenPos = ComputeScreenPos(vp.positionCS);
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(vp.positionWS);
                o.vertexSH = SampleProbeSHVertex(vp.positionWS, o.normalWS, viewDirWS);
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 posWS = input.positionWS;
                half3 geoN = normalize(input.normalWS);
                float3 triW = wh_triplanarWeights(geoN, 4.0);

                // Masks matching Blender MAT_Magazyn_AAA_Photoreal_2K
                float upperMask = wh_mapRange(posWS.y, _PlinthHeightMin, _PlinthHeightMax, 0.0, 1.0);
                float upFacing = wh_mapRange(geoN.y, 0.58, 0.78, 0.0, 1.0);
                float lowGround = wh_mapRange(posWS.y, 0.65, _GroundMaxY, 1.0, 0.0);
                float groundMask = saturate(upFacing * lowGround);
                float baseDamp = wh_mapRange(posWS.y, 0.0, 1.75, 1.0, 0.0);

                // Organic puddles on wet asphalt
                float pudNoise = wh_fbm3D(posWS * _PuddleScale + float3(2.3, 0.0, 4.1), 0.55);
                float puddleMask = wh_mapRange(pudNoise, _PuddleMin, _PuddleMax, 0.0, 1.0) * groundMask;
                float dampMask = wh_mapRange(pudNoise, _DampMin, _DampMax, 0.0, 1.0) * groundMask;

                // Vertical rain streaks on walls
                float streakN = wh_fbm3D(float3(posWS.x * 0.45, posWS.y * 0.07, posWS.z * 0.45) * 1.35, 0.5);
                float streakMask = wh_mapRange(streakN, 0.54, 0.68, 0.0, 1.0);

                // Macro weathering variation
                float macroN = wh_fbm3D(posWS * 0.075, 0.5);
                half3 macroTint = lerp(half3(0.66, 0.67, 0.70), half3(1.24, 1.21, 1.16), saturate((macroN - 0.22) / 0.56));

                // Triplanar 2K texture samples
                half3 brickCol = wh_sampleTriplanar(TEXTURE2D_ARGS(_BrickCol, sampler_BrickCol), posWS, triW, _BrickScale).rgb;
                half3 brickORM = wh_sampleTriplanar(TEXTURE2D_ARGS(_BrickORM, sampler_BrickORM), posWS, triW, _BrickScale).rgb;

                half3 concCol = wh_sampleTriplanar(TEXTURE2D_ARGS(_ConcreteCol, sampler_ConcreteCol), posWS, triW, _ConcreteScale).rgb;
                half3 concORM = wh_sampleTriplanar(TEXTURE2D_ARGS(_ConcreteORM, sampler_ConcreteORM), posWS, triW, _ConcreteScale).rgb;

                half3 aspCol = wh_sampleTriplanar(TEXTURE2D_ARGS(_AsphaltCol, sampler_AsphaltCol), posWS, triW, _AsphaltScale).rgb;
                half3 aspORM = wh_sampleTriplanar(TEXTURE2D_ARGS(_AsphaltORM, sampler_AsphaltORM), posWS, triW, _AsphaltScale).rgb;

                // Wall albedo + AO + base damp + rain streaks
                half3 wallCol = lerp(brickCol, concCol, upperMask);
                half wallAO = lerp(brickORM.r, concORM.r, upperMask);
                wallCol = lerp(wallCol, wallCol * wallAO, 0.62h);
                wallCol *= lerp(half3(1, 1, 1), half3(0.58, 0.59, 0.60), baseDamp);
                wallCol *= lerp(half3(1, 1, 1), half3(0.72, 0.74, 0.78), streakMask);

                // Ground wet asphalt albedo + wet puddle darkening
                half3 groundCol = lerp(aspCol, aspCol * aspORM.r, 0.55h);
                groundCol *= lerp(half3(1, 1, 1), half3(0.45, 0.47, 0.50), dampMask);
                groundCol *= lerp(half3(1, 1, 1), half3(0.36, 0.38, 0.42), puddleMask);

                half3 albedo = lerp(wallCol, groundCol, groundMask);
                albedo = lerp(albedo, albedo * macroTint, 0.72h);

                // Roughness
                half wallRough = lerp(brickORM.g, concORM.g, upperMask);
                wallRough = lerp(wallRough, 0.36h, streakMask);
                wallRough = lerp(wallRough, 0.34h, baseDamp);
                half groundRough = lerp(aspORM.g, 0.26h, dampMask);
                groundRough = lerp(groundRough, 0.015h, puddleMask);
                half rough = lerp(wallRough, groundRough, groundMask);
                half smoothness = saturate(1.0h - rough);

                // ClearCoat
                half wallCoat = lerp(0.05h, 0.35h, streakMask);
                half groundCoat = lerp(0.15h, 1.0h, puddleMask);
                half coatMask = lerp(wallCoat, groundCoat, groundMask);

                // Triplanar normals (flattened in puddles!)
                half3 brickN = wh_sampleTriplanarNormalWS(TEXTURE2D_ARGS(_BrickNrm, sampler_BrickNrm), posWS, geoN, triW, _BrickScale, _WallNormalStrength);
                half3 concN = wh_sampleTriplanarNormalWS(TEXTURE2D_ARGS(_ConcreteNrm, sampler_ConcreteNrm), posWS, geoN, triW, _ConcreteScale, _WallNormalStrength);
                half3 wallN = normalize(lerp(brickN, concN, upperMask));

                float aspNStr = lerp(_AsphaltNormalStrength, 0.03, puddleMask);
                half3 aspN = wh_sampleTriplanarNormalWS(TEXTURE2D_ARGS(_AsphaltNrm, sampler_AsphaltNrm), posWS, geoN, triW, _AsphaltScale, aspNStr);
                aspN = normalize(lerp(aspN, half3(0, 1, 0), puddleMask * 0.92));

                half3 normalWS = normalize(lerp(wallN, aspN, groundMask));
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(posWS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = 0.0h;
                surfaceData.smoothness = smoothness;
                surfaceData.occlusion = lerp(wallAO, aspORM.r, groundMask);
                surfaceData.alpha = 1.0h;
                surfaceData.clearCoatMask = coatMask;
                surfaceData.clearCoatSmoothness = lerp(0.85h, 0.985h, groundMask);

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
                InitializeBakedGI(giParams, inputData.bakedGI, inputData.shadowMask);

                URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(inputData, surfaceData, false, true, false, true, true, false, true);

                // Exterior wet courtyard mirror puddles (reflecting golden entrance light, corridor LEDs, windows & stormy sky!)
                if (_RenderingPlanarReflection < 0.5 && _ExteriorPlanarReflReady > 0.5 && puddleMask > 0.01)
                {
                    float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 1e-5);
                    float2 reflUV = saturate(float2(screenUV.x, 1.0 - screenUV.y) + normalWS.xz * _PlanarDistortion);
                    half3 planarCol = SAMPLE_TEXTURE2D(_ExteriorPlanarReflTex, sampler_ExteriorPlanarReflTex, reflUV).rgb;
                    half fresnel = wh_waterFresnel(normalWS, viewDirWS);
                    half reflWeight = saturate(puddleMask * lerp(0.28h, 0.90h, fresnel));
                    color.rgb = lerp(color.rgb, color.rgb * 0.28h + planarCol * _PlanarReflStrength, reflWeight);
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
                float3 p = TransformObjectToWorld(i.pos.xyz);
                float3 n = TransformObjectToWorldNormal(i.nrm);
                o.posCS = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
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

            TEXTURE2D(_BrickORM); SAMPLER(sampler_BrickORM);
            TEXTURE2D(_ConcreteORM); SAMPLER(sampler_ConcreteORM);
            TEXTURE2D(_AsphaltORM); SAMPLER(sampler_AsphaltORM);

            CBUFFER_START(UnityPerMaterial)
                float _BrickScale;
                float _ConcreteScale;
                float _PlinthHeightMin;
                float _PlinthHeightMax;
                float _AsphaltScale;
                float _GroundMaxY;
                float _WallNormalStrength;
                float _AsphaltNormalStrength;
                float _PuddleScale;
                float _PuddleMin;
                float _PuddleMax;
                float _DampMin;
                float _DampMax;
                float _PlanarReflStrength;
                float _PlanarDistortion;
            CBUFFER_END

            struct A { float4 pos : POSITION; float3 nrm : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 posCS : SV_POSITION; float3 posWS : TEXCOORD0; half3 nrmWS : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V DNV(A i)
            {
                V o = (V)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs vp = GetVertexPositionInputs(i.pos.xyz);
                o.posCS = vp.positionCS; o.posWS = vp.positionWS; o.nrmWS = TransformObjectToWorldNormal(i.nrm);
                return o;
            }
            void DNF(V i, out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                half3 geoN = normalize(i.nrmWS);
                float3 triW = wh_triplanarWeights(geoN, 4.0);
                float upperMask = wh_mapRange(i.posWS.y, _PlinthHeightMin, _PlinthHeightMax, 0.0, 1.0);
                float groundMask = saturate(wh_mapRange(geoN.y, 0.58, 0.78, 0.0, 1.0) * wh_mapRange(i.posWS.y, 0.65, _GroundMaxY, 1.0, 0.0));
                float pudNoise = wh_fbm3D(i.posWS * _PuddleScale + float3(2.3, 0.0, 4.1), 0.55);
                float puddleMask = wh_mapRange(pudNoise, _PuddleMin, _PuddleMax, 0.0, 1.0) * groundMask;
                float dampMask = wh_mapRange(pudNoise, _DampMin, _DampMax, 0.0, 1.0) * groundMask;

                half wallR = lerp(
                    wh_sampleTriplanar(TEXTURE2D_ARGS(_BrickORM, sampler_BrickORM), i.posWS, triW, _BrickScale).g,
                    wh_sampleTriplanar(TEXTURE2D_ARGS(_ConcreteORM, sampler_ConcreteORM), i.posWS, triW, _ConcreteScale).g,
                    upperMask);
                half aspR = wh_sampleTriplanar(TEXTURE2D_ARGS(_AsphaltORM, sampler_AsphaltORM), i.posWS, triW, _AsphaltScale).g;
                half gR = lerp(lerp(aspR, 0.26h, dampMask), 0.015h, puddleMask);
                half rough = lerp(wallR, gR, groundMask);
                half3 nOut = normalize(lerp(geoN, half3(0, 1, 0), puddleMask * 0.92));

                outNormalWS = half4(PackNormalWSToTexture(nOut), 0.0);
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
