#ifndef LIGHT_REVEAL_COMMON_INCLUDED
#define LIGHT_REVEAL_COMMON_INCLUDED

// Código compartido por los shaders del investigador (suelo, disolución de objetos y acumulador del mapa de luz).
// Solo usa HLSL/CG básico (sin macros de URP) para poder incluirse desde cualquiera de ellos.

#define MAX_LIGHTS 16   // Debe coincidir con MaxLights en LightRevealDriver.cs

// --- Variables GLOBALES que rellena LightRevealDriver.cs cada frame ---
float4 _LRG_Pos[MAX_LIGHTS];        // xyz = posición de la fuente,  w = rango (ya con el enfoque aplicado)
float4 _LRG_Dir[MAX_LIGHTS];        // xyz = hacia dónde apunta,     w = cos(medio ángulo del cono)
float4 _LRG_Color[MAX_LIGHTS];      // rgb = color de la luz,        a = id del tipo de luz (LightModeSO.shaderId)
float4 _LRG_ModeColors[MAX_LIGHTS]; // rgb = color de cada tipo de luz según su id (para recordar el color tras apagarse)
float _LRG_Count;

float LRG_Hash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float LRG_ValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float a = LRG_Hash21(i);
    float b = LRG_Hash21(i + float2(1, 0));
    float c = LRG_Hash21(i + float2(0, 1));
    float d = LRG_Hash21(i + float2(1, 1));
    float2 u = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// 0 = fuera del haz, 1 = en pleno centro. 'noise' va de -0.5 a 0.5 (ya escalado) y vuelve irregular el borde.
float LRG_BeamMask(float3 worldPos, int i, float edgeFeather, float nearRadius, float noise)
{
    float4 lightPos = _LRG_Pos[i];
    float4 lightDir = _LRG_Dir[i];

    float3 toP = worldPos - lightPos.xyz;
    float dist = length(toP);
    float range = max(lightPos.w, 0.001);

    // Halo pequeño y siempre encendido alrededor de la fuente (se ve la cabeza dejada en el suelo).
    float nearGlow = nearRadius > 0.0001 ? 1.0 - smoothstep(nearRadius * 0.5, nearRadius, dist) : 0.0;

    // Cono: coseno del ángulo entre el eje del haz y el punto.
    float cosA = dot(toP / max(dist, 0.0001), lightDir.xyz);
    float cosEdge = lightDir.w;
    float cone = smoothstep(cosEdge, lerp(cosEdge, 1.0, edgeFeather), cosA + noise * 0.15);

    // Distancia: se desvanece hacia el borde del rango, con el borde irregular por el ruido.
    float d = dist / range + noise * 0.5;
    float radial = 1.0 - smoothstep(1.0 - edgeFeather, 1.0, d);

    return saturate(max(cone * radial, nearGlow));
}

#endif
