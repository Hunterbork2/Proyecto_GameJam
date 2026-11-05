using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// HUD del investigador + dueño de la RUEDA DE LUCES.
///   - Muestra el tipo de luz activo (nombre, icono, color), si la linterna está encendida y si la
///     cabeza está puesta o suelta.
///   - Abre/cierra la rueda con 'openWheelKey' (Q): al abrirse el tiempo se detiene (ver LightWheelUI).
///   - Avisos: un 'hint' persistente (ej: "[G] Recoger cabeza") y mensajes temporales (ej: "Pista descubierta").
///   - Panel de nivel completado.
/// Conecta cada referencia en el Inspector con tus elementos de Canvas reales; todas son opcionales
/// salvo que quieras esa parte del HUD.
/// </summary>
public class UIManager : SceneSingleton<UIManager>
{
    [Header("HUD de la luz")]
    [SerializeField] private TMP_Text lightModeText;
    [SerializeField] private Image lightModeIcon;
    [Tooltip("Un Image que se tiñe con el color de la luz actual. Solo se usa el RGB del modo: el Alpha que ya tenga puesto en su Inspector se conserva (para poder dejarlo translúcido).")]
    [SerializeField] private Image lightModeIndicator;
    [Tooltip("Multiplicador de alpha del indicador cuando la linterna está apagada.")]
    [SerializeField, Range(0f, 1f)] private float indicatorOffAlphaFactor = 0.3f;
    [SerializeField] private TMP_Text headStatusText;
    [SerializeField] private string headAttachedLabel = "Cabeza: puesta";
    [SerializeField] private string headDetachedLabel = "Cabeza: suelta";

    [Header("Haz concentrado (barras de carga)")]
    [Tooltip("Las barritas de carga del enfoque (componente FocusChargeBarsUI). Se muestran solo si hay un FocusCharge en la escena.")]
    [SerializeField] private FocusChargeBarsUI focusChargeBars;

    [Header("Avisos")]
    [Tooltip("Aviso persistente (ej: '[G] Recoger cabeza'). Se muestra/oculta con ShowHint/HideHint.")]
    [SerializeField] private TMP_Text hintText;
    [Tooltip("Mensaje temporal que desaparece solo (ej: 'Pista descubierta').")]
    [SerializeField] private TMP_Text messageText;
    [SerializeField] private float messageDuration = 2.5f;
    [SerializeField] private string clueRevealedMessage = "Pista descubierta";
    [SerializeField] private string puzzleSolvedMessage = "Puzzle resuelto";

    [Header("Rueda de luces")]
    [SerializeField] private LightWheelUI lightWheel;
    [SerializeField] private KeyCode openWheelKey = KeyCode.Q;
    [Tooltip("OPCIONAL: se activa mientras la rueda está abierta (ej: un velo oscuro o un texto 'PAUSA').")]
    [SerializeField] private GameObject wheelOpenOverlay;

    [Header("Paneles")]
    [SerializeField] private GameObject levelCompletePanel;

    private bool _focusBarsShown;
    private float _indicatorBaseAlpha = 1f;
    private bool _lightOn = true;
    private Color _indicatorRgb = Color.white;
    private Coroutine _messageRoutine;

    protected override void Awake()
    {
        base.Awake();
        if (lightModeIndicator != null) _indicatorBaseAlpha = lightModeIndicator.color.a;
        if (lightWheel == null) lightWheel = FindFirstObjectByType<LightWheelUI>();
    }

    private void OnEnable()
    {
        EventBus.OnLightModeChanged += HandleLightModeChanged;
        EventBus.OnLightToggled += HandleLightToggled;
        EventBus.OnHeadDetached += HandleHeadDetached;
        EventBus.OnLightWheelToggled += HandleWheelToggled;
        EventBus.OnFocusChargeChanged += HandleFocusChargeChanged;
        EventBus.OnFocusDenied += HandleFocusDenied;
        EventBus.OnClueRevealed += HandleClueRevealed;
        EventBus.OnPuzzleSolved += HandlePuzzleSolved;
        EventBus.OnLevelCompleted += ShowLevelCompletePanel;
    }

    private void OnDisable()
    {
        EventBus.OnLightModeChanged -= HandleLightModeChanged;
        EventBus.OnLightToggled -= HandleLightToggled;
        EventBus.OnHeadDetached -= HandleHeadDetached;
        EventBus.OnLightWheelToggled -= HandleWheelToggled;
        EventBus.OnFocusChargeChanged -= HandleFocusChargeChanged;
        EventBus.OnFocusDenied -= HandleFocusDenied;
        EventBus.OnClueRevealed -= HandleClueRevealed;
        EventBus.OnPuzzleSolved -= HandlePuzzleSolved;
        EventBus.OnLevelCompleted -= ShowLevelCompletePanel;
    }

