Shader "Investigator/LightRevealGround"
{
    // Evolución del antiguo "TowerDefense/StorybookGround".
    //   Antes:  círculos de Naturaleza/Corrupción que se expandían desde torres y niveles.
    //   Ahora:  el suelo está en blanco y negro OSCURO y recupera su color dentro del haz de cada
    //           linterna (la cabeza del jugador y la que dejó en el suelo). Se conserva el ruido
    //           para que el borde sea irregular y la banda de "fuego" (ahora, borde luminoso del
    //           color de la luz). El antiguo mapa de huellas de enemigos pasa a ser TINTA OCULTA:
    //           una textura que solo se ve cuando la ilumina el tipo de luz indicado (ej: huellas UV).
    //
    // Los datos de las luces los empuja LightRevealDriver.cs como variables globales.
    // Limitación: el shader NO sabe de paredes (solo mide cono + distancia). La oclusión real
    // (¿hay una pared en medio?) la resuelve LightEmitter para la lógica de Illuminable.

    Properties
    {
        _BaseMap ("Textura base", 2D) = "white" {}
        _UnlitColor ("Tinte de las zonas sin luz", Color) = (0.55, 0.6, 0.7, 1)
        _UnlitBrightness ("Brillo de las zonas sin luz", Range(0, 1)) = 0.2
        _LitTintStrength ("Cuánto tiñe el color de la luz", Range(0, 1)) = 0.5

        _NoiseScale ("Escala del ruido (irregularidad del borde)", Float) = 3.0
        _NoiseStrength ("Fuerza del ruido (0 = borde limpio)", Range(0, 1)) = 0.35
        _EdgeFeather ("Suavizado del borde del haz", Range(0.01, 1)) = 0.35

        _RimWidth ("Ancho del borde luminoso", Range(0, 1)) = 0.25
        _RimIntensity ("Intensidad del borde luminoso", Range(0, 3)) = 0.8
        _NearGlowRadius ("Halo alrededor de la fuente (metros)", Float) = 1.5

        [Header(Tinta oculta)]
        _HiddenMap ("Mapa de tinta oculta (canal R = mascara)", 2D) = "black" {}
        _HiddenMapModeId ("ID del tipo de luz que la revela (LightModeSO.shaderId)", Float) = 1
        _HiddenColor ("Color de la tinta oculta", Color) = (0.65, 0.3, 1, 1)
        _HiddenIntensity ("Intensidad de la tinta oculta", Range(0, 4)) = 2

        [Header(Transparencia)]
        _Alpha ("Opacidad global", Range(0, 1)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType"="Transparent"
            "RenderPipeline"="UniversalPipeline"
            "Queue"="Transparent-100"
            "IgnoreProjector"="True"
        }
        LOD 100

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Debe coincidir con MaxLights en LightRevealDriver.cs
            #define MAX_LIGHTS 16

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 uvHidden : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_HiddenMap);
            SAMPLER(sampler_HiddenMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _HiddenMap_ST;
                float4 _UnlitColor;
                float _UnlitBrightness;
                float _LitTintStrength;
                float _NoiseScale;
                float _NoiseStrength;
                float _EdgeFeather;
                float _RimWidth;
                float _RimIntensity;
                float _NearGlowRadius;
                float _HiddenMapModeId;
                float4 _HiddenColor;
                float _HiddenIntensity;
                float _Alpha;
            CBUFFER_END

            // --- Valores GLOBALES (los setea LightRevealDriver.cs desde C#) ---
            float4 _LRG_Pos[MAX_LIGHTS];    // xyz = posición de la fuente,  w = rango
            float4 _LRG_Dir[MAX_LIGHTS];    // xyz = hacia dónde apunta,     w = cos(medio ángulo del cono)
            float4 _LRG_Color[MAX_LIGHTS];  // rgb = color de la luz,        a = id del tipo de luz
            float _LRG_Count;

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float a = hash21(i);
                float b = hash21(i + float2(1, 0));
                float c = hash21(i + float2(0, 1));
                float d = hash21(i + float2(1, 1));
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // 0 = fuera del haz, 1 = en pleno centro. 'noise' va de -0.5 a 0.5 (ya escalado).
            float beamMask(float3 worldPos, float4 lightPos, float4 lightDir, float noise)
            {
                float3 toP = worldPos - lightPos.xyz;
                float dist = length(toP);
                float range = max(lightPos.w, 0.001);

                // Halo pequeño y siempre encendido alrededor de la fuente (se ve la cabeza dejada en el suelo).
                float near = 1.0 - smoothstep(_NearGlowRadius * 0.5, _NearGlowRadius, dist);

                // Cono: coseno del ángulo entre el eje del haz y el punto.
                float cosA = dot(toP / max(dist, 0.0001), lightDir.xyz);
                float cosEdge = lightDir.w;
                float cone = smoothstep(cosEdge, lerp(cosEdge, 1.0, _EdgeFeather), cosA + noise * 0.15);

                // Distancia: se desvanece hacia el borde del rango, con el borde irregular por el ruido.
                float d = dist / range + noise * 0.5;
                float radial = 1.0 - smoothstep(1.0 - _EdgeFeather, 1.0, d);

                return saturate(max(cone * radial, near));
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = positionInputs.positionCS;
                OUT.worldPos = positionInputs.positionWS;
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.uvHidden = TRANSFORM_TEX(IN.uv, _HiddenMap);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);

                // Zonas sin luz: blanco y negro oscuro (misma idea que el "Grayscale" del tower defense).
                float luminance = dot(baseTex.rgb, float3(0.299, 0.587, 0.114));
                half3 unlit = luminance * _UnlitColor.rgb * _UnlitBrightness;

                float noise = (valueNoise(IN.worldPos.xz * _NoiseScale) - 0.5) * _NoiseStrength;

                float reveal = 0.0;       // unión de todos los haces
                float hiddenReveal = 0.0; // solo los haces del tipo que revela la tinta oculta
                half3 tintSum = half3(0, 0, 0);
                float weightSum = 0.0;

                int count = (int)_LRG_Count;
                for (int i = 0; i < MAX_LIGHTS; i++)
                {
                    if (i >= count) break;

                    float m = beamMask(IN.worldPos, _LRG_Pos[i], _LRG_Dir[i], noise);
                    reveal = max(reveal, m);
                    tintSum += _LRG_Color[i].rgb * m;
                    weightSum += m;

                    if (abs(_LRG_Color[i].a - _HiddenMapModeId) < 0.5)
                        hiddenReveal = max(hiddenReveal, m);
                }

                half3 tint = weightSum > 0.0001 ? tintSum / weightSum : half3(1, 1, 1);

                // Zonas con luz: el color real del suelo, ligeramente teñido por el color de la luz.
                half3 lit = baseTex.rgb * lerp(half3(1, 1, 1), tint, _LitTintStrength);
                half3 finalColor = lerp(unlit, lit, reveal);

                // Borde luminoso en el límite del haz (antes: la banda de fuego de la corrupción).
                float rim = smoothstep(0.0, _RimWidth, reveal) * (1.0 - smoothstep(_RimWidth, _RimWidth * 2.0, reveal));
                finalColor += tint * rim * _RimIntensity * step(0.0001, weightSum);

                // Tinta oculta: solo asoma bajo el tipo de luz correcto.
                float ink = SAMPLE_TEXTURE2D(_HiddenMap, sampler_HiddenMap, IN.uvHidden).r * hiddenReveal;
                finalColor += _HiddenColor.rgb * _HiddenIntensity * saturate(ink);

                return half4(finalColor, _Alpha * baseTex.a * _UnlitColor.a);
            }
            ENDHLSL
        }
    }
}
