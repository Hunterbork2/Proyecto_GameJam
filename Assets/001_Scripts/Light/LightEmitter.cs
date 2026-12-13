using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Una fuente de luz "lógica": un cono con rango, ángulo y TIPO (LightModeSO).
/// Va en la cabeza linterna, tanto puesta en el personaje como suelta en el suelo —
/// es el mismo componente, así que la cabeza dejada en un rincón sigue iluminando.
///
/// No dibuja nada por sí sola: opcionalmente sincroniza un Light (Spot) de Unity para
/// que se vea, y LightRevealDriver empuja sus datos al shader del suelo. Lo que sí hace
/// es responder a la pregunta que les importa a los Illuminable: "¿me estás iluminando?".
/// </summary>
/// <summary>De dónde sale la intensidad del Light de Unity del emisor.</summary>
public enum LightIntensitySource
{
    /// <summary>La del LightModeSO activo (cada tipo de luz con su intensidad).</summary>
    FromLightMode,
    /// <summary>La que escribas en 'Custom Intensity' (la misma para todos los tipos de luz).</summary>
    Custom,
    /// <summary>NO se sobrescribe: se respeta la intensidad que ya tenga el Light en tu escena. (El enfoque sí la multiplica.)</summary>
    DontTouch,
}

public class LightEmitter : MonoBehaviour
{
    /// <summary>Emisores encendidos ahora mismo. Illuminable y LightRevealDriver los recorren.</summary>
    public static readonly List<LightEmitter> Active = new List<LightEmitter>();

    [Header("Estado inicial")]
    [SerializeField] private LightModeSO initialMode;
    [SerializeField] private bool startOn = true;

    [Header("Referencias")]
    [Tooltip("Origen y dirección del haz. Si lo dejas vacío usa este mismo transform (forward = hacia donde apunta).")]
    [SerializeField] private Transform origin;
    [Tooltip("OPCIONAL: un Light de tipo Spot para que el haz se vea en la escena. Se le copian color, rango, ángulo e intensidad del modo actual.")]
    [SerializeField] private Light unityLight;

    [Header("Oclusión (¿las paredes bloquean la luz?)")]
    [Tooltip("Layers que bloquean el haz. Pon aquí paredes/escenario; NO incluyas al Player ni la cabeza. Se ignoran siempre los colliders del propio jugador/cabeza y del objeto que se está comprobando.")]
    [SerializeField] private LayerMask occlusionMask = ~0;
    [Tooltip("Margen (en metros) que se resta al final del rayo para no 'chocar' con la pared en la que está pegado el objeto (ej: un grafiti en un muro).")]
    [SerializeField] private float occlusionSkin = 0.15f;

    [Header("Intensidad del Light de Unity")]
    [Tooltip("De dónde sale la intensidad: del tipo de luz, una propia, o no tocarla (la que ya tenga el Light).")]
    [SerializeField] private LightIntensitySource intensitySource = LightIntensitySource.FromLightMode;
    [SerializeField, Min(0f)] private float customIntensity = 3f;

    [Header("Ajustes de ESTA lámpara (opcional)")]
    [Tooltip("Ignora el rango del LightModeSO y usa 'Range Override' (para una lámpara concreta más corta o más larga que las demás del mismo tipo).")]
    [SerializeField] private bool overrideRange = false;
    [SerializeField, Min(0.1f)] private float rangeOverride = 10f;
    [Tooltip("Ignora el ángulo del LightModeSO y usa 'Spot Angle Override'.")]
    [SerializeField] private bool overrideSpotAngle = false;
    [SerializeField, Range(5f, 170f)] private float spotAngleOverride = 45f;

    [Header("Gizmos")]
    [Tooltip("Dibuja el cono siempre en la vista de Escena (no solo al seleccionar). Gris si la linterna está apagada.")]
    [SerializeField] private bool alwaysShowGizmo = true;
    [Tooltip("Escribe el nombre del tipo de luz, el rango y el ángulo junto al cono.")]
    [SerializeField] private bool showGizmoLabel = true;

    public LightModeSO Mode { get; private set; }
    public bool IsOn { get; private set; }

    /// <summary>0 = haz normal, 1 = enfoque máximo. Lo mueve PlayerLightController con suavizado.</summary>
    public float Focus { get; private set; }

    /// <summary>true si el emisor tiene un Light de Unity asignado (sin él no hay componente Light que parpadear).</summary>
    public bool HasUnityLight => unityLight != null;