    private void Start()
    {
        if (levelCompletePanel != null) levelCompletePanel.SetActive(false);
        if (wheelOpenOverlay != null) wheelOpenOverlay.SetActive(false);
        if (focusChargeBars == null && FindFirstObjectByType<FocusCharge>() != null)
            Debug.LogWarning("[UIManager] Hay un FocusCharge en la escena pero el campo 'Focus Charge Bars' está vacío: las barras NO se actualizarán. " +
                             "Arrastra al UIManager el objeto que lleva el componente FocusChargeBarsUI.", this);

        // Oculto hasta el primer aviso de FocusCharge (si ya llegó antes de este Start, se queda visible).
        if (focusChargeBars != null && !_focusBarsShown) focusChargeBars.gameObject.SetActive(false);
        if (hintText != null) hintText.gameObject.SetActive(false);
        if (messageText != null) messageText.gameObject.SetActive(false);
        if (headStatusText != null) headStatusText.text = headAttachedLabel;
    }

    private void Update()
    {
        if (lightWheel == null || !Input.GetKeyDown(openWheelKey)) return;

        if (lightWheel.IsOpen)
        {
            lightWheel.Close();
        }
        else if (!GameplayInput.IsBlocked) // no abrir encima de un diálogo, el teclado de código, etc.
        {
            lightWheel.Open();
        }
    }

    // ---------------------------------------------------------------- Luz

    private void HandleLightModeChanged(LightModeSO mode)
    {
        if (mode == null) return;

        if (lightModeText != null) lightModeText.text = mode.displayName;

        if (lightModeIcon != null)
        {
            lightModeIcon.enabled = mode.icon != null;
            lightModeIcon.sprite = mode.icon;
        }

        _indicatorRgb = mode.color;
        RefreshIndicator();
    }

    private void HandleLightToggled(bool on)
    {
        _lightOn = on;
        RefreshIndicator();
    }

    private void RefreshIndicator()
    {
        if (lightModeIndicator == null) return;
        float a = _indicatorBaseAlpha * (_lightOn ? 1f : indicatorOffAlphaFactor);
        lightModeIndicator.color = new Color(_indicatorRgb.r, _indicatorRgb.g, _indicatorRgb.b, a);
    }

    private void HandleHeadDetached(bool detached)
    {
        if (headStatusText != null) headStatusText.text = detached ? headDetachedLabel : headAttachedLabel;
    }

    private void HandleWheelToggled(bool open)
    {
        if (wheelOpenOverlay != null) wheelOpenOverlay.SetActive(open);
    }

    private void HandleFocusChargeChanged(float current, float max)
    {
        if (focusChargeBars == null) return;
        _focusBarsShown = true;
        if (!focusChargeBars.gameObject.activeSelf) focusChargeBars.gameObject.SetActive(true);
        focusChargeBars.SetCharge(current, max);
    }

    private void HandleFocusDenied()
    {
        if (focusChargeBars != null) focusChargeBars.FlashDenied();
    }

    // ---------------------------------------------------------------- Avisos

    public void ShowHint(string text)
    {
        if (hintText == null) return;
        hintText.text = text;
        hintText.gameObject.SetActive(true);
    }

    public void HideHint()
    {
        if (hintText != null) hintText.gameObject.SetActive(false);
    }

    /// <summary>Mensaje temporal. Usa tiempo real, así se ve aunque el tiempo esté detenido.</summary>
    public void ShowMessage(string text)
    {
        if (messageText == null) return;
        if (_messageRoutine != null) StopCoroutine(_messageRoutine);
        _messageRoutine = StartCoroutine(MessageRoutine(text));
    }

    private IEnumerator MessageRoutine(string text)
    {
        messageText.text = text;
        messageText.gameObject.SetActive(true);
        yield return new WaitForSecondsRealtime(messageDuration);
        messageText.gameObject.SetActive(false);
        _messageRoutine = null;
    }

    private void HandleClueRevealed(string clueId) => ShowMessage(clueRevealedMessage);
    private void HandlePuzzleSolved(string puzzleId) => ShowMessage(puzzleSolvedMessage);

    // ---------------------------------------------------------------- Paneles

    private void ShowLevelCompletePanel()
    {
        if (levelCompletePanel != null) levelCompletePanel.SetActive(true);
    }
}
