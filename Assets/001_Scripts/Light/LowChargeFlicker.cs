using UnityEngine;

/// <summary>
/// Parpadeo de "batería agotada": cuando el jugador se queda SIN cargas del haz concentrado, la luz hace on/off
/// de vez en cuando, como una linterna sin pilas. Va en el Player (junto a PlayerLightController y FocusCharge).
///
/// El patrón se repite mientras no haya cargas:
///     espera un tiempo AL AZAR entre 'Interval Range' (por defecto 2 a 3 s)
///     -> parpadea 'Pulses' veces (apagado breve / encendido breve, "on/off, on/off")
///     -> vuelve a esperar otro tiempo al azar...
/// En cuanto recuperas carga (o apagas la linterna, o sueltas la cabeza) deja de parpadear y la luz queda estable.
/// </summary>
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
    [Tooltip("Cuántas veces se apaga y enciende en cada ráfaga. 2 = on/off, on/off.")]
    [SerializeField, Min(1)] private int pulses = 2;
    [Tooltip("Cuánto dura cada apagón (segundos). Elige al azar entre X e Y.")]
    [SerializeField] private Vector2 offDuration = new Vector2(0.06f, 0.14f);
    [Tooltip("Cuánto dura cada encendido entre apagones (segundos). Elige al azar entre X e Y.")]
    [SerializeField] private Vector2 onDuration = new Vector2(0.06f, 0.14f);

    [Header("Efecto")]
    [Tooltip("Destildado: solo parpadea el componente Light (lo que se ve). Tildado: durante el apagón también deja de iluminar de verdad (objetos y suelo). " +
             "Los apagones son más cortos que el 'Grace Time' de los Illuminable, así que normalmente no desactivan nada.")]
    [SerializeField] private bool affectsLogic = false;

    private LightEmitter _emitter;
    private bool _flickering;     // dentro del ciclo de parpadeo (esperando o en ráfaga)
    private bool _isOff;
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
        if (playerLight != null && playerLight.Emitter != null && !playerLight.Emitter.HasUnityLight && !affectsLogic)
        {
            Debug.LogWarning("[LowChargeFlicker] El LightEmitter no tiene un 'Unity Light' asignado, así que el parpadeo visual no tendrá efecto. " +
                             "Arrastra el Light (Spot) al campo 'Unity Light' del LightEmitter, o tilda 'Affects Logic'.", this);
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
            _isOff = false;
            _pulsesLeft = 0;
            _timer = RandomInterval(); // la primera ráfaga llega pasado el intervalo, no al instante
        }

        _timer -= Time.deltaTime;
        if (_timer > 0f) return;

        if (_isOff)
        {
            // Termina un apagón: se enciende.
            SetOff(false);
            _pulsesLeft--;
            _timer = _pulsesLeft > 0 ? Range(onDuration) : RandomInterval();
        }
        else if (_pulsesLeft > 0)
        {
            // Siguiente apagón de la ráfaga.
            SetOff(true);
            _timer = Range(offDuration);
        }
        else
        {
            // Empieza una ráfaga nueva.
            _pulsesLeft = pulses;
            SetOff(true);
            _timer = Range(offDuration);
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

    private void SetOff(bool off)
    {
        if (_emitter == null && playerLight != null) _emitter = playerLight.Emitter;
        if (_emitter == null) return;

        _isOff = off;
        _emitter.SetFlickerOff(off, affectsLogic);
    }

    private void Stop()
    {
        _flickering = false;
        _pulsesLeft = 0;
        if (_isOff || _emitter != null) SetOff(false); // siempre deja la luz estable al terminar
        _isOff = false;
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
