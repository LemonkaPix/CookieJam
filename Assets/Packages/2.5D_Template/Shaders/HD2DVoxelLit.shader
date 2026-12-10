Shader "Template25D/HD2DVoxelLit"
{
    Properties
    {
        _BaseMap ("Voxel Pixel Atlas", 2D) = "white" {}
        _BaseColor ("Base Tint", Color) = (1, 1, 1, 1)
        _VertexAOStrength ("Voxel Corner AO Strength", Range(0.0, 1.0)) = 0.55
        _CanopyShadowReceive ("Canopy Shadow Receive", Range(0.0, 1.0)) = 0.8
        _WrapLighting ("Soft Wrap Diffuse", Range(0.0, 0.5)) = 0.15
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _VertexAOStrength;
            half _CanopyShadowReceive;
            half _WrapLighting;
        CBUFFER_END

        float4 _HD2D_WindParams; // x = wind time, y = wind mult, z = canopy scale, w = canopy intensity

        half EvaluateCanopyDappleVoxel(float3 posWS)
        {
            float scale = (_HD2D_WindParams.z > 0.001) ? _HD2D_WindParams.z : 0.28;
            float strength = _HD2D_WindParams.w * _CanopyShadowReceive;
            if (strength <= 0.001)
                return 1.0h;

            float t = (_HD2D_WindParams.x > 0.001 ? _HD2D_WindParams.x : _Time.y) * 0.35;
            float2 p = posWS.xz * scale + float2(t * 0.4, t * 0.25);
            float n1 = sin(p.x * 2.1 + cos(p.y * 1.7 + t * 0.3));
            float n2 = cos(p.y * 2.6 - sin(p.x * 1.9 - t * 0.2));
            float dapple = saturate((n1 + n2) * 0.35 + 0.55);
            return lerp(1.0h, (half)lerp(0.50, 1.0, dapple), (half)saturate(strength));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex VoxelVert
            #pragma fragment VoxelFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half4 vertexColor : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half3 normalWS    : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings VoxelVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.vertexColor = input.color;
                output.normalWS = (half3)TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half3 EvaluateVoxelLight(Light light, half3 normalWS, half3 albedo, half canopyMask)
            {
                half ndotl = dot(normalWS, light.direction);
                half wrapped = saturate((ndotl + _WrapLighting) / (1.0h + _WrapLighting));
                half atten = light.distanceAttenuation * light.shadowAttenuation * canopyMask;
                return albedo * light.color * (wrapped * atten);
            }

            half4 VoxelFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 texCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                half vertexAO = lerp(1.0h, input.vertexColor.a, _VertexAOStrength);
                half3 albedo = texCol.rgb * input.vertexColor.rgb;
                half3 normalWS = normalize(input.normalWS);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS, false);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0h;
                surfaceData.occlusion = vertexAO;

                AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData, false);
                half4 shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);

                half3 ambient = SampleSH(normalWS) * albedo * aoFactor.indirectAmbientOcclusion;
                Light mainLight = GetMainLight(inputData, shadowMask, aoFactor, true, false);
                half canopy = EvaluateCanopyDappleVoxel(input.positionWS);

                half3 totalLight = ambient + EvaluateVoxelLight(mainLight, normalWS, albedo, canopy) * vertexAO;

                #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();

                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint dLightIdx = 0; dLightIdx < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); dLightIdx++)
                {
                    Light dLight = GetAdditionalLight(dLightIdx, inputData, shadowMask, aoFactor, true, false);
                    totalLight += EvaluateVoxelLight(dLight, normalWS, albedo, 1.0h) * vertexAO;
                }
                #endif

                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light addLight = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor, true, false);
                    totalLight += EvaluateVoxelLight(addLight, normalWS, albedo, 1.0h) * vertexAO;
                LIGHT_LOOP_END
                #endif

                totalLight = BlendDistanceFog(totalLight, input.positionCS);
                return half4(totalLight, 1.0h);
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
            #pragma vertex VoxelShadowVert
            #pragma fragment VoxelShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings VoxelShadowVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirWS = normalize(_LightPosition - posWS);
                #else
                float3 lightDirWS = _LightDirection;
                #endif

                float4 posCS = TransformWorldToHClip(ApplyShadowBias(posWS, normalWS, lightDirWS));
                output.positionCS = ApplyShadowClamping(posCS);
                return output;
            }

            half4 VoxelShadowFrag(Varyings input) : SV_Target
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
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex VoxelDepthVert
            #pragma fragment VoxelDepthFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings VoxelDepthVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half VoxelDepthFrag(Varyings input) : SV_TARGET
            {
                return input.positionCS.z;
            }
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
            #pragma vertex VoxelDepthNormalsVert
            #pragma fragment VoxelDepthNormalsFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings VoxelDepthNormalsVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 VoxelDepthNormalsFrag(Varyings input) : SV_Target0
            {
                return half4(PackNormalWSToTexture(normalize((half3)input.normalWS)), 0.0h);
            }
            ENDHLSL
        }
    }
}
