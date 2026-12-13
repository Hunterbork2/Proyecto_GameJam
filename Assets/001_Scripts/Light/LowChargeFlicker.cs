using UnityEngine;
using UnityEngine.Serialization;


// Parpadeo de "batería agotada": cuando el jugador se queda SIN cargas del haz concentrado, la luz BAJA de intensidad
// y vuelve a subir de vez en cuando, como una linterna con las pilas gastadas. La luz NUNCA se apaga (salvo que pongas 100 %).
// Va en el Player (junto a PlayerLightController y FocusCharge).

// El patrón se repite mientras no haya cargas:
//     espera un tiempo AL AZAR entre 'Interval Range' (por defecto 2 a 3 s)
//     -> parpadea 'Pulses' veces (baja un % de intensidad un instante y vuelve a la normal: "baja/sube, baja/sube")
//     -> vuelve a esperar otro tiempo al azar...
// En cuanto recuperas carga (o apagas la linterna, o sueltas la cabeza) deja de parpadear y la luz queda estable.

public class LowChargeFlicker : MonoBehaviour
{
    [Header("Referencias (se buscan solas en este objeto)")]
    [SerializeField] private PlayerLightController playerLight;
    [SerializeField] private FocusCharge focusCharge;

    [Header("Cuándo parpadea")]
    [Tooltip("Segundos entre un parpadeo y el siguiente. Cada vez se elige un valor al azar entre X (mínimo) e Y (máximo). 2 y 3 = entre 2 y 3 segundos.")]
    [SerializeField] private Vector2 intervalRange = new Vector2(2f, 3f);
    [Tooltip("Tildado: cada vez elige SOLO uno de los dos extremos (o el mínimo, o el máximo: 2 s o 3 s, nunca 2.4). " +
             "Destildado: cualquier valor entre el mínimo y el máximo.")]
    [SerializeField] private bool pickOnlyMinOrMax = true;
    [Tooltip("Si la cabeza está suelta en el suelo, ¿también parpadea? Normalmente no: la carga es de la linterna del jugador.")]
    [SerializeField] private bool flickerWhileHeadDropped = false;

    [Header("El parpadeo")]
    [Tooltip("Cuántas veces baja y sube la luz en cada ráfaga. 2 = baja/sube, baja/sube.")]
    [SerializeField, Min(1)] private int pulses = 2;
    [Tooltip("CUÁNTA intensidad pierde la luz en cada bajón (%). 70 = queda al 30 % de su intensidad; 0 = no cambia; 100 = se apaga del todo. " +
             "La luz SIEMPRE vuelve a su intensidad normal al terminar cada bajón.")]
    [SerializeField, Range(0f, 100f)] private float intensityReductionPercent = 70f;
    [FormerlySerializedAs("offDuration")]
    [Tooltip("Cuánto dura cada bajón de intensidad (segundos). Elige al azar entre X e Y.")]
    [SerializeField] private Vector2 dimDuration = new Vector2(0.06f, 0.14f);
    [FormerlySerializedAs("onDuration")]
    [Tooltip("Cuánto dura la luz normal entre un bajón y el siguiente de la misma ráfaga (segundos). Elige al azar entre X e Y.")]
    [SerializeField] private Vector2 brightDuration = new Vector2(0.06f, 0.14f);

    [Header("Efecto")]
    [Tooltip("Solo importa si la reducción es 100 % (apagado total). Destildado: se apaga solo el componente Light (lo que se ve). Tildado: durante el apagón también " +
             "deja de iluminar de verdad. Con una reducción menor al 100 % la luz sigue encendida y la lógica no cambia.")]
    [SerializeField] private bool affectsLogic = false;

    private LightEmitter _emitter;
    private bool _flickering;     // dentro del ciclo de parpadeo (esperando o en ráfaga)
    private bool _isDimmed;
    private int _pulsesLeft;
    private float _timer;

    private void Awake()
    {
        if (playerLight == null) playerLight = GetComponent<PlayerLightController>();
        if (focusCharge == null) focusCharge = GetComponent<FocusCharge>();
    }

    private void Start()
    {
        // El parpadeo por defecto es sobre el componente Light del LightEmitter: si no tiene uno asignado no habría nada que parpadear.
        if (playerLight != null && playerLight.Emitter != null && !playerLight.Emitter.HasUnityLight)
        {
            Debug.LogWarning("[LowChargeFlicker] El LightEmitter no tiene un 'Unity Light' asignado, así que la luz real no parpadeará " +
                             "(el cono de SpotlightConeVisual sí, si lo usas). " +
                             "Arrastra el Light (Spot) al campo 'Unity Light' del LightEmitter.", this);
        }
    }

    private void OnDisable() => Stop();

    private void Update()
    {
        if (!ShouldFlicker())
        {
            if (_flickering) Stop();
            return;
        }

        if (!_flickering)
        {
            _flickering = true;
            _isDimmed = false;
            _pulsesLeft = 0;
            _timer = RandomInterval(); // la primera ráfaga llega pasado el intervalo, no al instante
        }

        _timer -= Time.deltaTime;
        if (_timer > 0f) return;

        if (_isDimmed)
        {
            // Termina un bajón: vuelve a la intensidad normal.
            SetDimmed(false);
            _pulsesLeft--;
            _timer = _pulsesLeft > 0 ? Range(brightDuration) : RandomInterval();
        }
        else if (_pulsesLeft > 0)
        {
            // Siguiente bajón de la ráfaga.
            SetDimmed(true);
            _timer = Range(dimDuration);
        }
        else
        {
            // Empieza una ráfaga nueva.
            _pulsesLeft = pulses;
            SetDimmed(true);
            _timer = Range(dimDuration);
        }
    }

    private bool ShouldFlicker()
    {
        if (playerLight == null || focusCharge == null) return false;
        if (focusCharge.HasCharge) return false;                  // solo SIN cargas
        if (!playerLight.IsLightOn) return false;                 // la linterna está apagada: nada que parpadear
        if (!flickerWhileHeadDropped && !playerLight.IsHeadAttached) return false;
        return true;
    }

    private void SetDimmed(bool dimmed)
    {
        if (_emitter == null && playerLight != null) _emitter = playerLight.Emitter;
        if (_emitter == null) return;

        _isDimmed = dimmed;
        _emitter.SetFlickerDim(dimmed ? intensityReductionPercent * 0.01f : 0f, affectsLogic);
    }

    private void Stop()
    {
        _flickering = false;
        _pulsesLeft = 0;
        if (_isDimmed || _emitter != null) SetDimmed(false); // siempre deja la luz a su intensidad normal al terminar
        _isDimmed = false;
    }

    private float RandomInterval()
    {
        if (!pickOnlyMinOrMax) return Range(intervalRange);

        // Solo uno de los dos extremos, a cara o cruz.
        float lo = Mathf.Max(0.01f, Mathf.Min(intervalRange.x, intervalRange.y));
        float hi = Mathf.Max(0.01f, Mathf.Max(intervalRange.x, intervalRange.y));
        return Random.value < 0.5f ? lo : hi;
    }

    private static float Range(Vector2 r)
    {
        float lo = Mathf.Min(r.x, r.y);
        float hi = Mathf.Max(r.x, r.y);
        return Random.Range(Mathf.Max(0.01f, lo), Mathf.Max(0.01f, hi));
    }
}
