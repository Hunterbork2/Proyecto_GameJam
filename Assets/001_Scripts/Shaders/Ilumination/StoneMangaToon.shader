// Toon de personaje inspirado en el estilo de manga de Dr. Stone (URP).
// - Cel shading de 3 zonas: luz / trama de puntos (screentone) / tramado fino de pluma
// - Modo manga monocromo (tinta sobre papel)
// - Rim blanco duro, contorno por casco invertido
// - Petrificacion: el personaje se convierte en piedra por zonas, con grietas de Voronoi,
//   y puede conservar las grietas como cicatrices despues de "despetrificarse".
Shader "Custom/StoneMangaToon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff (0 = apagado)", Range(0,1)) = 0

        [Header(Cel Shading)]
        _ShadowColor ("Tinte de sombra", Color) = (0.55,0.5,0.6,1)
        _ShadowThreshold ("Umbral de sombra", Range(0,1)) = 0.55
        _ShadowSoftness ("Suavidad del corte", Range(0.001,0.2)) = 0.01
        _AmbientStrength ("Luz ambiente", Range(0,1)) = 0.25

        [Header(Manga)]
        _MangaMono ("Monocromo (0 color, 1 manga)", Range(0,1)) = 0
        _PaperColor ("Papel", Color) = (0.97,0.95,0.9,1)
        _InkColor ("Tinta", Color) = (0.05,0.05,0.06,1)

        [Header(Screentone)]
        _ToneStart ("Trama: aparece bajo", Range(0,1)) = 0.6
        _ToneSpacing ("Trama: separacion de puntos (px)", Float) = 5
        _ToneDensity ("Trama: densidad", Range(0,1.5)) = 1
        _ToneAngle ("Trama: angulo (grados)", Range(0,90)) = 45

        [Header(Tramado de pluma)]
        _HatchThreshold ("Pluma: aparece bajo", Range(0,1)) = 0.3
        _HatchSpacing ("Pluma: separacion (px)", Float) = 3
        _HatchWidth ("Pluma: grosor (0-1)", Range(0.05,0.9)) = 0.25
        _HatchAngle ("Pluma: angulo (grados)", Range(0,180)) = 120
        _HatchOpacity ("Pluma: opacidad", Range(0,1)) = 0.85

        [Header(Brillos)]
        _RimColor ("Rim", Color) = (1,1,1,1)
        _RimPower ("Rim: ancho (menor = mas ancho)", Range(0.5,8)) = 4
        _RimThreshold ("Rim: corte", Range(0,1)) = 0.45

        [Header(Contorno)]
        _OutlineColor ("Color de contorno", Color) = (0.03,0.03,0.04,1)
        _OutlineWidth ("Grosor (px)", Range(0,12)) = 2
        _OutlineVertexAlpha ("Usar vertex color A como grosor", Range(0,1)) = 0
        _OutlineDepthOffset ("Empuje hacia atras", Range(0,0.05)) = 0.005

        [Header(Petrificacion)]
        _Petrify ("Progreso (0 carne, 1 piedra)", Range(0,1)) = 0
        _PetrifyMask ("Orden de petrificacion (R, opcional)", 2D) = "gray" {}
        _PetrifyMaskWeight ("Peso de la mascara vs ruido", Range(0,1)) = 0
        _PetrifyEdge ("Ancho del frente", Range(0.001,0.2)) = 0.03
        _StoneColor ("Piedra", Color) = (0.62,0.62,0.58,1)
        _StoneScale ("Piedra: escala del grano", Float) = 40
        _StoneContrast ("Piedra: contraste del grano", Range(0,1)) = 0.35
        _CrackScale ("Grietas: escala", Float) = 12
        _CrackWidth ("Grietas: grosor", Range(0.005,0.2)) = 0.04
        _CrackScars ("Grietas: cicatrices en la carne", Range(0,1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_BaseMap);      SAMPLER(sampler_BaseMap);
        TEXTURE2D(_PetrifyMask);  SAMPLER(sampler_PetrifyMask);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _PetrifyMask_ST;
            half4  _BaseColor;
            half   _Cutoff;
            half4  _ShadowColor;
            float  _ShadowThreshold;
            float  _ShadowSoftness;
            float  _AmbientStrength;
            float  _MangaMono;
            half4  _PaperColor;
            half4  _InkColor;
            float  _ToneStart;
            float  _ToneSpacing;
            float  _ToneDensity;
            float  _ToneAngle;
            float  _HatchThreshold;
            float  _HatchSpacing;
            float  _HatchWidth;
            float  _HatchAngle;
            float  _HatchOpacity;
            half4  _RimColor;
            float  _RimPower;
            float  _RimThreshold;
            half4  _OutlineColor;
            float  _OutlineWidth;
            float  _OutlineVertexAlpha;
            float  _OutlineDepthOffset;
            float  _Petrify;
            float  _PetrifyMaskWeight;
            float  _PetrifyEdge;
            half4  _StoneColor;
            float  _StoneScale;
            float  _StoneContrast;
            float  _CrackScale;
            float  _CrackWidth;
            float  _CrackScars;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float4 color      : COLOR;
            float2 uv         : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv         : TEXCOORD0;
            float3 normalWS   : TEXCOORD1;
            float3 positionWS : TEXCOORD2;
            float  fogFactor  : TEXCOORD3;
            float2 rawUV      : TEXCOORD4;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings VertCommon(Attributes IN)
        {
            Varyings OUT = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(IN);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

            OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
            OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
            OUT.normalWS   = TransformObjectToWorldNormal(IN.normalOS);
            OUT.uv         = TRANSFORM_TEX(IN.uv, _BaseMap);
            OUT.rawUV      = IN.uv;
            OUT.fogFactor  = ComputeFogFactor(OUT.positionCS.z);
            return OUT;
        }

        void AlphaClip(float2 uv)
        {
            half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * _BaseColor.a;
            clip(alpha - _Cutoff);
        }

        // ---------- Ruido ----------
        float Hash21(float2 p)
        {
            float3 p3 = frac(float3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
        }

        float2 Hash22(float2 p)
        {
            float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.xx + p3.yz) * p3.zy);
        }

        float ValueNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = Hash21(i);
            float b = Hash21(i + float2(1, 0));
            float c = Hash21(i + float2(0, 1));
            float d = Hash21(i + float2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        float Fbm(float2 p)
        {
            float v = 0.0, amp = 0.5;
            [unroll] for (int o = 0; o < 4; o++)
            {
                v += ValueNoise(p) * amp;
                p = p * 2.03 + 17.1;
                amp *= 0.5;
            }
            return v;
        }

        // Distancia al borde de celda de Voronoi (F2 - F1): 0 justo sobre la grieta.
        float VoronoiEdge(float2 p)
        {
            float2 cell = floor(p);
            float2 f = frac(p);
            float f1 = 8.0, f2 = 8.0;
            [unroll] for (int y = -1; y <= 1; y++)
            [unroll] for (int x = -1; x <= 1; x++)
            {
                float2 g = float2(x, y);
                float2 o = Hash22(cell + g);
                float d = length(g + o - f);
                if (d < f1) { f2 = f1; f1 = d; }
                else if (d < f2) { f2 = d; }
            }
            return f2 - f1;
        }

        // Lineas paralelas en pantalla, antialiasadas
        float LineLayer(float2 px, float angleRad, float spacing, float width)
        {
            float s, c;
            sincos(angleRad, s, c);
            float u = dot(px, float2(-s, c)) / max(spacing, 1.0);
            float d = abs(frac(u) - 0.5) * 2.0;
            float aa = fwidth(u) * 2.0;
            return 1.0 - smoothstep(width - aa, width + aa, d);
        }

        // Trama de puntos (screentone). amount 0..1 = tamaño del punto
        float DotTone(float2 px, float angleRad, float spacing, float amount)
        {
            float s, c;
            sincos(angleRad, s, c);
            float2 q = float2(dot(px, float2(c, s)), dot(px, float2(-s, c))) / max(spacing, 1.0);
            float2 f = frac(q) - 0.5;
            float d = length(f);
            float r = sqrt(saturate(amount)) * 0.72;   // 0.72 ~ puntos que se tocan al maximo
            float aa = fwidth(q.x) * 1.5;
            return (1.0 - smoothstep(r - aa, r + aa, d)) * step(0.001, amount);
        }
        ENDHLSL

        // ================= Color =================
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex VertCommon
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                clip(tex.a * _BaseColor.a - _Cutoff);
                half3 albedo = tex.rgb * _BaseColor.rgb;

                // --- Petrificacion: decide que zonas son piedra ---
                float2 uv = IN.rawUV;
                float field = Fbm(uv * 6.0);
                float maskVal = SAMPLE_TEXTURE2D(_PetrifyMask, sampler_PetrifyMask, TRANSFORM_TEX(uv, _PetrifyMask)).r;
                field = lerp(field, maskVal, _PetrifyMaskWeight);
                float progress = _Petrify * (1.0 + _PetrifyEdge * 2.0) - _PetrifyEdge;
                float stone = smoothstep(field - _PetrifyEdge, field + _PetrifyEdge, progress);
                stone = (_Petrify >= 1.0) ? 1.0 : stone;

                float grain = Fbm(uv * _StoneScale);
                half3 stoneAlbedo = _StoneColor.rgb * (1.0 + (grain - 0.5) * 2.0 * _StoneContrast);
                albedo = lerp(albedo, stoneAlbedo, stone);

                // --- Luz ---
                half3 n = normalize(IN.normalWS);
                half3 v = normalize(GetWorldSpaceViewDir(IN.positionWS));
                Light ml = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));
                half atten = ml.shadowAttenuation * ml.distanceAttenuation;

                float light = (dot(n, ml.direction) * 0.5 + 0.5) * atten;
                float lit = smoothstep(_ShadowThreshold - _ShadowSoftness,
                                       _ShadowThreshold + _ShadowSoftness, light);

                half3 col = lerp(albedo * _ShadowColor.rgb, albedo, lit) * min(ml.color, 1.5);
                col += albedo * SampleSH(n) * _AmbientStrength;

                // --- Rim blanco duro ---
                float rim = pow(1.0 - saturate(dot(n, v)), _RimPower);
                col = lerp(col, _RimColor.rgb, step(_RimThreshold, rim) * lit * _RimColor.a);

                // --- Monocromo: tinta sobre papel ---
                float lum = dot(col, float3(0.299, 0.587, 0.114));
                half3 mono = lerp(_InkColor.rgb, _PaperColor.rgb, saturate(lum * 1.15));
                col = lerp(col, mono, _MangaMono);

                // --- Screentone en sombras medias ---
                float2 px = IN.positionCS.xy;
                float toneAmount = saturate((_ToneStart - light) / max(_ToneStart, 0.001)) * _ToneDensity;
                float tone = DotTone(px, radians(_ToneAngle), _ToneSpacing, toneAmount);

                // --- Pluma fina en sombras profundas ---
                float deep = 1.0 - smoothstep(_HatchThreshold - 0.03, _HatchThreshold + 0.03, light);
                float hatch = LineLayer(px, radians(_HatchAngle), _HatchSpacing, _HatchWidth) * deep * _HatchOpacity;

                // --- Grietas: en la piedra y, opcional, como cicatrices en la carne ---
                float edge = VoronoiEdge(uv * _CrackScale);
                float aa = fwidth(edge) * 1.5;
                float crack = 1.0 - smoothstep(_CrackWidth - aa, _CrackWidth + aa, edge);
                crack *= max(stone, _CrackScars);

                float ink = saturate(max(max(tone * 0.9, hatch), crack));
                col = lerp(col, _InkColor.rgb, ink);

                col = MixFog(col, IN.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }

        // ================= Contorno (casco invertido) =================
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex VertOutline
            #pragma fragment FragOutline
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            Varyings VertOutline(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS   = TransformObjectToWorldNormal(IN.normalOS);
                float4 positionCS = TransformWorldToHClip(positionWS);
                float2 normalCS   = mul((float3x3)GetWorldToHClipMatrix(), normalWS).xy;

                float width = _OutlineWidth * lerp(1.0, IN.color.a, _OutlineVertexAlpha);
                float2 offset = normalize(normalCS + 1e-5) * width * 2.0 / _ScaledScreenParams.xy;
                positionCS.xy += offset * positionCS.w;

                #if UNITY_REVERSED_Z
                    positionCS.z -= _OutlineDepthOffset * positionCS.w;
                #else
                    positionCS.z += _OutlineDepthOffset * positionCS.w;
                #endif

                OUT.positionCS = positionCS;
                OUT.uv         = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogFactor  = ComputeFogFactor(positionCS.z);
                return OUT;
            }

            half4 FragOutline(Varyings IN) : SV_Target
            {
                AlphaClip(IN.uv);
                return half4(MixFog(_OutlineColor.rgb, IN.fogFactor), 1.0);
            }
            ENDHLSL
        }

        // ================= Sombras =================
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex VertShadow
            #pragma fragment FragDepth
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            float3 _LightDirection;
            float3 _LightPosition;

            Varyings VertShadow(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);

                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS   = TransformObjectToWorldNormal(IN.normalOS);

                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDir = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDir));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, positionCS.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, positionCS.w * UNITY_NEAR_CLIP_VALUE);
                #endif

                OUT.positionCS = positionCS;
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 FragDepth(Varyings IN) : SV_Target
            {
                AlphaClip(IN.uv);
                return 0;
            }
            ENDHLSL
        }

        // ================= Profundidad =================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex VertCommon
            #pragma fragment FragDepth
            #pragma multi_compile_instancing

            half4 FragDepth(Varyings IN) : SV_Target
            {
                AlphaClip(IN.uv);
                return IN.positionCS.z;
            }
            ENDHLSL
        }

        // ================= Profundidad + normales (SSAO) =================
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex VertCommon
            #pragma fragment FragDepthNormals
            #pragma multi_compile_instancing

            half4 FragDepthNormals(Varyings IN) : SV_Target
            {
                AlphaClip(IN.uv);
                return half4(normalize(IN.normalWS), 0.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
