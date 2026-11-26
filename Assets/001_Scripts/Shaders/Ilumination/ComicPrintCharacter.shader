// Personaje estilo comic impreso animado, inspirado en Spider-Verse (URP).
// - Cel shading duro con sombra de color
// - Sombras hechas de trama de puntos en dos tintas (cian y magenta) con angulos distintos
//   y un leve descalce de registro, como impresion offset mal alineada
// - Rayado a tinta en la sombra profunda
// - Contorno con "boil": el grosor tiembla por cuadro, como linea redibujada a mano
// - Todo lo que cambia en el tiempo se actualiza a _StepFPS (12 por defecto),
//   a juego con SteppedAnimator.cs
Shader "Custom/ComicPrintCharacter"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff (0 = apagado)", Range(0,1)) = 0

        [Header(Tiempo)]
        _StepFPS ("Cuadros por segundo", Range(1,30)) = 12

        [Header(Cel Shading)]
        _ShadowColor ("Tinte de sombra", Color) = (0.55,0.45,0.75,1)
        _ShadowThreshold ("Umbral de sombra", Range(0,1)) = 0.5
        _AmbientStrength ("Luz ambiente", Range(0,1)) = 0.2
        _RimColor ("Rim", Color) = (0.3,0.9,1,1)
        _RimPower ("Rim: ancho (menor = mas ancho)", Range(0.5,8)) = 3
        _RimThreshold ("Rim: corte", Range(0,1)) = 0.5

        [Header(Trama de impresion)]
        _ToneStart ("Trama: aparece bajo", Range(0,1)) = 0.6
        _ToneDensity ("Trama: densidad", Range(0,1.5)) = 1
        _ToneSpacing ("Trama: separacion (px)", Float) = 7
        _ToneInkA ("Tinta A", Color) = (0.2,0.75,1,1)
        _ToneInkB ("Tinta B", Color) = (1,0.3,0.65,1)
        _Misregister ("Descalce de registro (px)", Range(0,6)) = 2
        _ToneBoil ("Trama: temblor por cuadro (px)", Range(0,4)) = 1

        [Header(Tinta)]
        _InkColor ("Tinta", Color) = (0.05,0.03,0.1,1)
        _HatchThreshold ("Rayado: aparece bajo", Range(0,1)) = 0.28
        _HatchSpacing ("Rayado: separacion (px)", Float) = 5
        _HatchWidth ("Rayado: grosor (0-1)", Range(0.05,0.9)) = 0.3
        _HatchAngle ("Rayado: angulo (grados)", Range(0,180)) = 40

        [Header(Contorno)]
        _OutlineColor ("Color de contorno", Color) = (0.03,0.02,0.06,1)
        _OutlineWidth ("Grosor (px)", Range(0,12)) = 3
        _LineBoil ("Boil de linea", Range(0,1)) = 0.4
        _OutlineVertexAlpha ("Usar vertex color A como grosor", Range(0,1)) = 0
        _OutlineDepthOffset ("Empuje hacia atras", Range(0,0.05)) = 0.005
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4  _BaseColor;
            half   _Cutoff;
            float  _StepFPS;
            half4  _ShadowColor;
            float  _ShadowThreshold;
            float  _AmbientStrength;
            half4  _RimColor;
            float  _RimPower;
            float  _RimThreshold;
            float  _ToneStart;
            float  _ToneDensity;
            float  _ToneSpacing;
            half4  _ToneInkA;
            half4  _ToneInkB;
            float  _Misregister;
            float  _ToneBoil;
            half4  _InkColor;
            float  _HatchThreshold;
            float  _HatchSpacing;
            float  _HatchWidth;
            float  _HatchAngle;
            half4  _OutlineColor;
            float  _OutlineWidth;
            float  _LineBoil;
            float  _OutlineVertexAlpha;
            float  _OutlineDepthOffset;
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
            UNITY_VERTEX_OUTPUT_STEREO
        };

        // Numero de cuadro actual a la cadencia elegida
        float StepFrame() { return floor(_Time.y * _StepFPS); }

        float Hash11(float p)
        {
            p = frac(p * 0.1031);
            p *= p + 33.33;
            p *= p + p;
            return frac(p);
        }

        float Hash31(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.zyx + 31.32);
            return frac((p.x + p.y) * p.z);
        }

        float LineLayer(float2 px, float angleRad, float spacing, float width)
        {
            float s, c;
            sincos(angleRad, s, c);
            float u = dot(px, float2(-s, c)) / max(spacing, 1.0);
            float d = abs(frac(u) - 0.5) * 2.0;
            float aa = fwidth(u) * 2.0;
            return 1.0 - smoothstep(width - aa, width + aa, d);
        }

        float DotTone(float2 px, float angleRad, float spacing, float amount)
        {
            float s, c;
            sincos(angleRad, s, c);
            float2 q = float2(dot(px, float2(c, s)), dot(px, float2(-s, c))) / max(spacing, 1.0);
            float d = length(frac(q) - 0.5);
            float r = sqrt(saturate(amount)) * 0.72;
            float aa = fwidth(q.x) * 1.5;
            return (1.0 - smoothstep(r - aa, r + aa, d)) * step(0.001, amount);
        }

        Varyings VertCommon(Attributes IN)
        {
            Varyings OUT = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(IN);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

            OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
            OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
            OUT.normalWS   = TransformObjectToWorldNormal(IN.normalOS);
            OUT.uv         = TRANSFORM_TEX(IN.uv, _BaseMap);
            OUT.fogFactor  = ComputeFogFactor(OUT.positionCS.z);
            return OUT;
        }

        void AlphaClip(float2 uv)
        {
            half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * _BaseColor.a;
            clip(alpha - _Cutoff);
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

                half3 n = normalize(IN.normalWS);
                half3 v = normalize(GetWorldSpaceViewDir(IN.positionWS));
                Light ml = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));
                float light = (dot(n, ml.direction) * 0.5 + 0.5) * ml.shadowAttenuation * ml.distanceAttenuation;
                float lit = step(_ShadowThreshold, light);

                half3 col = lerp(albedo * _ShadowColor.rgb, albedo, lit) * min(ml.color, 1.5);
                col += albedo * SampleSH(n) * _AmbientStrength;

                float rim = pow(1.0 - saturate(dot(n, v)), _RimPower);
                col = lerp(col, _RimColor.rgb, step(_RimThreshold, rim) * lit * _RimColor.a);

                // --- Trama en dos tintas con descalce, que tiembla por cuadro ---
                float frame = StepFrame();
                float2 boil = (float2(Hash11(frame), Hash11(frame + 7.3)) - 0.5) * 2.0 * _ToneBoil;
                float2 px = IN.positionCS.xy + boil;
                float2 mis = float2(_Misregister, _Misregister * 0.5);

                float amt = saturate((_ToneStart - light) / max(_ToneStart, 0.001)) * _ToneDensity;
                float dotA = DotTone(px + mis, radians(15.0), _ToneSpacing, amt);
                float dotB = DotTone(px - mis, radians(75.0), _ToneSpacing, amt);
                col *= lerp(1.0, _ToneInkA.rgb, dotA);   // tintas sustractivas, como en papel
                col *= lerp(1.0, _ToneInkB.rgb, dotB);

                // --- Rayado en la sombra profunda ---
                float deep = 1.0 - step(_HatchThreshold, light);
                float hatch = LineLayer(px, radians(_HatchAngle), _HatchSpacing, _HatchWidth) * deep;
                col = lerp(col, _InkColor.rgb, hatch);

                col = MixFog(col, IN.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }

        // ================= Contorno con boil =================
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

                // Grosor distinto por vertice y por cuadro: la linea "hierve"
                float jitter = Hash31(IN.positionOS.xyz * 37.0 + StepFrame());
                float width = _OutlineWidth * lerp(1.0, IN.color.a, _OutlineVertexAlpha);
                width *= 1.0 + (jitter - 0.5) * 2.0 * _LineBoil;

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
