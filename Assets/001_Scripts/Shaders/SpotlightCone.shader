
Shader "Custom/SpotlightCone"
{
    Properties
    {
        _BeamColor ("Beam Color", Color) = (1, 0.9, 0.65, 1)
        _BeamAlpha ("Beam Alpha", Range(0, 1)) = 0.18

        _StartFade ("Start Fade", Range(0.01, 0.5)) = 0.12
        _EndFade ("End Fade", Range(0.01, 0.5)) = 0.25
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
        }

        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM

            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BeamColor;
                float _BeamAlpha;
                float _StartFade;
                float _EndFade;
            CBUFFER_END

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

            Varyings Vert(Attributes input)
            {
                Varyings output;

                output.positionHCS =
                    TransformObjectToHClip(input.positionOS.xyz);

                output.uv = input.uv;

                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Desvanecimiento al inicio y al final del cono.
                float startFade = smoothstep(
                    0.0,
                    _StartFade,
                    input.uv.y
                );

                float endFade = 1.0 - smoothstep(
                    1.0 - _EndFade,
                    1.0,
                    input.uv.y
                );

                float fade = startFade * endFade;

                float alpha = _BeamAlpha * fade;

                return half4(
                    _BeamColor.rgb,
                    alpha
                );
            }

            ENDHLSL
        }
    }
}
