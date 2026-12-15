Shader "Dutch/Factory Light Shaft"
{
    Properties { _BaseColor("Colour", Color) = (0.25,0.42,0.6,0.08) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float shaftDepth = -TransformWorldToView(i.positionWS).z;
                float intersectionFade = saturate((sceneDepth - shaftDepth) * 1.8);
                float sides = pow(saturate(1 - abs(i.uv.x * 2 - 1)), 2.2);
                float ends = smoothstep(0, .14, i.uv.y) * (1 - smoothstep(.55, 1, i.uv.y));
                float drift = .9 + .1 * sin(i.positionWS.y * 8 + i.positionWS.z * 3 + _Time.y * .18);
                return half4(_BaseColor.rgb, _BaseColor.a * sides * ends * intersectionFade * drift);
            }
            ENDHLSL
        }
    }
}