    /// <summary>Rango efectivo en metros (con el enfoque aplicado).</summary>
    public float Range => RangeOf(Mode) * (1f + FocusRangeBonus(Mode) * Focus);
    /// <summary>Ángulo exterior efectivo del cono en grados (con el enfoque aplicado).</summary>
    public float SpotAngle => Mathf.Max(5f, AngleOf(Mode) * (1f - FocusAngleReduction(Mode) * Focus));
    /// <summary>
    /// Ángulo con el que se DETECTAN los objetos (lógica de Illuminable). Igual al normal salvo que el modo tenga
    /// 'Focus Narrows Detection': así concentrar la luz no hace que pierdas un objeto que ya estabas iluminando.
    /// </summary>
    public float DetectionAngle
    {
        get
        {
            if (Mode == null || !Mode.focusNarrowsDetection) return Mathf.Max(5f, AngleOf(Mode));
            return SpotAngle;
        }
    }
    /// <summary>Ángulo interior efectivo (% del exterior que define el modo).</summary>
    public float InnerSpotAngle => Mode != null ? SpotAngle * Mode.innerSpotAnglePercent * 0.01f : 0f;
    /// <summary>
    /// Fracción de intensidad que quita AHORA el parpadeo de poca carga (LowChargeFlicker): 0 = nada, 1 = apagado del todo.
    /// Lo lee SpotlightConeVisual para que el cono visible parpadee junto con el Light de Unity.
    /// </summary>
    public float FlickerDim => _flickerDim;
    /// <summary>Intensidad que se está aplicando al Light de Unity.</summary>
    public float CurrentIntensity => BaseIntensity(Mode) * (1f + FocusIntensityBonus(Mode) * Focus) * (1f - _flickerDim);

    private float FocusRangeBonus(LightModeSO m) => m != null ? m.focusRangeBonusPercent * 0.01f : 0f;
    private float FocusAngleReduction(LightModeSO m) => m != null ? m.focusAngleReductionPercent * 0.01f : 0f;
    private float FocusIntensityBonus(LightModeSO m) => m != null ? m.focusIntensityBonusPercent * 0.01f : 0f;

    private float BaseIntensity(LightModeSO m)
    {
        switch (intensitySource)
        {
            case LightIntensitySource.Custom: return customIntensity;
            case LightIntensitySource.DontTouch: return _capturedIntensity;
            default: return m != null ? m.intensity : 0f;
        }
    }

    private float RangeOf(LightModeSO m) => overrideRange ? rangeOverride : (m != null ? m.range : 0f);
    private float AngleOf(LightModeSO m) => overrideSpotAngle ? spotAngleOverride : (m != null ? m.spotAngle : 0f);

    public Vector3 Origin => origin != null ? origin.position : transform.position;
    public Vector3 Forward => origin != null ? origin.forward : transform.forward;

    private static readonly RaycastHit[] _hitBuffer = new RaycastHit[16];
    private Transform _extraIgnoreRoot;
    private float _capturedIntensity = 1f;
    private float _flickerDim;       // 0..1: fracción de intensidad que quita el parpadeo (0 = nada, 1 = apagado del todo)
    private bool _logicSuppressed;   // solo si el parpadeo apaga del todo (dim = 1) y se pidió afectar a la lógica

    /// <summary>
    /// Un segundo objeto cuyos colliders nunca bloquean este haz. PlayerLightController lo usa para que,
    /// con la cabeza suelta en el suelo, el cuerpo del jugador no tape su propia luz al pasar por delante.
    /// </summary>
    public void SetExtraIgnoreRoot(Transform root) => _extraIgnoreRoot = root;

    private void Awake()
    {
        if (origin == null) origin = transform;
        if (unityLight != null) _capturedIntensity = unityLight.intensity; // para 'Dont Touch'
        Mode = initialMode;
        IsOn = startOn;
        ApplyToUnityLight();
    }

    private void OnEnable() => UpdateRegistration();
    private void OnDisable() => Active.Remove(this);

    public void SetOn(bool on)
    {
        if (IsOn == on) return;
        IsOn = on;
        ApplyToUnityLight();
        UpdateRegistration();
    }

    /// <summary>
    /// Atenuación temporal del parpadeo (LowChargeFlicker): quita 'dim01' (0..1) de la intensidad del Light de Unity. La luz sigue
    /// ENCENDIDA (a menos que dim01 = 1). No cambia 'IsOn' (la voluntad del jugador, la tecla de encender/apagar). Con 'affectLogic'
    /// y dim01 = 1 (apagado total) el emisor además deja de iluminar de verdad mientras dura.
    /// </summary>
    public void SetFlickerDim(float dim01, bool affectLogic)
    {
        _flickerDim = Mathf.Clamp01(dim01);
        _logicSuppressed = affectLogic && _flickerDim >= 0.999f;
        ApplyToUnityLight();
        UpdateRegistration();
    }

    public void SetMode(LightModeSO mode)
    {
        Mode = mode;
        ApplyToUnityLight();
        UpdateRegistration();
    }

    private void UpdateRegistration()
    {
        bool shouldBeActive = isActiveAndEnabled && IsOn && Mode != null && !_logicSuppressed;
        if (shouldBeActive && !Active.Contains(this)) Active.Add(this);
        else if (!shouldBeActive) Active.Remove(this);
    }

