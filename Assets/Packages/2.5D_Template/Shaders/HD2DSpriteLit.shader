Shader "Template25D/HD2DSpriteLit"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint Color", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 0)
        _Cutoff ("Alpha Cutoff", Range(0.01, 0.99)) = 0.45

        [Header(HD2D Normal and Translucency)]
        _UpNormalBias ("Upward Normal Bias", Range(0.0, 1.0)) = 0.55
        _WrapLighting ("Wrap Diffuse", Range(0.0, 1.0)) = 0.35
        _Translucency ("Backlight Translucency", Range(0.0, 1.5)) = 0.45
        _CanopyShadowReceive ("Canopy Shadow Receive", Range(0.0, 1.0)) = 0.65

        [Header(Wind and Player Foliage Interaction)]
        _WindStrength ("Wind Sway Strength", Range(0.0, 0.5)) = 0.0
        _WindFrequency ("Wind Frequency", Range(0.1, 8.0)) = 2.2
        _PlayerBendStrength ("Player Bend Strength", Range(0.0, 1.0)) = 0.0
        _PlayerBendRadius ("Player Bend Radius", Range(0.2, 3.0)) = 1.15
        _SwayHeightRef ("Sway Reference Height", Range(0.2, 5.0)) = 1.5

        [Header(Stencil Occlusion Mask)]
        [IntRange] _StencilRef ("Stencil Ref (1 = Character)", Range(0, 255)) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            half4 _Color;
            half4 _EmissionColor;
            half _Cutoff;
            half _UpNormalBias;
            half _WrapLighting;
            half _Translucency;
            half _CanopyShadowReceive;
            float _WindStrength;
            float _WindFrequency;
            float _PlayerBendStrength;
            float _PlayerBendRadius;
            float _SwayHeightRef;
        CBUFFER_END

        // Global HD-2D environment uniforms updated by ShaderGlobalController
        float4 _HD2D_PlayerPos;     // xyz = player world pos, w = extra bend impulse
        float4 _HD2D_WindParams;    // x = wind phase time, y = global wind mult, z = canopy scale, w = canopy intensity

        float3 ApplyHD2DFoliageDisplacement(float3 posWS, float3 posOS, float3 objOriginWS)
        {
            float h = saturate(posOS.y / max(0.15, _SwayHeightRef));
            float mask = h * h;
            if (mask <= 0.0001)
                return posWS;

            float windMult = (_HD2D_WindParams.y > 0.001) ? _HD2D_WindParams.y : 1.0;
            float t = (_HD2D_WindParams.x > 0.001 ? _HD2D_WindParams.x : _Time.y) * _WindFrequency;

            if (_WindStrength > 0.0001)
            {
                float phase = objOriginWS.x * 1.37 + objOriginWS.z * 1.91;
                float swayX = sin(t + phase) + 0.35 * sin(t * 2.13 + phase * 1.7);
                float swayZ = cos(t * 0.83 + phase * 1.1) * 0.4;
                posWS.x += swayX * _WindStrength * windMult * mask;
                posWS.z += swayZ * _WindStrength * windMult * mask;
            }

            if (_PlayerBendStrength > 0.0001)
            {
                float2 delta = objOriginWS.xz - _HD2D_PlayerPos.xz;
                float dist = length(delta);
                float dy = abs(objOriginWS.y - _HD2D_PlayerPos.y);
                float radius = max(0.2, _PlayerBendRadius);
                if (dist < radius && dy < 1.75)
                {
                    float2 pushDir = (dist > 0.001) ? (delta / dist) : float2(1.0, 0.0);
                    float falloff = 1.0 - saturate(dist / radius);
                    falloff = falloff * falloff * (1.0 + _HD2D_PlayerPos.w);
                    float push = falloff * _PlayerBendStrength * mask;
                    posWS.xz += pushDir * push;
                    posWS.y -= push * 0.28;
                }
            }

            return posWS;
        }

        half EvaluateCanopyDapple(float3 posWS)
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
            return lerp(1.0h, (half)lerp(0.55, 1.0, dapple), (half)saturate(strength));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite On
            ZTest LEqual

            Stencil
            {
                Ref [_StencilRef]
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex SpriteLitVert
            #pragma fragment SpriteLitFrag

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
                half4 color       : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half3 normalWS    : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings SpriteLitVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 objOriginWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                posWS = ApplyHD2DFoliageDisplacement(posWS, input.positionOS.xyz, objOriginWS);

                float3 rawNormalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 blendedNormal = normalize(lerp(rawNormalWS, float3(0.0, 1.0, 0.0), _UpNormalBias));

                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.color = input.color * _Color;
                output.normalWS = (half3)blendedNormal;
                return output;
            }

            half3 EvaluateHD2DLight(Light light, half3 normalWS, half3 albedo, half canopyMask)
            {
                half ndotl = dot(normalWS, light.direction);
                half wrapped = saturate((ndotl + _WrapLighting) / (1.0h + _WrapLighting));
                half backScatter = saturate(-ndotl) * _Translucency;
                half atten = light.distanceAttenuation * light.shadowAttenuation * canopyMask;
                return albedo * light.color * ((wrapped + backScatter) * atten);
            }

            half4 SpriteLitFrag(Varyings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 texSample = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half4 baseCol = texSample * input.color;
                clip(baseCol.a - _Cutoff);

                half3 faceNormal = IS_FRONT_VFACE(facing, input.normalWS, half3(-input.normalWS.x, input.normalWS.y, -input.normalWS.z));
                faceNormal = normalize(lerp(faceNormal, half3(0.0h, 1.0h, 0.0h), _UpNormalBias * 0.5h));

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = faceNormal;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS, false);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = baseCol.rgb;
                surfaceData.alpha = 1.0h;
                surfaceData.occlusion = 1.0h;

                AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData, false);
                half4 shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);

                half3 ambient = SampleSH(faceNormal) * baseCol.rgb * aoFactor.indirectAmbientOcclusion;
                Light mainLight = GetMainLight(inputData, shadowMask, aoFactor, true, false);
                half canopy = EvaluateCanopyDapple(input.positionWS);

                half3 totalLight = ambient + EvaluateHD2DLight(mainLight, faceNormal, baseCol.rgb, canopy);

                #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();

                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint dLightIdx = 0; dLightIdx < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); dLightIdx++)
                {
                    Light dLight = GetAdditionalLight(dLightIdx, inputData, shadowMask, aoFactor, true, false);
                    totalLight += EvaluateHD2DLight(dLight, faceNormal, baseCol.rgb, 1.0h);
                }
                #endif

                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light addLight = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor, true, false);
                    totalLight += EvaluateHD2DLight(addLight, faceNormal, baseCol.rgb, 1.0h);
                LIGHT_LOOP_END
                #endif

                totalLight += _EmissionColor.rgb * texSample.rgb;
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
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex SpriteShadowVert
            #pragma fragment SpriteShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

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
                half alphaMult    : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings SpriteShadowVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 objOriginWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                posWS = ApplyHD2DFoliageDisplacement(posWS, input.positionOS.xyz, objOriginWS);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirWS = normalize(_LightPosition - posWS);
                #else
                float3 lightDirWS = _LightDirection;
                #endif

                float4 posCS = TransformWorldToHClip(ApplyShadowBias(posWS, normalWS, lightDirWS));
                posCS = ApplyShadowClamping(posCS);

                output.positionCS = posCS;
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.alphaMult = (half)(input.color.a * _Color.a);
                return output;
            }

            half4 SpriteShadowFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half texAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
                clip(texAlpha * input.alphaMult - _Cutoff);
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
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex SpriteDepthVert
            #pragma fragment SpriteDepthFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half alphaMult    : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings SpriteDepthVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 objOriginWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                posWS = ApplyHD2DFoliageDisplacement(posWS, input.positionOS.xyz, objOriginWS);

                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.alphaMult = (half)(input.color.a * _Color.a);
                return output;
            }

            half SpriteDepthFrag(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half texAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
                clip(texAlpha * input.alphaMult - _Cutoff);
                return input.positionCS.z;
            }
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
            #pragma vertex SpriteDepthNormalsVert
            #pragma fragment SpriteDepthNormalsFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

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
                float3 normalWS   : TEXCOORD1;
                half alphaMult    : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings SpriteDepthNormalsVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 objOriginWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                posWS = ApplyHD2DFoliageDisplacement(posWS, input.positionOS.xyz, objOriginWS);

                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.normalWS = normalize(lerp(TransformObjectToWorldNormal(input.normalOS), float3(0.0, 1.0, 0.0), _UpNormalBias));
                output.alphaMult = (half)(input.color.a * _Color.a);
                return output;
            }

            half4 SpriteDepthNormalsFrag(Varyings input) : SV_Target0
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half texAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
                clip(texAlpha * input.alphaMult - _Cutoff);
                return half4(PackNormalWSToTexture(normalize((half3)input.normalWS)), 0.0h);
            }
            ENDHLSL
        }
    }
}
