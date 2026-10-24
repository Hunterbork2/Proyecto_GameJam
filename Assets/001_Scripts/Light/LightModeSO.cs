using UnityEngine;

/// <summary>
/// Un "tipo de luz" que puede emitir la cabeza linterna: normal, ultravioleta,
/// infrarroja, o la que inventes. Es un asset: Create > Investigator > Light Mode.
/// Cada Illuminable declara qué LightModeSO lo afectan (ver Illuminable.acceptedModes).
/// </summary>
[CreateAssetMenu(fileName = "NewLightMode", menuName = "Investigator/Light Mode")]
public class LightModeSO : ScriptableObject
{
    [Header("Info (rueda y HUD)")]
    public string displayName = "Luz normal";
    public Sprite icon;
    [TextArea] public string description;

    [Header("Identidad")]
    [Tooltip("ID ÚNICO por tipo de luz (0 = normal, 1 = ultravioleta, 2 = infrarroja...). " +
             "Lo usa el shader LightRevealGround para saber qué luz revela qué tinta oculta (propiedad _HiddenMapModeId).")]
    public int shaderId = 0;

    [Header("Haz de luz")]
    public Color color = Color.white;
    [Min(0.1f)] public float range = 12f;
    [Range(5f, 170f)] public float spotAngle = 45f;
    [Tooltip("Intensidad del Light de Unity que acompaña al haz (si el LightEmitter tiene uno asignado).")]
    public float intensity = 3f;

    [Header("Comportamiento")]
    [Tooltip("Si está tildado, las paredes/colliders bloquean esta luz (no ilumina lo que está detrás). " +
             "Destíldalo para una luz que 'atraviesa' paredes, ej: un rayo de infrarrojos que ve a través de muros finos.")]
    public bool blockedByWalls = true;

    [Header("Rueda")]
    [Tooltip("Si es false, aparece bloqueada en la rueda hasta que PlayerLightController.UnlockMode() la desbloquee.")]
    public bool unlockedByDefault = true;
}
