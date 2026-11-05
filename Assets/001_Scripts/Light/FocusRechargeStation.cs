using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Un punto donde el jugador RECARGA el haz concentrado al acercarse: una batería, un enchufe, una fuente de energía...
///
/// Dos modos:
///   OverTime — mientras estás dentro del rango se va rellenando poco a poco ('Bars Per Second'). Con 'Require Interact Key'
///              hay que MANTENER la tecla para recargar; sin ella es automático.
///   Instant  — da 'Bars Per Use' de golpe (o llena todo). Con tecla: al pulsarla; sin tecla: al entrar al rango.
///
/// 'Reserve Bars' limita cuánta energía tiene la estación en total (una pila que se agota). -1 = infinita.
/// 'Required Illumination' (opcional): solo funciona mientras un Illuminable está activado (ej: hay que iluminarla con luz UV).
/// El rango es ajustable y se dibuja como una esfera en la vista de Escena.
/// </summary>
public class FocusRechargeStation : MonoBehaviour
{
    public enum RechargeMode { OverTime, Instant }

    [Header("Zona")]
    [Tooltip("Distancia (metros) a la que funciona. Se ve como una esfera verde azulada en la vista de Escena.")]
    [SerializeField, Min(0.1f)] private float range = 2.5f;

    [Header("Recarga")]
    [SerializeField] private RechargeMode mode = RechargeMode.OverTime;
    [Tooltip("OverTime: barras que da por segundo.")]
    [SerializeField, Min(0.01f)] private float barsPerSecond = 1f;
    [Tooltip("Instant: barras que da por uso.")]
    [SerializeField, Min(0.1f)] private float barsPerUse = 2f;
    [Tooltip("Instant: llena todas las barras en vez de 'Bars Per Use'.")]
    [SerializeField] private bool instantFillsCompletely = false;
    [Tooltip("Instant: segundos antes de poder volver a usarla.")]
    [SerializeField, Min(0f)] private float cooldownSeconds = 1f;

    [Header("Interacción")]
    [Tooltip("Tildado: hay que pulsar (Instant) o mantener (OverTime) la tecla. Destildado: automático al estar en rango.")]
    [SerializeField] private bool requireInteractKey = false;
    [SerializeField] private KeyCode interactKey = KeyCode.F;

    [Header("Reserva")]
    [Tooltip("Barras totales que puede dar esta estación antes de agotarse. -1 = infinita.")]
    [SerializeField] private float reserveBars = -1f;

    [Header("Opcional")]
    [Tooltip("Si se asigna, la estación SOLO funciona mientras este Illuminable esté activado (ej: hay que iluminar la batería con la luz correcta).")]
    [SerializeField] private Illuminable requiredIllumination;
    [Tooltip("Aviso al acercarse (ej: un Canvas World Space con '[F] Recargar'). Se activa solo cuando se puede usar. Ponle el componente Billboard.")]
    [SerializeField] private GameObject promptRoot;
    [Tooltip("Efecto (partículas, luz...) que se enciende MIENTRAS está recargando.")]
    [SerializeField] private GameObject chargingEffect;
    public UnityEvent onRecharge;
    public UnityEvent onDepleted;

    [Header("Gizmos")]
    [SerializeField] private bool alwaysShowGizmos = true;

    private Transform _player;
    private FocusCharge _charge;
    private float _cooldown;
    private bool _wasCharging;

    public bool IsDepleted => reserveBars == 0f;

    private void Awake()
    {
        var p = GameObject.FindGameObjectWithTag("Player");
        if (p != null)
        {
            _player = p.transform;
        }
        _charge = FocusCharge.Resolve(p);
        if (promptRoot != null) promptRoot.SetActive(false);
        if (chargingEffect != null) chargingEffect.SetActive(false);
    }

    private void Update()
    {
        _cooldown -= Time.deltaTime;
        if (_charge == null) _charge = FocusCharge.Resolve(_player != null ? _player.gameObject : null); // por si aún no estaba activo en Awake

        bool charging = false;
        bool canPrompt = false;

        if (_player != null && _charge != null && !IsDepleted && !GameplayInput.IsBlocked)
        {
            bool inRange = Vector3.Distance(transform.position, _player.position) <= range;
            bool lit = requiredIllumination == null || requiredIllumination.IsActivated;

            if (inRange && lit && !_charge.IsFull)
            {
                canPrompt = requireInteractKey;

                if (mode == RechargeMode.OverTime)
                {
                    if (!requireInteractKey || Input.GetKey(interactKey))
                        charging = DoOverTime();
                }
                else if (_cooldown <= 0f && (!requireInteractKey || Input.GetKeyDown(interactKey)))
                {
                    DoInstant();
                }
            }
        }

        if (promptRoot != null && promptRoot.activeSelf != canPrompt) promptRoot.SetActive(canPrompt);
        if (chargingEffect != null && chargingEffect.activeSelf != charging) chargingEffect.SetActive(charging);
        _wasCharging = charging;
    }

    private bool DoOverTime()
    {
        float amount = barsPerSecond * Time.deltaTime;
        amount = Mathf.Min(amount, _charge.MaxBars - _charge.Charge);
        if (reserveBars >= 0f) amount = Mathf.Min(amount, reserveBars);
        if (amount <= 0f) return false;

        // El aviso/sonido solo al EMPEZAR a recargar, no cada frame.
        _charge.Recharge(amount, announce: !_wasCharging);
        if (!_wasCharging) onRecharge.Invoke();
        SpendReserve(amount);
        return true;
    }

    private void DoInstant()
    {
        float amount = instantFillsCompletely ? _charge.MaxBars - _charge.Charge : barsPerUse;
        amount = Mathf.Min(amount, _charge.MaxBars - _charge.Charge);
        if (reserveBars >= 0f) amount = Mathf.Min(amount, reserveBars);
        if (amount <= 0f) return;

        _charge.Recharge(amount);
        onRecharge.Invoke();
        _cooldown = cooldownSeconds;
        SpendReserve(amount);
    }

    private void SpendReserve(float amount)
    {
        if (reserveBars < 0f) return; // infinita
        reserveBars = Mathf.Max(0f, reserveBars - amount);
        if (reserveBars <= 0f) onDepleted.Invoke();
    }

    private void OnDrawGizmos()
    {
        if (alwaysShowGizmos) DrawRange(0.6f);
    }

    private void OnDrawGizmosSelected()
    {
        DrawRange(1f);
    }

    private void DrawRange(float alpha)
    {
        Color c = IsDepleted ? new Color(0.5f, 0.5f, 0.5f, alpha) : new Color(0.2f, 1f, 0.7f, alpha);
        GizmoDraw.RangeSphere(transform.position, range, c);

        string what = mode == RechargeMode.OverTime ? $"+{barsPerSecond:0.#} barras/s" : (instantFillsCompletely ? "llena todo" : $"+{barsPerUse:0.#} barras");
        string reserve = reserveBars < 0f ? "∞" : $"{reserveBars:0.#}";
        GizmoDraw.Label(transform.position + Vector3.up * (range + 0.2f), $"Recarga: {range:0.#} m · {what} · reserva {reserve}", c);
    }
}
