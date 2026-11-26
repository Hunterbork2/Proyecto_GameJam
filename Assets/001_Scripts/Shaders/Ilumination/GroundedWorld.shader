// Shader de entorno "anclado" (URP). Pensado como contraparte de AnalogCRTCharacter:
// el personaje es inestable, el mundo no.
//
// Donde el personaje es:            el entorno es:
//   saltos bruscos en el tiempo  ->   totalmente estable (no usa _Time)
//   artefactos en pantalla        ->   todo anclado al mundo, sin scanlines ni ruido
//   tono que gira y satura        ->   paleta armonizada y contenida
//   luz plana de lambert          ->   luz calida suave con sombras frias, coherente
//
// Reaccion opcional (apagada por defecto): cerca del personaje el mundo se "desangra"
// hacia un gris frio. No hace glitch; solo deja de tener vida alrededor del intruso.
// La posicion la entrega el script AnomalySource.cs.
Shader "Custom/GroundedWorld"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Fuerza del normal", Range(0,2)) = 1

        [Header(Luz)]
        _LightTint ("Tinte de luz (calido)", Color) = (1,0.95,0.85,1)
        _ShadowTint ("Tinte de sombra (frio)", Color) = (0.7,0.78,0.95,1)
        _Wrap ("Luz envolvente (suavidad)", Range(0,1)) = 0.35
        _AmbientStrength ("Luz ambiente", Range(0,2)) = 1

        [Header(Paleta del mundo)]
        _Saturation ("Saturacion", Range(0,1.5)) = 0.8
        _WorldTint ("Tinte global", Color) = (1,0.97,0.92,1)
        _TintAmount ("Fuerza del tinte global", Range(0,1)) = 0.3

        [Header(Reaccion al intruso)]
        _AnomalyReaction ("Reaccion (0 = apagada)", Range(0,1)) = 0
        _AnomalyTint ("Color drenado", Color) = (0.55,0.6,0.65,1)
        _AnomalyDarken ("Oscurecer", Range(0,1)) = 0.2
        _AnomalyFalloff ("Suavidad del borde", Range(0.01,1)) = 0.6
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_BaseMap);  SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);  SAMPLER(sampler_BumpMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4  _BaseColor;
            float  _BumpScale;
            half4  _LightTint;
            half4  _ShadowTint;
            float  _Wrap;
            float  _AmbientStrength;
            float  _Saturation;
            half4  _WorldTint;
            float  _TintAmount;
            float  _AnomalyReaction;
            half4  _AnomalyTint;
            float  _AnomalyDarken;
            float  _AnomalyFalloff;
        CBUFFER_END

        // Globales escritas por AnomalySource.cs (xyz = posicion, w = 1 si esta activo)
        float4 _AnomalyPos;
        float  _AnomalyRadius;

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float4 tangentOS  : TANGENT;
            float2 uv         : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv         : TEXCOORD0;
            float3 normalWS   : TEXCOORD1;
            float4 tangentWS  : TEXCOORD2;
            float3 positionWS : TEXCOORD3;
            float  fogFactor  : TEXCOORD4;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings VertCommon(Attributes IN)
        {
            Varyings OUT = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(IN);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

            VertexNormalInputs nrm = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);
            OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
            OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
            OUT.normalWS   = nrm.normalWS;
            OUT.tangentWS  = float4(nrm.tangentWS, IN.tangentOS.w * GetOddNegativeScale());
            OUT.uv         = TRANSFORM_TEX(IN.uv, _BaseMap);
            OUT.fogFactor  = ComputeFogFactor(OUT.positionCS.z);
            return OUT;
        }
        ENDHLSL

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

                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).rgb * _BaseColor.rgb;

                // --- Normal map ---
                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv), _BumpScale);
                float3 bitangent = IN.tangentWS.w * cross(IN.normalWS, IN.tangentWS.xyz);
                half3 n = normalize(TransformTangentToWorld(nTS, half3x3(IN.tangentWS.xyz, bitangent, IN.normalWS)));

                // --- Luz suave y coherente: calida donde pega, fria en la sombra ---
                Light ml = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));
                half atten = ml.shadowAttenuation * ml.distanceAttenuation;
                half ndl = dot(n, ml.direction);
                half wrap = saturate((ndl + _Wrap) / (1.0 + _Wrap));

                half3 direct  = ml.color * _LightTint.rgb * (wrap * atten);
                half3 ambient = SampleSH(n) * _ShadowTint.rgb * _AmbientStrength;
                half3 col = albedo * (direct + ambient);

                // --- Paleta del mundo: saturacion contenida y un tinte comun ---
                half lum = dot(col, half3(0.299, 0.587, 0.114));
                col = lerp(lum.xxx, col, _Saturation);
                col = lerp(col, col * _WorldTint.rgb, _TintAmount);

                // --- Reaccion al intruso: el color se drena alrededor del personaje ---
                float d = distance(IN.positionWS, _AnomalyPos.xyz);
                float r = max(_AnomalyRadius, 0.001);
                float infl = 1.0 - smoothstep(r * (1.0 - _AnomalyFalloff), r, d);
                infl *= _AnomalyReaction * saturate(_AnomalyPos.w);

                half3 drained = lum * _AnomalyTint.rgb * (1.0 - _AnomalyDarken);
                col = lerp(col, drained, infl);

                col = MixFog(col, IN.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }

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
                return OUT;
            }

            half4 FragDepth(Varyings IN) : SV_Target { return 0; }
            ENDHLSL
        }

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

            half4 FragDepth(Varyings IN) : SV_Target { return IN.positionCS.z; }
            ENDHLSL
        }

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
                return half4(normalize(IN.normalWS), 0.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
