using UnityEngine;

/// <summary>
/// El RECURSO del haz concentrado: N barras (cargas) que se vacían mientras concentras la luz.
/// Va en el Player, junto a PlayerLightController. Sin este componente el enfoque es ilimitado.
///
/// Cómo se gasta: mientras mantienes el enfoque, cada barra dura 'Seconds Per Bar' segundos y se vacían de DERECHA a
/// IZQUIERDA (primero la última). Con 0 barras el haz vuelve a ser normal y no puedes volver a concentrar hasta recargar.
///
/// Cómo se recarga (todas opcionales y combinables):
///   - Cerca de un objeto: FocusRechargeStation.
///   - Con un item: ItemSO con 'Recharges Focus Beam' (botón Usar del inventario, o la tecla rápida de aquí).
///   - Pasivamente con el tiempo: 'Passive Regen Bars Per Second' (0 = desactivado).
///   - Desde código: Recharge(bars) / RechargeFull().
/// </summary>
/// <summary>Cómo se gastan las cargas.</summary>
public enum FocusCostMode
{
    /// <summary>Se gastan CON EL TIEMPO mientras mantienes el enfoque ('Seconds Per Bar').</summary>
    OverTime,
    /// <summary>Concentrar la luz es gratis; se gastan al ACTIVAR (gatillar los eventos de) un objeto que exige haz concentrado.</summary>
    PerActivation,
    /// <summary>Las dos cosas: tiempo mientras concentras y, además, un coste al activar objetos.</summary>
    Both,
}

public class FocusCharge : MonoBehaviour
{
    /// <summary>El FocusCharge de la escena (un solo jugador). Lo usan items, estaciones y objetos para no depender de en qué GameObject lo pusiste.</summary>
    public static FocusCharge Active { get; private set; }

    /// <summary>Busca el FocusCharge del jugador: primero en su jerarquía y, si no, el de la escena.</summary>
    public static FocusCharge Resolve(GameObject player)
    {
        if (player != null)
        {
            var found = player.GetComponentInChildren<FocusCharge>();
            if (found == null) found = player.GetComponentInParent<FocusCharge>();
            if (found != null) return found;
        }
        return Active;
    }

    [Header("Cómo se gastan las cargas")]
    [Tooltip("OverTime: se gastan con el tiempo mientras concentras. PerActivation: concentrar es gratis y cada vez que se ACTIVA un objeto que exige haz concentrado se gasta su coste. Both: las dos.")]
    [SerializeField] private FocusCostMode costMode = FocusCostMode.OverTime;
    [Tooltip("PerActivation / Both: barras que cuesta activar un objeto que exige haz concentrado, si el objeto no define las suyas (Illuminable → Focus Cost Bars). 0 = gratis.")]
    [SerializeField, Min(0f)] private float defaultBarsPerActivation = 1f;

    [Header("Recurso")]
    [Tooltip("Cuántas barras (cargas) tiene el jugador al máximo. Es también cuántos segmentos dibuja la UI.")]
    [SerializeField, Min(1)] private int maxBars = 5;
    [Tooltip("SOLO en OverTime y Both: segundos de enfoque continuo que dura UNA barra. Con 5 barras y 3 s: 15 s de enfoque en total. (En PerActivation no se usa.)")]
    [SerializeField, Min(0.1f)] private float secondsPerBar = 3f;
    [SerializeField] private bool startFull = true;
    [Tooltip("Si no empieza llena: con cuántas barras arranca.")]
    [SerializeField, Min(0f)] private float startingBars = 2f;
    [Tooltip("Mínimo de carga (en barras) para poder EMPEZAR a concentrar. Evita activarlo con una migaja.")]
    [SerializeField, Min(0f)] private float minBarsToStart = 0.1f;

    [Header("Recarga pasiva (opcional)")]
    [Tooltip("Barras que se recuperan por segundo cuando no estás concentrando. 0 = sin recarga pasiva (solo estaciones e items).")]
    [SerializeField, Min(0f)] private float passiveRegenBarsPerSecond = 0f;
    [Tooltip("Segundos sin concentrar antes de que empiece la recarga pasiva.")]
    [SerializeField, Min(0f)] private float passiveRegenDelay = 2f;

    [Header("Cabeza suelta")]
    [Tooltip("Tildado: la cabeza dejada en el suelo con el haz concentrado TAMBIÉN gasta carga (y al vaciarse deja de estar concentrada). Destildado: la cabeza suelta mantiene el enfoque gratis.")]
    [SerializeField] private bool droppedHeadDrainsCharge = false;

    [Header("Recoger la cabeza")]
    [Tooltip("Tildado: recoger la cabeza (con la tecla o desde la rueda) CUESTA carga. Es independiente del Cost Mode. " +
             "Nunca bloquea la recogida si no alcanzan las cargas (dejaría al jugador sin cabeza y sin forma de recuperarla): en ese caso se queda en 0. " +
             "Tampoco cuesta cuando la cabeza vuelve sola por el seguro de PlayerLightController.")]
    [SerializeField] private bool headPickupCostsBars = false;
    [Tooltip("Barras que cuesta recoger la cabeza (1 = una barra entera).")]
    [SerializeField, Min(0f)] private float headPickupCostBars = 1f;

    [Header("Uso rápido de items")]
    [Tooltip("Tecla que usa el primer item del inventario con 'Recharges Focus Beam'. KeyCode.None = desactivada (queda el botón Usar del inventario).")]
    [SerializeField] private KeyCode quickUseItemKey = KeyCode.R;

    [Header("Depuración (solo lectura mientras juegas)")]
    [Tooltip("Carga actual en barras, para comprobar en el Inspector que se gasta aunque la UI no se actualice.")]
    [SerializeField] private float currentBarsDebug;

