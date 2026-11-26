// Toon de personaje inspirado en el estilo manga/anime "bizarro" de los 80-90 (URP).
// - Cel shading duro con sombra teñida
// - Tramado a tinta (hatching y cross-hatching) en las zonas oscuras
// - Contorno grueso por casco invertido (grosor pintable con vertex color alpha)
// - Rim y especular duros
// - "Modo drama": remapea el personaje a una paleta de 3 colores, con opcion de negativo,
//   como los cambios de paleta en los momentos tensos del anime.
Shader "Custom/BizarreInkToon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff (0 = apagado)", Range(0,1)) = 0

        [Header(Cel Shading)]
        _ShadowColor ("Tinte de sombra", Color) = (0.45,0.3,0.6,1)
        _ShadowThreshold ("Umbral de sombra", Range(0,1)) = 0.5
        _ShadowSoftness ("Suavidad del corte", Range(0.001,0.2)) = 0.01
        _AmbientStrength ("Luz ambiente", Range(0,1)) = 0.25

        [Header(Tinta y tramado)]
        _InkColor ("Color de tinta", Color) = (0.05,0.03,0.08,1)
        _HatchThreshold1 ("Trama 1: aparece bajo", Range(0,1)) = 0.45
        _HatchThreshold2 ("Trama 2 (cruzada): aparece bajo", Range(0,1)) = 0.25
        _HatchSpacing ("Separacion de lineas (px)", Float) = 6
        _HatchWidth ("Grosor de linea (0-1)", Range(0.05,0.9)) = 0.3
        _HatchAngle ("Angulo (grados)", Range(0,180)) = 35
        _HatchWobble ("Temblor de pluma", Range(0,1)) = 0.3
        _HatchOpacity ("Opacidad de trama", Range(0,1)) = 0.9

        [Header(Contorno)]
        _OutlineColor ("Color de contorno", Color) = (0.03,0.02,0.05,1)
        _OutlineWidth ("Grosor (px)", Range(0,12)) = 3
        _OutlineVertexAlpha ("Usar vertex color A como grosor", Range(0,1)) = 0
        _OutlineDepthOffset ("Empuje hacia atras", Range(0,0.05)) = 0.005

        [Header(Brillos)]
        _RimColor ("Rim", Color) = (1,0.85,0.3,1)
        _RimPower ("Rim: ancho (menor = mas ancho)", Range(0.5,8)) = 3
        _RimThreshold ("Rim: corte", Range(0,1)) = 0.5
        _SpecColor ("Especular", Color) = (1,1,1,1)
        _SpecThreshold ("Especular: tamaño (mayor = mas chico)", Range(0.8,1)) = 0.97

        [Header(Modo drama)]
        _DramaBlend ("Drama: mezcla", Range(0,1)) = 0
        _DramaInvert ("Drama: negativo", Range(0,1)) = 0
        _DramaDark ("Drama: oscuro", Color) = (0.25,0.05,0.35,1)
        _DramaMid ("Drama: medio", Color) = (0.1,0.75,0.55,1)
        _DramaLight ("Drama: claro", Color) = (1,0.9,0.2,1)
        _DramaSplit1 ("Drama: corte oscuro/medio", Range(0,1)) = 0.33
        _DramaSplit2 ("Drama: corte medio/claro", Range(0,1)) = 0.66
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
            half4  _ShadowColor;
            float  _ShadowThreshold;
            float  _ShadowSoftness;
            float  _AmbientStrength;
            half4  _InkColor;
            float  _HatchThreshold1;
            float  _HatchThreshold2;
            float  _HatchSpacing;
            float  _HatchWidth;
            float  _HatchAngle;
            float  _HatchWobble;
            float  _HatchOpacity;
            half4  _OutlineColor;
            float  _OutlineWidth;
            float  _OutlineVertexAlpha;
            float  _OutlineDepthOffset;
            half4  _RimColor;
            float  _RimPower;
            float  _RimThreshold;
            half4  _SpecColor;
            float  _SpecThreshold;
            float  _DramaBlend;
            float  _DramaInvert;
            half4  _DramaDark;
            half4  _DramaMid;
            half4  _DramaLight;
            float  _DramaSplit1;
            float  _DramaSplit2;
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

        // Una capa de lineas paralelas en espacio de pantalla, antialiasada.
        float HatchLayer(float2 px, float angleRad)
        {
            float s, c;
            sincos(angleRad, s, c);
            float2 dir  = float2(c, s);
            float2 perp = float2(-s, c);

            float u = dot(px, perp) / max(_HatchSpacing, 1.0);
            // Temblor: la linea ondula a lo largo de su recorrido, como trazo a mano
            u += sin(dot(px, dir) * 0.045 + floor(u) * 1.7) * 0.12 * _HatchWobble;

            float d  = abs(frac(u) - 0.5) * 2.0;     // 0 en el centro de la linea, 1 entre lineas
            float aa = fwidth(u) * 2.0;
            return 1.0 - smoothstep(_HatchWidth - aa, _HatchWidth + aa, d);
        }

        // Remapeo a paleta de 3 tonos (posterizado duro)
        half3 DramaPalette(half3 col)
        {
            float lum = dot(col, float3(0.299, 0.587, 0.114));
            lum = lerp(lum, 1.0 - lum, _DramaInvert);
            half3 p = _DramaDark.rgb;
            p = lerp(p, _DramaMid.rgb,   step(_DramaSplit1, lum));
            p = lerp(p, _DramaLight.rgb, step(_DramaSplit2, lum));
            return p;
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
                half atten = ml.shadowAttenuation * ml.distanceAttenuation;

                // --- Cel: half-lambert cortado en dos bandas ---
                float halfL = dot(n, ml.direction) * 0.5 + 0.5;
                float light = halfL * atten;
                float lit = smoothstep(_ShadowThreshold - _ShadowSoftness,
                                       _ShadowThreshold + _ShadowSoftness, light);

                half3 lightCol = min(ml.color, 1.5);
                half3 col = lerp(albedo * _ShadowColor.rgb, albedo, lit) * lightCol;
                col += albedo * SampleSH(n) * _AmbientStrength;

                // --- Especular duro ---
                half3 h = normalize(ml.direction + v);
                col += _SpecColor.rgb * step(_SpecThreshold, saturate(dot(n, h))) * lit;

                // --- Rim duro (solo del lado iluminado, al estilo contraluz de color) ---
                float rim = pow(1.0 - saturate(dot(n, v)), _RimPower);
                col = lerp(col, _RimColor.rgb, step(_RimThreshold, rim) * lit * _RimColor.a);

                // --- Modo drama ---
                col = lerp(col, DramaPalette(col), _DramaBlend);

                // --- Tramado a tinta (despues del drama, asi la tinta se mantiene) ---
                float2 px = IN.positionCS.xy;
                float angle = radians(_HatchAngle);
                float h1 = HatchLayer(px, angle) * (1.0 - smoothstep(_HatchThreshold1 - 0.03, _HatchThreshold1 + 0.03, light));
                float h2 = HatchLayer(px + 3.0, angle + HALF_PI) * (1.0 - smoothstep(_HatchThreshold2 - 0.03, _HatchThreshold2 + 0.03, light));
                float ink = saturate(max(h1, h2)) * _HatchOpacity;
                col = lerp(col, _InkColor.rgb, ink);

                col = MixFog(col, IN.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }

        // ================= Contorno (casco invertido) =================
        // URP dibuja este pase ademas del Forward porque usa el tag SRPDefaultUnlit.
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
                // Grosor constante en pixeles sin importar la distancia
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
