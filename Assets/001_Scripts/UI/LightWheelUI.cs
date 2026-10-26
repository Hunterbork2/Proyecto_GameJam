using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// RUEDA de tipos de luz (antes: TowerActionMenuUI, el menú Mejorar/Vender/Reparar de las torres).
///
/// Mismo principio que el menú de torres: botones de UI normales (Canvas + Button) — no objetos 3D —
/// así heredas gratis Navigation, sonidos, Raycast Target, etc. La diferencia: los botones se reparten
/// en CÍRCULO (uno por LightModeSO + uno para soltar/recoger la cabeza) y, mientras la rueda está
/// abierta, el TIEMPO SE DETIENE (Time.timeScale = 0) y se libera el cursor.
///
/// La abre/cierra UIManager con su tecla (Q por defecto). También cierra con Escape y con el botón central.
/// Todo lo animado usa tiempo real (unscaled), porque timeScale vale 0 mientras está abierta.
///
/// SETUP DE LA JERARQUÍA (Canvas en modo Screen Space - Overlay):
///   LightWheel                 (este script; siempre activo)
///    └─ Panel                  (RectTransform -> campo 'panel'; se activa/desactiva. Opcional: CanvasGroup para el fade)
///        ├─ SlotsRoot          (RectTransform vacío en el centro -> 'slotsRoot')
///        ├─ CenterTitle        (TMP_Text -> nombre de la luz señalada)
///        ├─ CenterDescription  (TMP_Text -> su descripción)
///        └─ CancelButton       (Button pequeño en el centro)
///   + un prefab 'slotPrefab': Button + Image(fondo) + hijo Image "Icon" + hijo TMP_Text "Label" + LightWheelSlot.
/// </summary>
public class LightWheelUI : MonoBehaviour
{
    [Header("Referencias")]
    [SerializeField] private Camera mainCamera;
    [SerializeField] private PlayerLightController playerLight;
    [Tooltip("El contenedor que se activa/desactiva y se reposiciona. Su pivote debe estar en el centro.")]
    [SerializeField] private RectTransform panel;
    [Tooltip("Dentro del panel: aquí se instancian los botones, distribuidos en círculo alrededor de su centro.")]
    [SerializeField] private RectTransform slotsRoot;
    [SerializeField] private LightWheelSlot slotPrefab;
    [Tooltip("OPCIONAL: CanvasGroup del panel, para el fade-in al abrir.")]
    [SerializeField] private CanvasGroup panelCanvasGroup;

    [Header("Centro de la rueda")]
    [SerializeField] private TMP_Text centerTitle;
    [SerializeField] private TMP_Text centerDescription;
    [SerializeField] private Button cancelButton;

    [Header("Forma")]
    [Tooltip("Distancia del centro a cada botón (en unidades de Canvas).")]
    [SerializeField, Min(10f)] private float radius = 180f;
    [Tooltip("Ángulo del primer botón: 90 = arriba, 0 = derecha.")]
    [SerializeField] private float startAngleDegrees = 90f;
    [SerializeField] private bool clockwise = true;

    [Header("Posición")]
    [Tooltip("Si está tildado, la rueda se abre sobre la cabeza del jugador en pantalla (como el menú de las torres seguía a la torre). Si no, en el centro de la pantalla.")]
    [SerializeField] private bool anchorToPlayerHead = false;
    [Tooltip("Ajuste fino extra sobre el punto de la cabeza (mundo).")]
    [SerializeField] private Vector3 extraOffset = Vector3.zero;
    [SerializeField] private float screenMargin = 60f;

    [Header("Acción de cabeza")]
    [SerializeField] private Color headActionColor = new Color(1f, 0.75f, 0.2f, 1f);

    [Header("Textos (editables)")]
    [Tooltip("Se añade al nombre de una luz que aún no has desbloqueado.")]
    [SerializeField] private string lockedSuffix = " (bloqueada)";
    [SerializeField] private string lockedDescription = "Aún no tienes este tipo de luz.";
    [SerializeField] private string needHeadDescription = "Necesitas la cabeza puesta para cambiar de luz.";
    [SerializeField] private string dropHeadLabel = "Soltar cabeza";
    [SerializeField, TextArea] private string dropHeadDescription = "Deja la cabeza aquí: seguirá iluminando mientras exploras sin ella.";
    [SerializeField] private string pickUpHeadLabel = "Recoger cabeza";
    [SerializeField, TextArea] private string pickUpHeadDescription = "Vuelve a ponerte la cabeza.";
    [SerializeField] private string headFarLabel = "Cabeza lejos";
    [SerializeField, TextArea] private string headFarDescription = "Acércate a tu cabeza para recogerla.";
    [Tooltip("Título del centro cuando no hay ninguna luz activa.")]
    [SerializeField] private string defaultCenterTitle = "Luces";
    [SerializeField] private string defaultCenterDescription = "Elige un tipo de luz";

