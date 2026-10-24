Shader "StealthGame/URP/Outline"
{
    // Misma técnica que Shaders/Outline.shader (Built-in), escrita contra el
    // ShaderLibrary de URP. Usá este si tu proyecto tiene URP instalado y
    // asignado en Project Settings > Graphics (ver nota en ShadowClosingCircle_URP.shader).

    Properties
    {
        _OutlineColor ("Color del contorno", Color) = (1, 0.85, 0.2, 1)
        _OutlineWidth ("Grosor (unidades de mundo)", Range(0, 0.1)) = 0.02
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+1" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct appdata
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct v2f
            {
                float4 positionHCS : SV_POSITION;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            v2f vert (appdata v)
            {
                v2f o;
                float3 inflated = v.positionOS.xyz + v.normalOS * _OutlineWidth;
                float3 posWS = TransformObjectToWorld(inflated);
                o.positionHCS = TransformWorldToHClip(posWS);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                return _OutlineColor;
            }
            ENDHLSL
        }
    }
}
