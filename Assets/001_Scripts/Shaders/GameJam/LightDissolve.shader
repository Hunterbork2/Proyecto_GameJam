Shader "Investigator/LightDissolve"
{
    // Para los OBJETOS que aparecen o desaparecen con la luz (LightRevealedObject): pistas, puentes, muros de sombra.
    // _Reveal (0..1) lo escribe LightRevealedObject cada frame con un MaterialPropertyBlock:
    //     0 = no se ve nada,  1 = completo.
    // En objetos con 'Inverse' el script ya entrega el valor invertido, así que el MISMO shader sirve para los dos:
    // simplemente baja en vez de subir y el objeto se desintegra al iluminarlo.
    //
    // Forma de la disolución (una sola fórmula, barata): ruido de valor mezclado con una distancia radial al centro
    // del objeto. _RadialBias = 0 -> se desintegra "a manchas" (ruido); 1 -> crece/encoge como un CÍRCULO desde el centro.
    //
    // ILUMINACIÓN: este shader no usa las luces de Unity (para no depender de la versión de URP): se ilumina con
    // la luz ambiente, la direccional principal y — lo importante — los MISMOS conos de las linternas
    // (_LRG_*), así que lo que se ve iluminado coincide con lo que la lógica considera iluminado.
    // No proyecta sombras.

    Properties
    {
        _BaseMap ("Textura base", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _AmbientColor ("Luz ambiente mínima", Color) = (0.04, 0.04, 0.05, 1)
        _BeamIntensity ("Intensidad de las linternas sobre el objeto", Range(0, 4)) = 1.5
        _BeamSoftness ("Suavizado del borde del haz", Range(0.01, 1)) = 0.35

        [Header(Disolucion)]
        _Reveal ("Revelado (lo controla el script)", Range(0, 1)) = 1
        _NoiseScale ("Escala del ruido", Float) = 6
        _RadialBias ("0 = manchas, 1 = circulo desde el centro", Range(0, 1)) = 0.25
        _RadialSize ("Tamaño del circulo (metros)", Float) = 1.5
        _EdgeWidth ("Ancho del borde brillante", Range(0, 0.5)) = 0.12
        _EdgeColor ("Color del borde", Color) = (0.7, 0.4, 1, 1)
        _EdgeIntensity ("Intensidad del borde", Range(0, 6)) = 2.5
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 100

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "LightRevealCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float4 _AmbientColor;
                float _BeamIntensity;
                float _BeamSoftness;
                float _Reveal;
                float _NoiseScale;
                float _RadialBias;
                float _RadialSize;
                float _EdgeWidth;
                float4 _EdgeColor;
                float _EdgeIntensity;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = pos.positionCS;
                OUT.worldPos = pos.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.positionOS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // --- Disolución ---
                float edgeBand = 0.0;
                if (_Reveal < 0.999)
                {
                    float n = LRG_ValueNoise(IN.positionOS.xy * _NoiseScale + IN.positionOS.zz * 7.13);
                    float3 center = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                    float radial = saturate(distance(IN.worldPos, center) / max(_RadialSize, 0.01));
                    float d = lerp(n, radial, _RadialBias);

                    // visible mientras d < Reveal * (1 + ancho del borde); con Reveal = 0 no se ve nada, con 1 todo.
                    float s = _Reveal * (1.0 + _EdgeWidth) - d;
                    clip(s);
                    edgeBand = _EdgeWidth > 0.0001 ? 1.0 - saturate(s / _EdgeWidth) : 0.0;
                }

                half4 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv) * _BaseColor;
                float3 N = normalize(IN.normalWS);

                // --- Iluminación: ambiente + luz principal + los conos de las linternas ---
                half3 light = _AmbientColor.rgb;
                light += _MainLightColor.rgb * saturate(dot(N, _MainLightPosition.xyz));

                int count = (int)_LRG_Count;
                for (int i = 0; i < MAX_LIGHTS; i++)
                {
                    if (i >= count) break;

                    float mask = LRG_BeamMask(IN.worldPos, i, _BeamSoftness, 0.0, 0.0);
                    float3 toLight = normalize(_LRG_Pos[i].xyz - IN.worldPos);
                    float ndotl = saturate(dot(N, toLight));
                    light += _LRG_Color[i].rgb * mask * (0.35 + 0.65 * ndotl) * _BeamIntensity;
                }

                half3 color = baseTex.rgb * light;
                color += _EdgeColor.rgb * edgeBand * _EdgeIntensity; // borde brillante en el límite de la disolución

                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
