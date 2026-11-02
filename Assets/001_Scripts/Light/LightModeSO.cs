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
    [Tooltip("Cuánto mide el ángulo INTERIOR (zona de máxima intensidad) como % del ángulo exterior. Solo afecta al Light de Unity del emisor.")]
    [Range(0f, 100f)] public float innerSpotAnglePercent = 70f;
    [Tooltip("Intensidad base del Light de Unity que acompaña al haz. El LightEmitter puede usar esta, una propia, o no tocar la intensidad (ver Intensity Source).")]
    public float intensity = 3f;

    [Header("Enfoque (mantener el botón de enfocar en vista al hombro)")]
    [Tooltip("Cuánto SUBE la intensidad al enfocar al máximo (50 = +50 %).")]
    [Min(0f)] public float focusIntensityBonusPercent = 60f;
    [Tooltip("Cuánto se CIERRA el cono (ángulo exterior e interior) al enfocar al máximo (40 = el cono queda al 60 % de su ángulo). También estrecha la zona que realmente ilumina.")]
    [Range(0f, 90f)] public float focusAngleReductionPercent = 40f;
    [Tooltip("Si está tildado, al enfocar también se estrecha el cono con el que se DETECTAN los objetos (hay que apuntar con más precisión). " +
             "Destildado (recomendado): el enfoque cierra solo el haz que SE VE y el del suelo; la detección usa el ángulo normal, así que un objeto que ya estabas iluminando no se 'pierde' mientras concentras.")]
    public bool focusNarrowsDetection = false;
    [Tooltip("Cuánto AUMENTA el alcance al enfocar (0 = no cambia). Un haz concentrado suele llegar más lejos.")]
    [Min(0f)] public float focusRangeBonusPercent = 0f;

    [Header("Comportamiento")]
    [Tooltip("Si está tildado, las paredes/colliders bloquean esta luz (no ilumina lo que está detrás). " +
             "Destíldalo para una luz que 'atraviesa' paredes, ej: un rayo de infrarrojos que ve a través de muros finos.")]
    public bool blockedByWalls = true;

    [Header("Rueda")]
    [Tooltip("Si es false, aparece bloqueada en la rueda hasta que PlayerLightController.UnlockMode() la desbloquee.")]
    public bool unlockedByDefault = true;
}