    [Header("Animación y entrada")]
    [SerializeField] private float popInDuration = 0.15f;
    [SerializeField] private KeyCode closeKey = KeyCode.Escape;

    private readonly List<LightWheelSlot> _slots = new List<LightWheelSlot>();
    private float _timeScaleBefore = 1f;
    private Coroutine _popRoutine;

    public bool IsOpen { get; private set; }

    private void Awake()
    {
        if (mainCamera == null) mainCamera = Camera.main;
        if (playerLight == null) playerLight = FindFirstObjectByType<PlayerLightController>();

        if (cancelButton != null) cancelButton.onClick.AddListener(Close);

        if (panel != null) panel.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        // Si el objeto se desactiva con la rueda abierta, no dejar el juego congelado.
        if (IsOpen) Close();
    }

    private void Update()
    {
        if (IsOpen && Input.GetKeyDown(closeKey)) Close();
    }

    // ------------------------------------------------------------------ Abrir / cerrar

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public void Open()
    {
        if (IsOpen || panel == null || playerLight == null || slotPrefab == null) return;

        IsOpen = true;

        // PARA EL TIEMPO. Se guarda el valor anterior (nunca asumir que era 1).
        _timeScaleBefore = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        GameplayInput.Push();

        panel.gameObject.SetActive(true);
        Rebuild();
        PositionPanel();
        ShowDefaultCenterText();

        if (_popRoutine != null) StopCoroutine(_popRoutine);
        _popRoutine = StartCoroutine(PopIn());

        EventBus.RaiseLightWheelToggled(true);
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;

        if (_popRoutine != null) StopCoroutine(_popRoutine);
        _popRoutine = null;

        if (panel != null) panel.gameObject.SetActive(false);

        Time.timeScale = _timeScaleBefore;
        GameplayInput.Pop();

        EventBus.RaiseLightWheelToggled(false);
    }

    // ------------------------------------------------------------------ Construcción de la rueda

    /// <summary>Vuelve a crear los botones según los tipos de luz y el estado actual de la cabeza.</summary>
    private void Rebuild()
    {
        foreach (var s in _slots)
        {
            if (s == null) continue;
            s.gameObject.SetActive(false);
            Destroy(s.gameObject);
        }
        _slots.Clear();

        IReadOnlyList<LightModeSO> modes = playerLight.AllModes;
        int total = modes.Count + 1; // +1: la acción de soltar/recoger la cabeza

        for (int i = 0; i < modes.Count; i++)
        {
            LightModeSO mode = modes[i];
            if (mode == null) continue;

            bool unlocked = playerLight.IsUnlocked(mode);
            bool usable = unlocked && playerLight.CanChangeMode;

            string title = unlocked ? mode.displayName : mode.displayName + lockedSuffix;
            string description = !unlocked ? lockedDescription
                               : !playerLight.CanChangeMode ? needHeadDescription
                               : mode.description;

            LightWheelSlot slot = CreateSlot(i, total);
            LightModeSO captured = mode;
            slot.Setup(title, description, mode.icon, mode.color, usable,
                       mode == playerLight.CurrentMode,
                       () => OnModeChosen(captured), OnSlotHover, OnSlotHoverEnd);
            _slots.Add(slot);
        }

        // Acción de cabeza (mismo patrón que "Reparar" en el menú de torres: aparece según el estado).
        {
            LightWheelSlot slot = CreateSlot(modes.Count, total);
            if (playerLight.IsHeadAttached)
            {
                slot.Setup(dropHeadLabel,
                           dropHeadDescription,
                           null, headActionColor, !playerLight.IsHeadInTransit, false,
                           OnHeadActionChosen, OnSlotHover, OnSlotHoverEnd);
            }
            else
            {
                bool canPick = playerLight.CanPickUpHead;
                slot.Setup(canPick ? pickUpHeadLabel : headFarLabel,
                           canPick ? pickUpHeadDescription : headFarDescription,
                           null, headActionColor, canPick, false,
                           OnHeadActionChosen, OnSlotHover, OnSlotHoverEnd);
            }
            _slots.Add(slot);
        }
    }