    private float _charge;
    private float _idleTimer;
    private float _lastNotified = -1f;

    /// <summary>Carga actual en barras (0..MaxBars; 3.4 = tres barras llenas y la cuarta al 40 %).</summary>
    public float Charge => _charge;
    public int MaxBars => maxBars;
    public float Normalized => maxBars > 0 ? _charge / maxBars : 0f;
    public bool HasCharge => _charge > 0.0001f;
    public bool IsFull => _charge >= maxBars - 0.0001f;
    public bool CanStartFocus => _charge >= Mathf.Max(0.0001f, minBarsToStart);
    public bool DroppedHeadDrainsCharge => droppedHeadDrainsCharge;
    public FocusCostMode CostMode => costMode;
    public bool DrainsOverTime => costMode != FocusCostMode.PerActivation;
    public bool ChargesPerActivation => costMode != FocusCostMode.OverTime;

    /// <summary>Lo llama PlayerLightController al recoger la cabeza: cobra su coste si está activado ('Head Pickup Costs Bars').</summary>
    public void ChargeHeadPickup()
    {
        if (headPickupCostsBars && headPickupCostBars > 0f) Spend(headPickupCostBars);
    }

    /// <summary>Barras que cuesta activar este objeto: las suyas, o las de por defecto si no define ninguna (-1).</summary>
    public float CostFor(Illuminable obj)
    {
        float own = obj != null ? obj.FocusCostBars : -1f;
        return own >= 0f ? own : defaultBarsPerActivation;
    }

    /// <summary>¿Alcanza la carga para pagar 'bars'?</summary>
    public bool CanAfford(float bars) => bars <= 0f || _charge >= bars - 0.0001f;

    private void Awake()
    {
        _charge = startFull ? maxBars : Mathf.Clamp(startingBars, 0f, maxBars);
    }

    private void OnEnable()
    {
        Active = this;
        EventBus.OnIlluminated += HandleIlluminated;
    }

    private void OnDisable()
    {
        if (Active == this) Active = null;
        EventBus.OnIlluminated -= HandleIlluminated;
    }

    // Un objeto que exige haz concentrado acaba de ACTIVARSE (se gatillan sus eventos): se paga su coste.
    private void HandleIlluminated(Illuminable obj, LightModeSO mode)
    {
        if (!ChargesPerActivation || obj == null || !obj.RequiresFocusedBeam) return;

        float cost = CostFor(obj);
        if (cost > 0f) Spend(cost);
    }

    private void Start() => Notify(force: true); // inicializa la UI

    private void Update()
    {
        currentBarsDebug = _charge;
        _idleTimer += Time.deltaTime;

        if (passiveRegenBarsPerSecond > 0f && _idleTimer >= passiveRegenDelay && !IsFull)
            AddCharge(-passiveRegenBarsPerSecond * Time.deltaTime);

        if (quickUseItemKey != KeyCode.None && Input.GetKeyDown(quickUseItemKey) && !GameplayInput.IsBlocked)
            TryQuickUseItem();
    }

    /// <summary>
    /// Gasta 'dt' segundos de enfoque. Devuelve true si todavía queda carga después (se puede seguir concentrando).
    /// Lo llama PlayerLightController cada frame que concentras.
    /// </summary>
    public bool Consume(float dt)
    {
        _idleTimer = 0f; // mientras gasta no hay recarga pasiva
        if (_charge <= 0f) return false;

        // PerActivation: concentrar no gasta nada con el tiempo; solo hace falta que quede carga.
        if (!DrainsOverTime) return true;

        _charge = Mathf.Max(0f, _charge - dt / secondsPerBar);
        Notify();

        if (_charge <= 0f)
        {
            EventBus.RaiseFocusDepleted();
            return false;
        }
        return true;
    }

    /// <summary>Gasta 'bars' de golpe (el coste de activar un objeto). Si no alcanza, se queda en 0.</summary>
    public void Spend(float bars)
    {
        if (bars <= 0f || _charge <= 0f) return;

        _idleTimer = 0f;
        _charge = Mathf.Max(0f, _charge - bars);
        Notify();
        if (_charge <= 0f) EventBus.RaiseFocusDepleted();
    }

    /// <summary>Suma barras (con el tope en MaxBars). 'announce' dispara el aviso/sonido de "recargado".</summary>
    public void Recharge(float bars, bool announce = true)
    {
        if (bars <= 0f) return;
        AddCharge(bars);
        if (announce) EventBus.RaiseFocusRecharged(bars);
    }

    public void RechargeFull(bool announce = true) => Recharge(maxBars - _charge, announce);

    /// <summary>Cambia el máximo de barras (ej: una mejora). Si crece, las nuevas barras empiezan vacías.</summary>
    public void SetMaxBars(int bars)
    {
        maxBars = Mathf.Max(1, bars);
        _charge = Mathf.Min(_charge, maxBars);
        Notify(force: true);
    }

    private void AddCharge(float bars)
    {
        _charge = Mathf.Min(maxBars, _charge + bars);
        Notify();
    }

    private void Notify(bool force = false)
    {
        if (!force && Mathf.Abs(_charge - _lastNotified) < 0.002f) return;
        _lastNotified = _charge;
        EventBus.RaiseFocusChargeChanged(_charge, maxBars);
    }

    private void TryQuickUseItem()
    {
        var inv = InventoryManager.Instance;
        if (inv == null) return;

        foreach (var kv in inv.Items)
        {
            ItemSO item = kv.Key;
            if (item == null || !item.RechargesFromInventory || kv.Value <= 0 || !item.CanUse(gameObject)) continue;
            inv.UseItem(item);
            break; // UseItem modifica el diccionario: no seguir iterando
        }
    }
}
