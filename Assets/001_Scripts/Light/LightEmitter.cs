using System.Collections.Generic;
using UnityEngine;


// Una fuente de luz "lógica": un cono con rango, ángulo y TIPO (LightModeSO).
// Va en la cabeza linterna, tanto puesta en el personaje como suelta en el suelo —
// es el mismo componente, así que la cabeza dejada en un rincón sigue iluminando.

// No dibuja nada por sí sola: opcionalmente sincroniza un Light (Spot) de Unity para
// que se vea, y LightRevealDriver empuja sus datos al shader del suelo. Lo que sí hace
// es responder a la pregunta que les importa a los Illuminable: "¿me estás iluminando?".

//De dónde sale la intensidad del Light de Unity del emisor
public enum LightIntensitySource
{
    //La del LightModeSO activo (cada tipo de luz con su intensidad)
    FromLightMode,
    //La que escribas en 'Custom Intensity' (la misma para todos los tipos de luz)
    Custom,
    //NO se sobrescribe: se respeta la intensidad que ya tenga el Light en tu escena. (El enfoque sí la multiplica.)
    DontTouch,
}

public class LightEmitter : MonoBehaviour
{
    //Emisores encendidos ahora mismo. Illuminable y LightRevealDriver los recorren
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

    //0 = haz normal, 1 = enfoque máximo. Lo mueve PlayerLightController con suavizado
    public float Focus { get; private set; }

    //true si el emisor tiene un Light de Unity asignado (sin él no hay componente Light que parpadear)
    public bool HasUnityLight => unityLight != null;

    //Rango efectivo en metros (con el enfoque aplicado)
    public float Range => RangeOf(Mode) * (1f + FocusRangeBonus(Mode) * Focus);
    //Ángulo exterior efectivo del cono en grados (con el enfoque aplicado)
    public float SpotAngle => Mathf.Max(5f, AngleOf(Mode) * (1f - FocusAngleReduction(Mode) * Focus));
    
    // Ángulo con el que se DETECTAN los objetos (lógica de Illuminable). Igual al normal salvo que el modo tenga
    // 'Focus Narrows Detection': así concentrar la luz no hace que pierdas un objeto que ya estabas iluminando.
    
    public float DetectionAngle
    {
        get
        {
            if (Mode == null || !Mode.focusNarrowsDetection) return Mathf.Max(5f, AngleOf(Mode));
            return SpotAngle;
        }
    }
    //Ángulo interior efectivo (% del exterior que define el modo)
    public float InnerSpotAngle => Mode != null ? SpotAngle * Mode.innerSpotAnglePercent * 0.01f : 0f;
    //Intensidad que se está aplicando al Light de Unity
    public float CurrentIntensity => BaseIntensity(Mode) * (1f + FocusIntensityBonus(Mode) * Focus) * (1f - _flickerDim);

    private float FocusRangeBonus(LightModeSO m) => m != null ? m.focusRangeBonusPercent * 0.01f : 0f;// 0..1: cuánto aumenta el rango al enfocar al máximo
    private float FocusAngleReduction(LightModeSO m) => m != null ? m.focusAngleReductionPercent * 0.01f : 0f;// 0..1: cuánto se estrecha el ángulo al enfocar al máximo
    private float FocusIntensityBonus(LightModeSO m) => m != null ? m.focusIntensityBonusPercent * 0.01f : 0f;// 0..1: cuánto sube la intensidad al enfocar al máximo

    private float BaseIntensity(LightModeSO m) // 0..1: intensidad base del Light de Unity según la fuente de intensidad
    {
        switch (intensitySource) // 0 = del LightModeSO, 1 = propia, 2 = no tocar
        {
            case LightIntensitySource.Custom: return customIntensity;// 1 = propia
            case LightIntensitySource.DontTouch: return _capturedIntensity;// 2 = no tocar
            default: return m != null ? m.intensity : 0f;// 0 = del LightModeSO
        }
    }

    private float RangeOf(LightModeSO m) => overrideRange ? rangeOverride : (m != null ? m.range : 0f);// 0..1: rango del cono en metros
                                                                                                       // según el LightModeSO activo o el override
    private float AngleOf(LightModeSO m) => overrideSpotAngle ? spotAngleOverride : (m != null ? m.spotAngle : 0f);// 0..1: ángulo exterior
                                                                                                                   // del cono en grados según el LightModeSO activo o el override

    public Vector3 Origin => origin != null ? origin.position : transform.position;// punto de origen del haz (donde está la cabeza linterna)
    public Vector3 Forward => origin != null ? origin.forward : transform.forward;// dirección del haz (hacia donde apunta la cabeza linterna)

