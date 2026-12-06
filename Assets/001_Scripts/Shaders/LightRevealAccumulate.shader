Shader "Hidden/Investigator/LightRevealAccumulate"
{
    // "Memoria" del suelo iluminado. LightRevealDriver llama a Graphics.Blit con este shader una vez por frame,
    // alternando dos texturas (ping-pong): lee el estado anterior y escribe el nuevo.
    //
    // Cada texel del mapa (vista desde arriba del nivel) guarda:
    //   R = cuánto está revelado (0..1)        B = id del tipo de luz que lo reveló (para recordar su color)
    //   A = segundos desde que lo tocó la luz  G = libre
    //
    // Regla: mientras el haz lo toca, R SUBE hacia la fuerza del haz en 'FadeIn' segundos. Cuando la luz se va,
    // espera 'Hold' segundos y luego BAJA a 0 en 'FadeOut' segundos (vuelve a su estado original).
    // Sin Blend ni Cull: es un pase de pantalla completa. Usa CG clásico porque Graphics.Blit lo espera así.

    Properties { _MainTex ("Estado anterior", 2D) = "black" {} }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "LightRevealCommon.hlsl"

            sampler2D _MainTex;
            // El mapa es un RECTÁNGULO en el espacio, de orientación cualquiera: punto del texel = origen + derecha·u + arriba·v.
            // Para el suelo: origen = esquina (X, Y del suelo, Z), derecha = (tamaño,0,0), arriba = (0,0,tamaño). Para una pared: sus propios ejes.
            float4 _AccOrigin;
            float4 _AccRight;
            float4 _AccUp;

            float _AccDt;          // segundos de este frame
            float _FadeIn;
            float _Hold;
            float _FadeOut;
            float _EdgeFeather;
            float _NearGlowRadius;
            float _NoiseScale;
            float _NoiseStrength;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float4 prev = tex2D(_MainTex, i.uv);

                float3 wp = _AccOrigin.xyz + _AccRight.xyz * i.uv.x + _AccUp.xyz * i.uv.y;

                // Ruido con las tres coordenadas: una pared (X o Z constante) también tiene el borde irregular.
                float noise = (LRG_ValueNoise(wp.xz * _NoiseScale + wp.yy * (_NoiseScale * 0.71)) - 0.5) * _NoiseStrength;

                float mask = 0.0;
                float best = 0.0;
                float bestMode = prev.b;

                int count = (int)_LRG_Count;
                for (int k = 0; k < MAX_LIGHTS; k++)
                {
                    if (k >= count) break;
                    float m = LRG_BeamMask(wp, k, _EdgeFeather, _NearGlowRadius, noise);
                    mask = max(mask, m);
                    if (m > best && m > 0.01)
                    {
                        best = m;
                        bestMode = _LRG_Color[k].a;
                    }
                }

                float reveal = prev.r;
                float idle = prev.a;

                if (mask > 0.01)
                {
                    // Sube (nunca baja mientras lo toca la luz, ni por el borde del haz).
                    if (reveal < mask) reveal = min(mask, reveal + _AccDt / max(_FadeIn, 0.001));
                    idle = 0.0;
                }
                else
                {
                    idle = min(idle + _AccDt, 1000.0);
                }

                // Pasado el tiempo de espera, vuelve poco a poco a su estado original.
                if (idle > _Hold) reveal = max(0.0, reveal - _AccDt / max(_FadeOut, 0.001));

                return float4(reveal, 0.0, bestMode, idle);
            }
            ENDCG
        }
    }
}
