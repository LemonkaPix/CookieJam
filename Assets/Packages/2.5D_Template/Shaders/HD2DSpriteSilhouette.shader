Shader "Template25D/HD2DSpriteSilhouette"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _OutlineColor ("Occluded Outline Color", Color) = (0.82, 0.94, 1.0, 0.95)
        _FillColor ("Occluded Fill Color", Color) = (0.30, 0.52, 0.85, 0.25)
        _Cutoff ("Alpha Cutoff", Range(0.01, 0.99)) = 0.45
        _OutlineThickness ("Outline Pixel Thickness", Range(1.0, 3.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+50"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Pass
        {
            Name "OccludedSilhouette"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite Off
            ZTest Greater
            Offset 1, 1
            Blend SrcAlpha OneMinusSrcAlpha

            Stencil
            {
                Ref 1
                Comp NotEqual
            }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex SilhouetteVert
            #pragma fragment SilhouetteFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MainTex_TexelSize;
                half4 _OutlineColor;
                half4 _FillColor;
                half _Cutoff;
                float _OutlineThickness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings SilhouetteVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return output;
            }

            half4 SilhouetteFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half centerAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
                clip(centerAlpha - _Cutoff);

                float2 stepUV = _MainTex_TexelSize.xy * _OutlineThickness;
                half aL = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + float2(-stepUV.x, 0.0)).a;
                half aR = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + float2( stepUV.x, 0.0)).a;
                half aD = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + float2(0.0, -stepUV.y)).a;
                half aU = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + float2(0.0,  stepUV.y)).a;

                bool isEdge = (aL < _Cutoff) || (aR < _Cutoff) || (aD < _Cutoff) || (aU < _Cutoff);
                return isEdge ? _OutlineColor : _FillColor;
            }
            ENDHLSL
        }
    }
}