    private static readonly RaycastHit[] _hitBuffer = new RaycastHit[16]; // buffer para Physics.RaycastNonAlloc
    private Transform _extraIgnoreRoot; // un segundo objeto cuyos colliders nunca bloquean este haz
                                        // (PlayerLightController lo usa para que, con la cabeza suelta en el suelo,
                                        // el cuerpo del jugador no tape su propia luz al pasar por delante)

    private float _capturedIntensity = 1f;// intensidad que tenía el Light de Unity al empezar (para 'Dont Touch')
    private float _flickerDim;       // 0..1: fracción de intensidad que quita el parpadeo (0 = nada, 1 = apagado del todo)
    private bool _logicSuppressed;   // solo si el parpadeo apaga del todo (dim = 1) y se pidió afectar a la lógica

    
    // Un segundo objeto cuyos colliders nunca bloquean este haz. PlayerLightController lo usa para que,
    // con la cabeza suelta en el suelo, el cuerpo del jugador no tape su propia luz al pasar por delante.
    public void SetExtraIgnoreRoot(Transform root) => _extraIgnoreRoot = root;

    private void Awake()
    {
        if (origin == null) origin = transform;// si no se asignó un origen, usa este mismo transform
        if (unityLight != null) _capturedIntensity = unityLight.intensity; // para 'Dont Touch'
        Mode = initialMode;// el modo inicial se puede cambiar en tiempo de ejecución con SetMode()
        IsOn = startOn;// el estado inicial se puede cambiar en tiempo de ejecución con SetOn()
        ApplyToUnityLight();// aplica color, rango, ángulo e intensidad al Light de Unity
    }

    private void OnEnable() => UpdateRegistration();// se llama cuando el objeto se habilita
    private void OnDisable() => Active.Remove(this);// se llama cuando el objeto se deshabilita

    public void SetOn(bool on)// enciende o apaga el emisor. No afecta al parpadeo ni al modo de luz
    {
        if (IsOn == on) return;// no hace nada si ya está en el estado deseado
        IsOn = on;// cambia el estado
        ApplyToUnityLight();// aplica el cambio al Light de Unity
        UpdateRegistration();// actualiza la lista de emisores activos
    }

    
    // Atenuación temporal del parpadeo (LowChargeFlicker): quita 'dim01' (0..1) de la intensidad del Light de Unity. La luz sigue
    // ENCENDIDA (a menos que dim01 = 1). No cambia 'IsOn' (la voluntad del jugador, la tecla de encender/apagar). Con 'affectLogic'
    // y dim01 = 1 (apagado total) el emisor además deja de iluminar de verdad mientras dura.
    
    public void SetFlickerDim(float dim01, bool affectLogic)// dim01 = 0..1: 0 = nada, 1 = apagado del todo. affectLogic = si true, el emisor deja de iluminar mientras dim01 >= 1
    {
        _flickerDim = Mathf.Clamp01(dim01);// 0 = nada, 1 = apagado del todo
        _logicSuppressed = affectLogic && _flickerDim >= 0.999f;
        ApplyToUnityLight();// aplica el cambio al Light de Unity
        UpdateRegistration();// actualiza la lista de emisores activos
    }

    public void SetMode(LightModeSO mode)// cambia el tipo de luz (LightModeSO) que emite este emisor. No afecta a si está encendido o apagado
    {
        Mode = mode;
        ApplyToUnityLight();
        UpdateRegistration();
    }

    private void UpdateRegistration()// actualiza la lista de emisores activos según
                                     // si este emisor está encendido, tiene un modo asignado y no está suprimido por el parpadeo
    {
        bool shouldBeActive = isActiveAndEnabled && IsOn && Mode != null && !_logicSuppressed;// si el emisor está activo,
                                                                                              // encendido, tiene un modo y no está suprimido por el parpadeo
        
        if (shouldBeActive && !Active.Contains(this)) Active.Add(this);// si debería estar activo y no está en la lista, lo añade
        else if (!shouldBeActive) Active.Remove(this);// si no debería estar activo y está en la lista, lo quita
    }

    private void ApplyToUnityLight()// aplica color, rango, ángulo e intensidad al Light de Unity (si hay uno asignado)
    {
        if (unityLight == null) return;

        unityLight.enabled = IsOn && Mode != null && _flickerDim < 0.999f; // al 100 % el Light se apaga del todo
        if (Mode == null) return;

        unityLight.type = LightType.Spot;// siempre es un Spot
        unityLight.color = Mode.color;// color según el LightModeSO activo
        unityLight.range = Range;
        unityLight.spotAngle = SpotAngle;
        unityLight.innerSpotAngle = InnerSpotAngle;
        unityLight.intensity = CurrentIntensity;
    }

