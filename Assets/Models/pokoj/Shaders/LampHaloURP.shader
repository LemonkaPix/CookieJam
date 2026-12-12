Shader "Custom/LampHaloURP"
{
    Properties
    {
        [HDR] _Color ("Halo Color", Color) = (1.0, 0.78, 0.48, 0.14)
        _Falloff ("Edge Softness", Range(1.0, 8.0)) = 3.5
    }
    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+50"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 viewDirWS  : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Falloff;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                // Analytic smooth sphere normal (eliminates low-poly faceting on Mgla_Kolo_Lampy)
                output.normalWS = TransformObjectToWorldNormal(normalize(input.positionOS.xyz));
                output.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float ndotv = saturate(dot(normalize(input.normalWS), normalize(input.viewDirWS)));
                float glow = pow(ndotv, _Falloff);
                return half4(_Color.rgb * glow, _Color.a * glow);
            }
            ENDHLSL
        }
    }
}
