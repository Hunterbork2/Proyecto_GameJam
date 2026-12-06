Shader "Investigator/LightRevealGround"
{
    // Suelo que se revela con la luz.
    //   El suelo está en blanco y negro OSCURO y recupera su color dentro del haz de cada linterna
    //           (la cabeza del jugador y la que dejó en el suelo), de forma GRADUAL, y vuelve a oscurecerse
    //           unos segundos después de que la luz se va. Se conserva el ruido (borde irregular) y la banda
    //           luminosa del borde. La "tinta oculta" solo asoma bajo el tipo de luz indicado.
    //
    // Cómo recuerda lo iluminado: LightRevealDriver mantiene un mapa visto desde arriba (_LRG_Map) donde cada
    // zona sube mientras la toca el haz y baja sola después. Los tiempos y el tamaño del mapa se ajustan en el
    // LightRevealDriver, no aquí. Sin driver (o con 'Use Ground Memory' apagado) cae a un modo directo, sin memoria.
    //
    // SUELO O PARED: el selector "Origen de la luz" (_RevealSource) decide cómo se mide la luz sobre ESTA superficie:
    //   Suelo con mapa     -> lee el mapa visto desde arriba del LightRevealDriver (gradual, con memoria). SOLO sirve para suelos horizontales.
    //   Directo 3D         -> mide el haz en el punto REAL de cada píxel: funciona en paredes, techos y cualquier ángulo (instantáneo, sin memoria).
    //   Mapa propio        -> como el anterior pero con memoria gradual, usando un LightRevealSurfaceMap colocado sobre la pared.
    //
    // Limitación: el shader NO sabe de paredes (mide cono + distancia sobre un plano). La oclusión real
    // (¿hay una pared en medio?) la resuelve LightEmitter para la lógica de Illuminable.

    Properties
    {
        [Enum(Suelo con mapa,0,Directo 3D,1,Mapa propio,2)] _RevealSource ("Origen de la luz: suelo, cualquier superficie o pared con memoria", Float) = 0
        _BaseMap ("Textura base", 2D) = "white" {}
        _UnlitColor ("Tinte de las zonas sin luz", Color) = (0.55, 0.6, 0.7, 1)
        _UnlitBrightness ("Brillo de las zonas sin luz", Range(0, 1)) = 0.2

        [Header(Zona con luz)]
        [Enum(Color de la luz,0,Color libre,1,Luz por color libre,2)] _LitTintMode ("Origen del tinte de la zona con luz", Float) = 0
        _LitCustomColor ("Color libre (modos 1 y 2)", Color) = (1, 1, 1, 1)
        _LitTintStrength ("Intensidad del tinte (0 = color natural del suelo)", Range(0, 1)) = 0.5
        _LitAlpha ("Opacidad de la zona con luz", Range(0, 1)) = 1

        [Header(Borde luminoso)]
        _RimWidth ("Ancho del borde luminoso", Range(0, 1)) = 0.25
        _RimIntensity ("Intensidad del borde luminoso", Range(0, 3)) = 0.8

        [Header(Tinta oculta)]
        _HiddenMap ("Mapa de tinta oculta (canal R = mascara)", 2D) = "black" {}
        _HiddenMapModeId ("ID del tipo de luz que la revela (LightModeSO.shaderId)", Float) = 1
        _HiddenColor ("Color de la tinta oculta (su Alpha = opacidad de la tinta)", Color) = (0.65, 0.3, 1, 1)
        [Enum(Aditiva,0,Mezcla,1)] _HiddenBlendMode ("Como se aplica la tinta", Float) = 0
        [Toggle] _HiddenIndependentAlpha ("La tinta se ve aunque el suelo sea translucido", Float) = 1
        _HiddenIntensity ("Intensidad de la tinta oculta", Range(0, 4)) = 2

        [Header(Solo modo directo sin memoria)]
        _DirectEdgeFeather ("Suavizado del borde del haz", Range(0.01, 1)) = 0.35
        _DirectNoiseScale ("Escala del ruido", Float) = 3.0
        _DirectNoiseStrength ("Fuerza del ruido", Range(0, 1)) = 0.35
        _DirectNearGlowRadius ("Halo alrededor de la fuente (m)", Float) = 1.5

        // Los pone LightRevealSurfaceMap por script (modo "Mapa propio"). No tocar.
        [HideInInspector] _SurfMap ("", 2D) = "black" {}
        [HideInInspector] _SurfOrigin ("", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SurfRight ("", Vector) = (1, 0, 0, 0)
        [HideInInspector] _SurfUp ("", Vector) = (0, 1, 0, 0)
        [HideInInspector] _SurfMapEnabled ("", Float) = 0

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
            #include "LightRevealCommon.hlsl"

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

            // Mapa de memoria (global, lo asigna LightRevealDriver)
            TEXTURE2D(_LRG_Map);
            SAMPLER(sampler_LRG_Map);

            // Mapa propio de esta pared (por renderer, lo asigna LightRevealSurfaceMap)
            TEXTURE2D(_SurfMap);
            SAMPLER(sampler_SurfMap);
            float4 _LRG_MapRect;
            float _LRG_MapEnabled;

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _HiddenMap_ST;
                float4 _UnlitColor;
                float _UnlitBrightness;
                float _LitTintStrength;
                float _LitTintMode;
                float4 _LitCustomColor;
                float _LitAlpha;
                float _RevealSource;
                float4 _SurfOrigin;
                float4 _SurfRight;
                float4 _SurfUp;
                float _SurfMapEnabled;
                float _RimWidth;
                float _RimIntensity;
                float _HiddenMapModeId;
                float4 _HiddenColor;
                float _HiddenBlendMode;
                float _HiddenIndependentAlpha;
                float _HiddenIntensity;
                float _DirectEdgeFeather;
                float _DirectNoiseScale;
                float _DirectNoiseStrength;
                float _DirectNearGlowRadius;
                float _Alpha;
            CBUFFER_END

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

                float reveal = 0.0;
                float hiddenReveal = 0.0;
                half3 tint = half3(1, 1, 1);

                // De dónde sale la luz de ESTA superficie (ver la cabecera del shader).
                bool useGroundMap = _RevealSource < 0.5 && _LRG_MapEnabled > 0.5;
                bool useSurfMap = _RevealSource > 1.5 && _SurfMapEnabled > 0.5;

                float4 state = float4(0, 0, 0, 0);
                bool hasState = false;

                if (useGroundMap)
                {
                    // --- Suelo con memoria: se lee el mapa visto desde arriba (plano horizontal) ---
                    float2 mapUV = (IN.worldPos.xz - _LRG_MapRect.xy) / max(_LRG_MapRect.zw, 0.0001);
                    float inside = step(0.0, mapUV.x) * step(mapUV.x, 1.0) * step(0.0, mapUV.y) * step(mapUV.y, 1.0);
                    state = SAMPLE_TEXTURE2D_LOD(_LRG_Map, sampler_LRG_Map, saturate(mapUV), 0) * inside;
                    hasState = true;
                }
                else if (useSurfMap)
                {
                    // --- Pared con memoria: el mapa propio está orientado sobre la pared (plano arbitrario) ---
                    float3 d = IN.worldPos - _SurfOrigin.xyz;
                    float2 mapUV = float2(dot(d, _SurfRight.xyz) / max(dot(_SurfRight.xyz, _SurfRight.xyz), 0.0001),
                                          dot(d, _SurfUp.xyz) / max(dot(_SurfUp.xyz, _SurfUp.xyz), 0.0001));
                    float inside = step(0.0, mapUV.x) * step(mapUV.x, 1.0) * step(0.0, mapUV.y) * step(mapUV.y, 1.0);
                    state = SAMPLE_TEXTURE2D_LOD(_SurfMap, sampler_SurfMap, saturate(mapUV), 0) * inside;
                    hasState = true;
                }

                if (hasState)
                {
                    reveal = saturate(state.r);
                    int modeIndex = (int)clamp(round(state.b), 0.0, (float)(MAX_LIGHTS - 1));
                    tint = _LRG_ModeColors[modeIndex].rgb;
                    hiddenReveal = reveal * (abs(state.b - _HiddenMapModeId) < 0.5 ? 1.0 : 0.0);
                }
                else
                {
                    // --- Directo 3D (o sin mapa): se mide el haz en el PUNTO REAL del píxel: sirve en suelo, pared o techo ---
                    float noise = (LRG_ValueNoise(IN.worldPos.xz * _DirectNoiseScale + IN.worldPos.yy * (_DirectNoiseScale * 0.71)) - 0.5) * _DirectNoiseStrength;
                    half3 tintSum = half3(0, 0, 0);
                    float weightSum = 0.0;

                    int count = (int)_LRG_Count;
                    for (int i = 0; i < MAX_LIGHTS; i++)
                    {
                        if (i >= count) break;

                        float m = LRG_BeamMask(IN.worldPos, i, _DirectEdgeFeather, _DirectNearGlowRadius, noise);
                        reveal = max(reveal, m);
                        tintSum += _LRG_Color[i].rgb * m;
                        weightSum += m;

                        if (abs(_LRG_Color[i].a - _HiddenMapModeId) < 0.5)
                            hiddenReveal = max(hiddenReveal, m);
                    }
                    if (weightSum > 0.0001) tint = tintSum / weightSum;
                    reveal = saturate(reveal);
                }

                // Tinte de la zona con luz: A) el color de la luz, B) un color libre, o C) los dos multiplicados.
                half3 litTint = tint;
                if (_LitTintMode > 1.5) litTint = tint * _LitCustomColor.rgb;
                else if (_LitTintMode > 0.5) litTint = _LitCustomColor.rgb;

                // Zonas con luz: el color real del suelo teñido por 'litTint' (0 de intensidad = sin teñir).
                half3 lit = baseTex.rgb * lerp(half3(1, 1, 1), litTint, _LitTintStrength);
                half3 finalColor = lerp(unlit, lit, reveal);

                // Borde luminoso en el límite del haz (se ve mientras la zona sube o baja).
                float rim = smoothstep(0.0, _RimWidth, reveal) * (1.0 - smoothstep(_RimWidth, _RimWidth * 2.0, reveal));
                finalColor += litTint * rim * _RimIntensity * step(0.0001, reveal);

                // Tinta oculta: solo asoma bajo el tipo de luz correcto.
                float ink = SAMPLE_TEXTURE2D(_HiddenMap, sampler_HiddenMap, IN.uvHidden).r * hiddenReveal;
                // La OPACIDAD de la tinta es el Alpha de _HiddenColor, independiente de la opacidad de las zonas con y sin luz.
                float inkAmount = saturate(ink) * _HiddenColor.a;
                half3 inkColor = _HiddenColor.rgb * _HiddenIntensity;
                if (_HiddenBlendMode > 0.5) finalColor = lerp(finalColor, inkColor, inkAmount); // Mezcla: pintada encima del suelo
                else finalColor += inkColor * inkAmount;                                        // Aditiva: brilla (como antes)

                // Opacidad: la de la zona sin luz se mezcla con la de la zona con luz según cuánto esté revelada.
                float alpha = _Alpha * baseTex.a * lerp(_UnlitColor.a, _LitAlpha, reveal);

                // Con 'translucido' el suelo puede ser casi transparente y la tinta aun asi se ve con SU opacidad: nunca queda más tenue que ella.
                if (_HiddenIndependentAlpha > 0.5) alpha = max(alpha, inkAmount * _Alpha);
                return half4(finalColor, alpha);
            }
            ENDHLSL
        }
    }
}
