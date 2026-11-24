using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Lo INVERSO de FocusRechargeStation: un punto estático donde el jugador PIERDE carga del haz concentrado
/// al entrar en su zona: un campo que absorbe energía, una trampa, un cable sobrecargado, una zona de interferencia...
///
/// Dos modos:
///   OverTime — mientras estás dentro del rango se va vaciando poco a poco ('Bars Per Second'). Con 'Require Interact Key'
///              hay que MANTENER la tecla para descargar; sin ella es automático (una zona hostil).
///   Instant  — quita 'Bars Per Use' de golpe (o vacía todo). Con tecla: al pulsarla; sin tecla: al entrar al rango.
///
/// 'Capacity Bars' limita cuánta energía puede absorber la estación en total (se "satura" y deja de funcionar). -1 = infinita.
/// 'Required Illumination' (opcional): solo funciona mientras un Illuminable está activado.
/// El rango es ajustable y se dibuja como una esfera en la vista de Escena (roja, para distinguirla de la de recarga).
///
/// Va en un objeto estático de la escena. Usa el mismo FocusCharge del jugador que FocusRechargeStation.
/// Ojo: si una estación de recarga y una de descarga se solapan, se anulan entre sí.
/// </summary>
public class FocusDrainStation : MonoBehaviour
{
    public enum DrainMode { OverTime, Instant }

    [Header("Zona")]
    [Tooltip("Distancia (metros) a la que funciona. Se ve como una esfera roja en la vista de Escena.")]
    [SerializeField, Min(0.1f)] private float range = 2.5f;

    [Header("Descarga")]
    [SerializeField] private DrainMode mode = DrainMode.OverTime;
    [Tooltip("OverTime: barras que quita por segundo.")]
    [SerializeField, Min(0.01f)] private float barsPerSecond = 1f;
    [Tooltip("Instant: barras que quita por uso.")]
    [SerializeField, Min(0.1f)] private float barsPerUse = 2f;
    [Tooltip("Instant: vacía todas las barras en vez de 'Bars Per Use'.")]
    [SerializeField] private bool instantDrainsCompletely = false;
    [Tooltip("Instant: segundos antes de poder volver a usarla.")]
    [SerializeField, Min(0f)] private float cooldownSeconds = 1f;

    [Header("Interacción")]
    [Tooltip("Tildado: hay que pulsar (Instant) o mantener (OverTime) la tecla. Destildado: automático al estar en rango.")]
    [SerializeField] private bool requireInteractKey = false;
    [SerializeField] private KeyCode interactKey = KeyCode.F;

    [Header("Capacidad")]
    [Tooltip("Barras totales que puede absorber esta estación antes de saturarse y dejar de funcionar. -1 = infinita.")]
    [SerializeField] private float capacityBars = -1f;

    [Header("Opcional")]
    [Tooltip("Si se asigna, la estación SOLO funciona mientras este Illuminable esté activado.")]
    [SerializeField] private Illuminable requiredIllumination;
    [Tooltip("Aviso al acercarse (ej: un Canvas World Space con '[F] Descargar'). Se activa solo cuando se puede usar. Ponle el componente Billboard.")]
    [SerializeField] private GameObject promptRoot;
    [Tooltip("Efecto (partículas, luz...) que se enciende MIENTRAS está descargando.")]
    [SerializeField] private GameObject drainingEffect;
    [Tooltip("Sonido al empezar a descargar (OverTime) o en cada uso (Instant). Va por el AudioManager, respeta el volumen de SFX.")]
    [SerializeField] private AudioClip drainClip;
    public UnityEvent onDrain;
    public UnityEvent onSaturated;

    [Header("Gizmos")]
    [SerializeField] private bool alwaysShowGizmos = true;

    private Transform _player;
    private FocusCharge _charge;
    private float _cooldown;
    private bool _wasDraining;

    /// <summary>True cuando ya absorbió toda su capacidad y no hace nada más.</summary>
    public bool IsSaturated => capacityBars == 0f;

    private void Awake()
    {
        var p = GameObject.FindGameObjectWithTag("Player");
        if (p != null)
        {
            _player = p.transform;
        }
        _charge = FocusCharge.Resolve(p);
        if (promptRoot != null) promptRoot.SetActive(false);
        if (drainingEffect != null) drainingEffect.SetActive(false);
    }

    private void Update()
    {
        _cooldown -= Time.deltaTime;
        if (_charge == null) _charge = FocusCharge.Resolve(_player != null ? _player.gameObject : null); // por si aún no estaba activo en Awake

        bool draining = false;
        bool canPrompt = false;

        if (_player != null && _charge != null && !IsSaturated && !GameplayInput.IsBlocked)
        {
            bool inRange = Vector3.Distance(transform.position, _player.position) <= range;
            bool lit = requiredIllumination == null || requiredIllumination.IsActivated;

            if (inRange && lit && _charge.HasCharge)
            {
                canPrompt = requireInteractKey;

                if (mode == DrainMode.OverTime)
                {
                    if (!requireInteractKey || Input.GetKey(interactKey))
                        draining = DoOverTime();
                }
                else if (_cooldown <= 0f && (!requireInteractKey || Input.GetKeyDown(interactKey)))
                {
                    DoInstant();
                }
            }
        }

        if (promptRoot != null && promptRoot.activeSelf != canPrompt) promptRoot.SetActive(canPrompt);
        if (drainingEffect != null && drainingEffect.activeSelf != draining) drainingEffect.SetActive(draining);
        _wasDraining = draining;
    }

    private bool DoOverTime()
    {
        float amount = barsPerSecond * Time.deltaTime;
        amount = Mathf.Min(amount, _charge.Charge);
        if (capacityBars >= 0f) amount = Mathf.Min(amount, capacityBars);
        if (amount <= 0f) return false;

        _charge.Spend(amount);
        if (!_wasDraining) NotifyDrain(); // el aviso/sonido solo al EMPEZAR, no cada frame
        UseCapacity(amount);
        return true;
    }

    private void DoInstant()
    {
        float amount = instantDrainsCompletely ? _charge.Charge : barsPerUse;
        amount = Mathf.Min(amount, _charge.Charge);
        if (capacityBars >= 0f) amount = Mathf.Min(amount, capacityBars);
        if (amount <= 0f) return;

        _charge.Spend(amount);
        NotifyDrain();
        _cooldown = cooldownSeconds;
        UseCapacity(amount);
    }

    private void NotifyDrain()
    {
        onDrain.Invoke();
        if (drainClip != null && AudioManager.Instance != null) AudioManager.Instance.PlaySfx(drainClip);
    }

    private void UseCapacity(float amount)
    {
        if (capacityBars < 0f) return; // infinita
        capacityBars = Mathf.Max(0f, capacityBars - amount);
        if (capacityBars <= 0f) onSaturated.Invoke();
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
        Color c = IsSaturated ? new Color(0.5f, 0.5f, 0.5f, alpha) : new Color(1f, 0.25f, 0.35f, alpha);
        GizmoDraw.RangeSphere(transform.position, range, c);

        string what = mode == DrainMode.OverTime ? $"-{barsPerSecond:0.#} barras/s" : (instantDrainsCompletely ? "vacía todo" : $"-{barsPerUse:0.#} barras");
        string capacity = capacityBars < 0f ? "∞" : $"{capacityBars:0.#}";
        GizmoDraw.Label(transform.position + Vector3.up * (range + 0.2f), $"Descarga: {range:0.#} m · {what} · capacidad {capacity}", c);
    }
}