    private LightWheelSlot CreateSlot(int index, int total)
    {
        LightWheelSlot slot = Instantiate(slotPrefab, slotsRoot != null ? slotsRoot : panel);

        float step = 360f / Mathf.Max(1, total);
        float angle = startAngleDegrees + (clockwise ? -1f : 1f) * step * index;
        float rad = angle * Mathf.Deg2Rad;

        // Se fuerza el anclaje al centro: no depende de cómo hayas armado el prefab.
        var rt = (RectTransform)slot.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * radius;
        return slot;
    }

    private void PositionPanel()
    {
        Vector2 pos = new Vector2(Screen.width, Screen.height) * 0.5f;

        if (anchorToPlayerHead && mainCamera != null && playerLight.HeadTransform != null)
        {
            Vector3 sp = mainCamera.WorldToScreenPoint(playerLight.HeadTransform.position + extraOffset);
            if (sp.z > 0f) pos = new Vector2(sp.x, sp.y); // si quedó detrás de la cámara, se queda el centro
        }

        // Que la rueda entera quepa en pantalla.
        float margin = radius + screenMargin;
        if (Screen.width > margin * 2f) pos.x = Mathf.Clamp(pos.x, margin, Screen.width - margin);
        if (Screen.height > margin * 2f) pos.y = Mathf.Clamp(pos.y, margin, Screen.height - margin);

        panel.position = pos;
    }

    // ------------------------------------------------------------------ Elecciones

    private void OnModeChosen(LightModeSO mode)
    {
        Close(); // primero se restaura el tiempo, para que lo que venga después corra normal
        playerLight.SetMode(mode);
    }

    private void OnHeadActionChosen()
    {
        bool wasAttached = playerLight.IsHeadAttached;
        Close();
        if (wasAttached) playerLight.DropHead();
        else playerLight.PickUpHead();
    }

    // ------------------------------------------------------------------ Texto central

    private void OnSlotHover(LightWheelSlot slot)
    {
        if (centerTitle != null) centerTitle.text = slot.Title;
        if (centerDescription != null) centerDescription.text = slot.Description;
    }

    private void OnSlotHoverEnd(LightWheelSlot slot) => ShowDefaultCenterText();

    private void ShowDefaultCenterText()
    {
        LightModeSO current = playerLight != null ? playerLight.CurrentMode : null;
        if (centerTitle != null) centerTitle.text = current != null ? current.displayName : defaultCenterTitle;
        if (centerDescription != null) centerDescription.text = defaultCenterDescription;
    }

    // ------------------------------------------------------------------ Animación (tiempo real)

    private IEnumerator PopIn()
    {
        float t = 0f;
        float duration = Mathf.Max(0.01f, popInDuration);

        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / duration;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
            panel.localScale = Vector3.one * Mathf.Lerp(0.8f, 1f, k);
            if (panelCanvasGroup != null) panelCanvasGroup.alpha = k;
            yield return null;
        }

        panel.localScale = Vector3.one;
        if (panelCanvasGroup != null) panelCanvasGroup.alpha = 1f;
        _popRoutine = null;
    }

    // Vista previa en la Escena: círculo del radio y un punto por botón (tantos como luces + 1 de cabeza).
    private void OnDrawGizmosSelected()
    {
        RectTransform root = slotsRoot != null ? slotsRoot : panel;
        if (root == null) return;

        float scale = root.lossyScale.x;
        Vector3 center = root.position;
        Gizmos.color = new Color(1f, 0.75f, 0.2f, 0.9f);
        GizmoDraw.Circle(center, root.forward, radius * scale);

        int total = (playerLight != null ? playerLight.AllModes.Count : 3) + 1;
        float step = 360f / Mathf.Max(1, total);
        for (int i = 0; i < total; i++)
        {
            float rad = (startAngleDegrees + (clockwise ? -1f : 1f) * step * i) * Mathf.Deg2Rad;
            Vector3 pos = center + (root.right * Mathf.Cos(rad) + root.up * Mathf.Sin(rad)) * radius * scale;
            Gizmos.DrawWireSphere(pos, 18f * scale);
        }
    }
}