    //Concentra (1) o relaja (0) el haz. Cambia rango, ángulo e intensidad según los % del LightModeSO
    public void SetFocus(float focus01)// 0 = haz normal, 1 = enfoque máximo. Lo mueve PlayerLightController con suavizado
    {
        float f = Mathf.Clamp01(focus01);// 0 = haz normal, 1 = enfoque máximo
        if (Mathf.Approximately(f, Focus)) return;// no hace nada si ya está en el valor deseado
        Focus = f;// cambia el valor de enfoque
        ApplyToUnityLight();// aplica el cambio al Light de Unity
    }

   
    // ¿Este haz alcanza 'point'? (dentro del rango, dentro del cono y sin pared en medio).
    // 'targetRoot' es el objeto que se está comprobando: sus propios colliders no cuentan como oclusión.
    // 'strength' devuelve 0..1 (más cerca del centro del haz y de la fuente = más fuerte).
    public bool Illuminates(Vector3 point, Transform targetRoot, out float strength, float pointRadius = 0f)
    {
        strength = 0f;
        if (!IsOn || Mode == null || _logicSuppressed) return false;// no ilumina si está apagado, no tiene modo o está suprimido

        Vector3 to = point - Origin;// vector desde el origen del haz hasta el punto
        float dist = to.magnitude;// distancia al punto
        float range = Range;// rango efectivo del haz (con el enfoque aplicado)
        if (dist - pointRadius > range) return false;// fuera del rango

        if (dist < 0.001f)// el punto está prácticamente en el origen del haz: cuenta como iluminado
        {
            strength = 1f;// fuerza máxima
            return true;// devuelve true
        }

        float halfAngle = DetectionAngle * 0.5f;// ángulo exterior del cono en grados, mitad (para comparar con el ángulo al punto)
        float angle = Vector3.Angle(Forward, to);// ángulo entre la dirección del haz y el vector al punto

        // El punto cuenta como una ESFERA de radio 'pointRadius': el haz basta que la roce.
        float tolerance = pointRadius > 0f ? Mathf.Atan2(pointRadius, dist) * Mathf.Rad2Deg : 0f;// tolerancia angular en grados según el radio del punto
                                                                                                 // y la distancia al haz
        
        if (angle > halfAngle + tolerance) return false;// fuera del cono (con tolerancia según el radio del punto)

        if (Mode.blockedByWalls && IsOccluded(to / dist, dist, targetRoot)) return false;// comprobación de oclusión

        float distFactor = 1f - dist / range;// 0..1: 1 = cerca del origen, 0 = al final del rango
        float angleFactor = 1f - Mathf.Clamp01(angle / halfAngle);// 0..1: 1 = en el centro del haz, 0 = en el borde del cono
        strength = Mathf.Clamp01(0.5f * distFactor + 0.5f * angleFactor);// 0..1: mezcla de distancia y ángulo (50 % cada uno)
        return true;// devuelve true
    }

    private bool IsOccluded(Vector3 dir, float dist, Transform targetRoot)
        // comprueba si hay un collider entre el origen del haz y el punto, que bloquee la luz
    {
        float checkDist = dist - occlusionSkin;// distancia a comprobar, restando un margen para no chocar con la pared en la que está pegado el objeto
        if (checkDist <= 0f) return false;// si el punto está demasiado cerca del origen, no hay oclusión posible

        int n = Physics.RaycastNonAlloc(Origin, dir, _hitBuffer, checkDist, occlusionMask, QueryTriggerInteraction.Ignore);
        // lanza un rayo y guarda los colliders que toca en el buffer
        Transform myRoot = transform.root;// raíz del objeto que emite la luz (para ignorar sus propios colliders)
        for (int i = 0; i < n; i++)// recorre los colliders que tocó el rayo
        {
            Transform hitT = _hitBuffer[i].collider.transform;// transform del collider que tocó el rayo
            if (targetRoot != null && hitT.IsChildOf(targetRoot)) continue; // el propio objeto no se tapa a sí mismo
            if (hitT.IsChildOf(myRoot)) continue;                           // ni el cuerpo del jugador tapa su propia luz
            if (_extraIgnoreRoot != null && hitT.IsChildOf(_extraIgnoreRoot)) continue;// ni el objeto extra que se ignora tapa la luz
            return true;
        }
        return false;
    }

    // Si cambias rango/ángulo en el Inspector mientras juegas, el Light de Unity se actualiza al instante.
    private void OnValidate()
    {
        if (Application.isPlaying && Mode != null) ApplyToUnityLight();// aplica el cambio al Light de Unity
    }

    private void OnDrawGizmos()
    {
        if (alwaysShowGizmo) DrawBeamGizmo(0.6f);// dibuja el gizmo del haz con transparencia
    }

    private void OnDrawGizmosSelected()
    {
        DrawBeamGizmo(1f);// dibuja el gizmo del haz seleccionado completamente opaco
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
