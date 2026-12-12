Shader "Seiko/URP/WarehouseVolumetricLightShaft"
{
    Properties
    {
        [HDR] _BeamColor ("Beam Color (HDR)", Color) = (0.65, 0.80, 0.96, 1.0)
        _Intensity ("Beam Intensity", Range(0.0, 2.0)) = 0.16
        _FresnelPower ("Edge Softness Power", Range(0.5, 6.0)) = 2.2
        _DepthFadeDist ("Soft Geometry Fade Distance", Range(0.1, 8.0)) = 2.4
        _CameraFadeDist ("Near Camera Fade Distance", Range(0.2, 6.0)) = 1.6
        _NoiseScale ("Dust Mist Scale", Float) = 0.35
        _NoiseStrength ("Dust Mist Modulation", Range(0.0, 1.0)) = 0.45
        _ScrollSpeed ("Mist Drift Speed", Vector) = (0.04, -0.02, 0.03, 0.0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+50"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "VolumetricBeam"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "WarehouseNoiseTriplanar.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BeamColor;
                float _Intensity;
                float _FresnelPower;
                float _DepthFadeDist;
                float _CameraFadeDist;
                float _NoiseScale;
                float _NoiseStrength;
                float4 _ScrollSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
                float eyeDepth : TEXCOORD4;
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
                o.uv = input.uv;
                o.screenPos = ComputeScreenPos(vp.positionCS);
                o.eyeDepth = -vp.positionVS.z;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 N = normalize(input.normalWS);
                half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
                // Soft edge falloff so cone silhouette is completely invisible
                half ndv = pow(saturate(abs(dot(N, V))), _FresnelPower);

                // Smooth fade along shaft length (uv.y = 1 near source, 0 at floor)
                half vFade = smoothstep(0.0h, 0.35h, input.uv.y) * smoothstep(1.0h, 0.82h, input.uv.y);

                // Soft scene depth intersection fade
                float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 1e-5);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                half depthFade = saturate((sceneEyeDepth - input.eyeDepth) / max(_DepthFadeDist, 0.05));

                // Fade softly when camera enters beam
                half camFade = saturate(input.eyeDepth / max(_CameraFadeDist, 0.1));

                // Animated atmospheric dust haze
                float3 np = input.positionWS * _NoiseScale + _ScrollSpeed.xyz * _Time.y;
                float mist = lerp(1.0, wh_fbm3D(np, 0.55) * 1.4, _NoiseStrength);

                half alpha = ndv * vFade * depthFade * camFade * mist * _Intensity;
                return half4(_BeamColor.rgb * alpha, 0.0h);
            }
            ENDHLSL
        }
    }
}
