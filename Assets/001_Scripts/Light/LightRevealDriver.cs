using UnityEngine;

/// <summary>
/// Puente C# -> shader. Cada frame recoge los LightEmitter encendidos y empuja sus datos como
/// variables GLOBALES del shader "Investigator/LightRevealGround" (el antiguo StorybookGround del
/// tower defense): posición+rango, dirección+ángulo, color+id de modo. Así el suelo revela su color
/// (y su tinta oculta) justo donde apunta la linterna — y también la cabeza dejada en el suelo.
///
/// Ponlo UNA vez por escena, en cualquier GameObject (ej: el mismo que LevelManager).
/// El mismo patrón que usaba el tower defense con _NatureOrigins, pero con conos en vez de círculos.
/// </summary>
public class LightRevealDriver : MonoBehaviour
{
    // Debe coincidir con MAX_LIGHTS en LightRevealGround.shader
    private const int MaxLights = 16;

    private static readonly int PosId = Shader.PropertyToID("_LRG_Pos");
    private static readonly int DirId = Shader.PropertyToID("_LRG_Dir");
    private static readonly int ColorId = Shader.PropertyToID("_LRG_Color");
    private static readonly int CountId = Shader.PropertyToID("_LRG_Count");

    private readonly Vector4[] _pos = new Vector4[MaxLights];
    private readonly Vector4[] _dir = new Vector4[MaxLights];
    private readonly Vector4[] _color = new Vector4[MaxLights];

    private bool _warnedOverflow;

    private void LateUpdate()
    {
        var emitters = LightEmitter.Active;
        int count = Mathf.Min(emitters.Count, MaxLights);

        if (emitters.Count > MaxLights && !_warnedOverflow)
        {
            _warnedOverflow = true;
            Debug.LogWarning($"[LightRevealDriver] Hay {emitters.Count} emisores activos y el shader solo admite {MaxLights}. Los demás no revelan el suelo (la lógica de Illuminable sigue funcionando igual).", this);
        }

        for (int i = 0; i < count; i++)
        {
            LightEmitter e = emitters[i];
            LightModeSO m = e.Mode;

            Vector3 p = e.Origin;
            Vector3 f = e.Forward;
            float cosHalf = Mathf.Cos(e.SpotAngle * 0.5f * Mathf.Deg2Rad);

            _pos[i] = new Vector4(p.x, p.y, p.z, e.Range);
            _dir[i] = new Vector4(f.x, f.y, f.z, cosHalf);
            _color[i] = new Vector4(m.color.r, m.color.g, m.color.b, m.shaderId);
        }

        Shader.SetGlobalVectorArray(PosId, _pos);
        Shader.SetGlobalVectorArray(DirId, _dir);
        Shader.SetGlobalVectorArray(ColorId, _color);
        Shader.SetGlobalFloat(CountId, count);
    }

    private void OnDisable()
    {
        // Al salir, el suelo vuelve a quedar totalmente a oscuras.
        Shader.SetGlobalFloat(CountId, 0f);
    }
}