    private void ApplyToUnityLight()
    {
        if (unityLight == null) return;

        unityLight.enabled = IsOn && Mode != null && _flickerDim < 0.999f; // al 100 % el Light se apaga del todo
        if (Mode == null) return;

        unityLight.type = LightType.Spot;
        unityLight.color = Mode.color;
        unityLight.range = Range;
        unityLight.spotAngle = SpotAngle;
        unityLight.innerSpotAngle = InnerSpotAngle;
        unityLight.intensity = CurrentIntensity;
    }

    /// <summary>Concentra (1) o relaja (0) el haz. Cambia rango, ángulo e intensidad según los % del LightModeSO.</summary>
    public void SetFocus(float focus01)
    {
        float f = Mathf.Clamp01(focus01);
        if (Mathf.Approximately(f, Focus)) return;
        Focus = f;
        ApplyToUnityLight();
    }

    /// <summary>
    /// ¿Este haz alcanza 'point'? (dentro del rango, dentro del cono y sin pared en medio).
    /// 'targetRoot' es el objeto que se está comprobando: sus propios colliders no cuentan como oclusión.
    /// 'strength' devuelve 0..1 (más cerca del centro del haz y de la fuente = más fuerte).
    /// </summary>
    public bool Illuminates(Vector3 point, Transform targetRoot, out float strength, float pointRadius = 0f)
    {
        strength = 0f;
        if (!IsOn || Mode == null || _logicSuppressed) return false;

        Vector3 to = point - Origin;
        float dist = to.magnitude;
        float range = Range;
        if (dist - pointRadius > range) return false;

        if (dist < 0.001f)
        {
            strength = 1f;
            return true;
        }

        float halfAngle = DetectionAngle * 0.5f;
        float angle = Vector3.Angle(Forward, to);

        // El punto cuenta como una ESFERA de radio 'pointRadius': el haz basta que la roce.
        float tolerance = pointRadius > 0f ? Mathf.Atan2(pointRadius, dist) * Mathf.Rad2Deg : 0f;
        if (angle > halfAngle + tolerance) return false;

        if (Mode.blockedByWalls && IsOccluded(to / dist, dist, targetRoot)) return false;

        float distFactor = 1f - dist / range;
        float angleFactor = 1f - Mathf.Clamp01(angle / halfAngle);
        strength = Mathf.Clamp01(0.5f * distFactor + 0.5f * angleFactor);
        return true;
    }

    private bool IsOccluded(Vector3 dir, float dist, Transform targetRoot)
    {
        float checkDist = dist - occlusionSkin;
        if (checkDist <= 0f) return false;

        int n = Physics.RaycastNonAlloc(Origin, dir, _hitBuffer, checkDist, occlusionMask, QueryTriggerInteraction.Ignore);
        Transform myRoot = transform.root;
        for (int i = 0; i < n; i++)
        {
            Transform hitT = _hitBuffer[i].collider.transform;
            if (targetRoot != null && hitT.IsChildOf(targetRoot)) continue; // el propio objeto no se tapa a sí mismo
            if (hitT.IsChildOf(myRoot)) continue;                           // ni el cuerpo del jugador tapa su propia luz
            if (_extraIgnoreRoot != null && hitT.IsChildOf(_extraIgnoreRoot)) continue;
            return true;
        }
        return false;
    }

    // Si cambias rango/ángulo en el Inspector mientras juegas, el Light de Unity se actualiza al instante.
    private void OnValidate()
    {
        if (Application.isPlaying && Mode != null) ApplyToUnityLight();
    }

    private void OnDrawGizmos()
    {
        if (alwaysShowGizmo) DrawBeamGizmo(0.6f);
    }

    private void OnDrawGizmosSelected()
    {
        DrawBeamGizmo(1f);
    }

    private void DrawBeamGizmo(float alpha)
    {
        LightModeSO m = Application.isPlaying ? Mode : initialMode;
        if (m == null) return;

        bool off = Application.isPlaying && (!IsOn || _logicSuppressed);
        Color c = off ? new Color(0.5f, 0.5f, 0.5f) : m.color;
        c.a = alpha;

        Transform t = origin != null ? origin : transform;

        // Cono actual (en Play incluye el enfoque que se esté aplicando).
        float r = Application.isPlaying ? Range : RangeOf(m);
        float a = Application.isPlaying ? SpotAngle : AngleOf(m);
        GizmoDraw.Cone(t.position, t.rotation, r, a, c);

        // Cono con el enfoque al máximo, tenue, para ver cuánto se concentra el haz al ajustar los porcentajes.
        float fr = RangeOf(m) * (1f + FocusRangeBonus(m));
        float fa = Mathf.Max(5f, AngleOf(m) * (1f - FocusAngleReduction(m)));
        Color fc = new Color(c.r, c.g, c.b, alpha * 0.35f);
        GizmoDraw.Cone(t.position, t.rotation, fr, fa, fc);

        if (showGizmoLabel)
        {
            GizmoDraw.Label(t.position + t.forward * r,
                $"{m.displayName}  {r:0.#} m · {a:0}°  (enfocado: {fr:0.#} m · {fa:0}°)", c);
        }
    }
}
