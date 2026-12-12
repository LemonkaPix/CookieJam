Shader "Dutch/CardOutline"
{
    Properties
    {
        _BaseMap ("Card Alpha Mask", 2D) = "white" {}
        [HDR] _OutlineColor ("Outline Color", Color) = (1, 0.82, 0.28, 1)
        _OutlineThickness ("Outline Thickness (UV)", Range(0.005, 0.06)) = 0.028
        _AspectRatio ("Card Width / Height", Float) = 0.6923
        _UvPaddingX ("UV Padding X", Float) = 0.075
        _UvPaddingY ("UV Padding Y", Float) = 0.055
        _PulseSpeed ("Pulse Speed", Float) = 4.0
        _PulseAmount ("Pulse Amount", Range(0, 0.4)) = 0.14
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
        }

        Cull Off
        ZWrite On

        Pass
        {
            Name "CardOutlinePass"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _OutlineColor;
                float _OutlineThickness;
                float _AspectRatio;
                float _UvPaddingX;
                float _UvPaddingY;
                float _PulseSpeed;
                float _PulseAmount;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            float SampleCardAlpha(float2 uv)
            {
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                    return 0.0;
                return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Remap padded quad UV [0..1] into card UV space so the outline extends cleanly OUTSIDE the card
                float2 cardUV;
                cardUV.x = (IN.uv.x - _UvPaddingX) / max(0.0001, 1.0 - 2.0 * _UvPaddingX);
                cardUV.y = (IN.uv.y - _UvPaddingY) / max(0.0001, 1.0 - 2.0 * _UvPaddingY);

                // Inside the card silhouette -> discard completely (never draws card art!)
                float centerA = SampleCardAlpha(cardUV);
                if (centerA >= 0.45)
                    discard;

                // Uniform physical thickness around the rounded card contour (corrected for card width/height ratio)
                float2 radius = float2(_OutlineThickness, _OutlineThickness * _AspectRatio);

                float maxA = 0.0;
                const int STEPS = 16;
                [unroll]
                for (int i = 0; i < STEPS; i++)
                {
                    float ang = (6.2831853 * i) / STEPS;
                    float2 dir = float2(cos(ang), sin(ang));
                    maxA = max(maxA, SampleCardAlpha(cardUV + dir * radius));
                    maxA = max(maxA, SampleCardAlpha(cardUV + dir * (radius * 0.5)));
                }

                // Outside outline band -> discard
                if (maxA < 0.45)
                    discard;

                float pulse = 1.0 + sin(_Time.y * _PulseSpeed) * _PulseAmount;
                half3 col = _OutlineColor.rgb * pulse;
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
