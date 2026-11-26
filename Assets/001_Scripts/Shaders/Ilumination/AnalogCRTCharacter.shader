// Distorsion analoga tipo TV de tubo para UN personaje (URP).
// Se aplica como material: solo afecta a los meshes que lo usan.
// Vertex: desgarro horizontal por bandas, ondulacion de sync y barra que recorre el cuerpo.
// Color: rotacion de tono en espacio YIQ (como un error de fase NTSC), separacion RGB,
//        scanlines, ruido y parpadeo.
Shader "Custom/AnalogCRTCharacter"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff (0 = apagado)", Range(0,1)) = 0

        [Header(Master)]
        _Intensity ("Intensidad general", Range(0,1)) = 1
        _BurstRate ("Rafagas: cambios por segundo", Float) = 3
        _BurstChance ("Rafagas: probabilidad", Range(0,1)) = 0.35
        _IdleAmount ("Nivel entre rafagas", Range(0,1)) = 0.15

        [Header(Vertex)]
        _TearAmount ("Desgarro: distancia (m)", Float) = 0.12
        _BandDensity ("Desgarro: bandas por metro", Float) = 14
        _TearRate ("Desgarro: cambios por segundo", Float) = 12
        _TearChance ("Desgarro: probabilidad por banda", Range(0,1)) = 0.3
        _WobbleAmount ("Ondulacion: distancia (m)", Float) = 0.015
        _WobbleFreq ("Ondulacion: frecuencia", Float) = 9
        _WobbleSpeed ("Ondulacion: velocidad", Float) = 6
        _RollSpeed ("Barra: velocidad (m/s)", Float) = 0.6
        _RollPeriod ("Barra: separacion (m)", Float) = 2.5
        _RollWidth ("Barra: grosor (m)", Float) = 0.12
        _RollPush ("Barra: empuje (m)", Float) = 0.06

        [Header(Color)]
        _HueShift ("Tono: desfase fijo (grados)", Range(-180,180)) = 0
        _HueJitter ("Tono: variacion (grados)", Range(0,180)) = 90
        _HueDriftSpeed ("Tono: velocidad de deriva", Float) = 0.7
        _Saturation ("Saturacion", Range(0,3)) = 1.4
        _ChromaSplit ("Separacion RGB (UV)", Range(0,0.02)) = 0.004
        _ScanlineCount ("Scanlines: cantidad en pantalla", Float) = 240
        _ScanlineStrength ("Scanlines: fuerza", Range(0,1)) = 0.35
        _NoiseStrength ("Ruido", Range(0,1)) = 0.12
        _Flicker ("Parpadeo", Range(0,1)) = 0.15
        _RollGlow ("Barra: brillo", Range(0,2)) = 0.6
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        // Todas las propiedades del material van aqui (compatibilidad con SRP Batcher).
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4  _BaseColor;
            half   _Cutoff;
            float  _Intensity;
            float  _BurstRate;
            float  _BurstChance;
            float  _IdleAmount;
            float  _TearAmount;
            float  _BandDensity;
            float  _TearRate;
            float  _TearChance;
            float  _WobbleAmount;
            float  _WobbleFreq;
            float  _WobbleSpeed;
            float  _RollSpeed;
            float  _RollPeriod;
            float  _RollWidth;
            float  _RollPush;
            float  _HueShift;
            float  _HueJitter;
            float  _HueDriftSpeed;
            float  _Saturation;
            float  _ChromaSplit;
            float  _ScanlineCount;
            float  _ScanlineStrength;
            float  _NoiseStrength;
            float  _Flicker;
            float  _RollGlow;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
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

        // ---------- Ruido ----------
        float Hash11(float p)
        {
            p = frac(p * 0.1031);
            p *= p + 33.33;
            p *= p + p;
            return frac(p);
        }

        float Hash21(float2 p)
        {
            float3 p3 = frac(float3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
        }

        // ---------- Piezas compartidas por vertex y fragment ----------
        // Nivel de glitch: sube en rafagas irregulares en vez de ser constante.
        float GlitchLevel()
        {
            float tick  = floor(_Time.y * _BurstRate);
            float burst = step(1.0 - _BurstChance, Hash11(tick));
            return _Intensity * lerp(_IdleAmount, 1.0, burst);
        }

        // Valor aleatorio 0..1 por banda horizontal, cambia varias veces por segundo.
        float BandRandom(float worldY)
        {
            float band = floor(worldY * _BandDensity);
            float tick = floor(_Time.y * _TearRate);
            return Hash21(float2(band, tick));
        }

        // Barra de "vertical hold" que recorre el cuerpo. 1 en el centro, 0 fuera.
        float RollBar(float worldY)
        {
            float period = max(_RollPeriod, 0.001);
            float d = frac((worldY - _Time.y * _RollSpeed) / period);
            d = min(d, 1.0 - d) * period;
            return 1.0 - smoothstep(0.0, max(_RollWidth, 0.0001), d);
        }

        // Desplazamiento horizontal (hacia la derecha de la camara), en espacio mundo.
        // Se hace en mundo para que la sombra proyectada tambien se deforme igual.
        float3 CRTDisplace(float3 positionWS)
        {
            float3 pivot = GetObjectToWorldMatrix()._m03_m13_m23;
            float3 toCam = _WorldSpaceCameraPos - pivot;
            float3 right = normalize(cross(float3(0.0, 1.0, 0.0), toCam) + float3(1e-5, 0.0, 0.0));

            float y = positionWS.y;

            // 1) Ondulacion continua (sync horizontal inestable)
            float wobble = 0; //sin(y * _WobbleFreq + _Time.y * _WobbleSpeed) * _WobbleAmount;

            // 2) Desgarro: algunas bandas saltan de lado
            float r    = BandRandom(y);
            float dir  = Hash21(float2(floor(_Time.y * _TearRate) + 17.0, floor(y * _BandDensity))) * 2.0 - 1.0;
            float tear = step(1.0 - _TearChance, r) * dir * _TearAmount;

            // 3) Barra que sube empujando la silueta
            float roll = RollBar(y) * _RollPush;

            float offset = (wobble + roll) * _Intensity + tear * GlitchLevel();
            return positionWS + right * offset;
        }

        // Rotacion de tono en YIQ: gira la crominancia y deja la luminancia intacta.
        half3 HueRotateYIQ(half3 rgb, float angleRad, float saturation)
        {
            static const float3x3 RGB2YIQ = float3x3(
                0.299,  0.587,  0.114,
                0.596, -0.274, -0.322,
                0.211, -0.523,  0.312);
            static const float3x3 YIQ2RGB = float3x3(
                1.0,  0.956,  0.621,
                1.0, -0.272, -0.647,
                1.0, -1.106,  1.703);

            float3 yiq = mul(RGB2YIQ, (float3)rgb);
            float s, c;
            sincos(angleRad, s, c);
            yiq.yz = float2(yiq.y * c - yiq.z * s, yiq.y * s + yiq.z * c) * saturation;
            return (half3)mul(YIQ2RGB, yiq);
        }

        // Vertex comun a los pases Forward, DepthOnly y DepthNormals.
        Varyings VertCommon(Attributes IN)
        {
            Varyings OUT = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(IN);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

            float3 positionWS = CRTDisplace(TransformObjectToWorld(IN.positionOS.xyz));
            OUT.positionWS = positionWS;
            OUT.positionCS = TransformWorldToHClip(positionWS);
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

        // ================= Forward =================
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex VertCommon
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float level   = GlitchLevel();
                float y       = IN.positionWS.y;
                float bandRnd = BandRandom(y);
                float roll    = RollBar(y);

                // --- Separacion RGB (convergencia desalineada) ---
                float  split = _ChromaSplit * (level + roll * _Intensity) * (0.5 + bandRnd);
                float2 du    = float2(split, 0.0);
                half4  texC  = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                clip(texC.a * _BaseColor.a - _Cutoff);

                half3 col;
                col.r = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv + du).r;
                col.g = texC.g;
                col.b = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv - du).b;
                col *= _BaseColor.rgb;

                // --- Luz simple: luz principal + ambiente ---
                half3 n = normalize(IN.normalWS);
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));
                half  ndl = saturate(dot(n, mainLight.direction));
                half3 lighting = mainLight.color * (ndl * mainLight.shadowAttenuation * mainLight.distanceAttenuation)
                               + SampleSH(n);
                col *= lighting;

                // --- Hue shift: deriva lenta + saltos por banda + golpe en la barra ---
                float drift  = sin(_Time.y * _HueDriftSpeed);
                float hueDeg = _Intensity * (_HueShift + _HueJitter * 0.35 * drift)
                             + level * _HueJitter * (bandRnd * 2.0 - 1.0)
                             + roll * _Intensity * _HueJitter;
                float sat = lerp(1.0, _Saturation, _Intensity);
                col = HueRotateYIQ(col, radians(hueDeg), sat);

                // --- Scanlines en espacio de pantalla ---
                float2 screenUV = IN.positionCS.xy / _ScaledScreenParams.xy;
                float  scan = 0.5 + 0.5 * sin(screenUV.y * _ScanlineCount * TWO_PI);
                col *= 1.0 - _ScanlineStrength * _Intensity * scan;

                // --- Ruido de senal (estirado en horizontal) ---
                float2 px    = floor(IN.positionCS.xy / float2(3.0, 1.0));
                float  noise = Hash21(px + frac(_Time.y) * 517.0) - 0.5;
                col += noise * _NoiseStrength * (0.3 * _Intensity + 0.7 * level);

                // --- Brillo de la barra y parpadeo general ---
                col *= 1.0 + roll * _RollGlow * _Intensity;
                col *= 1.0 - _Flicker * _Intensity * Hash11(floor(_Time.y * 24.0));

                col = max(col, 0.0);
                col = MixFog(col, IN.fogFactor);
                return half4(col, 1.0);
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
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 positionWS = CRTDisplace(TransformObjectToWorld(IN.positionOS.xyz));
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
                OUT.positionWS = positionWS;
                OUT.normalWS   = normalWS;
                OUT.uv         = TRANSFORM_TEX(IN.uv, _BaseMap);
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
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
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
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                AlphaClip(IN.uv);
                return half4(normalize(IN.normalWS), 0.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
