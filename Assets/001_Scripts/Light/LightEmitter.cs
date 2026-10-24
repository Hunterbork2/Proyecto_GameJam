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

    /// <summary>Rango efectivo en metros (el del modo, o el de esta lámpara si lo sobrescribiste).</summary>
    public float Range => RangeOf(Mode);
    /// <summary>Ángulo efectivo del cono en grados.</summary>
    public float SpotAngle => AngleOf(Mode);

    private float RangeOf(LightModeSO m) => overrideRange ? rangeOverride : (m != null ? m.range : 0f);
    private float AngleOf(LightModeSO m) => overrideSpotAngle ? spotAngleOverride : (m != null ? m.spotAngle : 0f);

    public Vector3 Origin => origin != null ? origin.position : transform.position;
    public Vector3 Forward => origin != null ? origin.forward : transform.forward;

    private static readonly RaycastHit[] _hitBuffer = new RaycastHit[16];
    private Transform _extraIgnoreRoot;

    /// <summary>
    /// Un segundo objeto cuyos colliders nunca bloquean este haz. PlayerLightController lo usa para que,
    /// con la cabeza suelta en el suelo, el cuerpo del jugador no tape su propia luz al pasar por delante.
    /// </summary>
    public void SetExtraIgnoreRoot(Transform root) => _extraIgnoreRoot = root;

    private void Awake()
    {
        if (origin == null) origin = transform;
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

    public void SetMode(LightModeSO mode)
    {
        Mode = mode;
        ApplyToUnityLight();
        UpdateRegistration();
    }

    private void UpdateRegistration()
    {
        bool shouldBeActive = isActiveAndEnabled && IsOn && Mode != null;
        if (shouldBeActive && !Active.Contains(this)) Active.Add(this);
        else if (!shouldBeActive) Active.Remove(this);
    }

    private void ApplyToUnityLight()
    {
        if (unityLight == null) return;

        unityLight.enabled = IsOn && Mode != null;
        if (Mode == null) return;

        unityLight.type = LightType.Spot;
        unityLight.color = Mode.color;
        unityLight.range = Range;
        unityLight.spotAngle = SpotAngle;
        unityLight.intensity = Mode.intensity;
    }

    /// <summary>
    /// ¿Este haz alcanza 'point'? (dentro del rango, dentro del cono y sin pared en medio).
    /// 'targetRoot' es el objeto que se está comprobando: sus propios colliders no cuentan como oclusión.
    /// 'strength' devuelve 0..1 (más cerca del centro del haz y de la fuente = más fuerte).
    /// </summary>
    public bool Illuminates(Vector3 point, Transform targetRoot, out float strength)
    {
        strength = 0f;
        if (!IsOn || Mode == null) return false;

        Vector3 to = point - Origin;
        float dist = to.magnitude;
        float range = Range;
        if (dist > range) return false;

        if (dist < 0.001f)
        {
            strength = 1f;
            return true;
        }

        float halfAngle = SpotAngle * 0.5f;
        float angle = Vector3.Angle(Forward, to);
        if (angle > halfAngle) return false;

        if (Mode.blockedByWalls && IsOccluded(to / dist, dist, targetRoot)) return false;

        float distFactor = 1f - dist / range;
        float angleFactor = 1f - angle / halfAngle;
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

        bool off = Application.isPlaying && !IsOn;
        Color c = off ? new Color(0.5f, 0.5f, 0.5f) : m.color;
        c.a = alpha;

        Transform t = origin != null ? origin : transform;
        float r = RangeOf(m);
        float a = AngleOf(m);

        GizmoDraw.Cone(t.position, t.rotation, r, a, c);
        if (showGizmoLabel)
            GizmoDraw.Label(t.position + t.forward * r, $"{m.displayName}  {r:0.#} m · {a:0}°", c);
    }
}
