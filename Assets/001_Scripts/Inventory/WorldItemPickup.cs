using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Colócalo en un GameObject del mundo para que el jugador pueda recogerlo.
///
/// A diferencia de antes, YA NO se recoge automáticamente al tocarlo (no usa
/// OnTriggerEnter). Ahora funciona por PROXIMIDAD: cuando el jugador entra en
/// 'Interaction Range', se prende un prompt de UI (botón "Tomar") y opcionalmente
/// un contorno/resalte visual; recién ahí se recoge, apretando el botón o la
/// tecla 'Interact Key'. El Collider físico ya no es necesario para la recogida
/// en sí (podés sacarlo, o dejarlo si lo usás para otra cosa).
///
/// Sigue sin destruirse al recogerse — se desactiva (SetActive(false)), para que
/// CheckpointManager pueda "rebobinarlo" si el jugador vuelve a un checkpoint
/// anterior a haberlo tomado.
/// </summary>
public class WorldItemPickup : MonoBehaviour
{
    /// <summary>Todos los pickups de la escena, activos o no. CheckpointManager los recorre para sacar/aplicar snapshots.</summary>
    public static readonly List<WorldItemPickup> All = new List<WorldItemPickup>();

    [SerializeField] private ItemSO item;
    [SerializeField] private int amount = 1;
    [SerializeField] private GameObject pickupVfx;

    [Header("Diálogo (opcional)")]
    [Tooltip("Si se asigna, dispara esta conversación apenas se recoge el item (ej: el jugador comenta encontrar una nota o llave importante). Dejalo vacío para un pickup silencioso, como antes.")]
    [SerializeField] private DialogueSequenceSO dialogueOnPickup;

    [Header("Requiere luz (opcional)")]
    [Tooltip("Si se asigna, el item SOLO se puede recoger mientras este Illuminable esté activado (ej: una llave que solo se ve/alcanza bajo la luz UV). Pon el Illuminable en este mismo objeto o en otro. Vacío = se recoge siempre que estés en rango.")]
    [SerializeField] private Illuminable requiredIllumination;

    [Header("Interacción (recoger con botón)")]
    [Tooltip("Distancia (en unidades de mundo) a la que aparece el prompt de recogida. Se ve como una esfera cian en la vista de Escena.")]
    [SerializeField, Min(0.1f)] private float interactionRange = 2.5f;
    [Tooltip("Dibuja siempre el rango (no solo al seleccionar).")]
    [SerializeField] private bool alwaysShowGizmos = true;
    [Tooltip("Raíz del prompt de UI (ej: un Canvas World Space con el botón 'Tomar' y su texto). Se activa/desactiva solo según la distancia al jugador. Ver instrucciones de setup.")]
    [SerializeField] private GameObject promptRoot;
    [Tooltip("El botón 'Tomar' en sí, dentro del prompt. Opcional — dejalo vacío si solo querés que se recoja con la tecla.")]
    [SerializeField] private Button pickupButton;
    [Tooltip("Tecla alternativa al botón, utilizable mientras el prompt está visible.")]
    [SerializeField] private KeyCode interactKey = KeyCode.F;

    [Header("Resalte de proximidad (opcional)")]
    [Tooltip("El Renderer del propio objeto. Su color de EMISIÓN sube gradualmente al acercarte: empieza a brillar a 'Highlight Range' y llega al máximo dentro de 'Interaction Range'. REQUISITO: el material necesita 'Emission' tildado una vez en su Inspector; el color lo maneja este script.")]
    [SerializeField] private Renderer highlightRenderer;
    [SerializeField, ColorUsage(false, true)] private Color highlightEmissionColor = Color.yellow;
    [Tooltip("A qué distancia (metros) EMPIEZA a notarse el brillo. Debe ser mayor que Interaction Range; se ve como una esfera magenta en la vista de Escena.")]
    [SerializeField, Min(0.1f)] private float highlightRange = 6f;
    [Tooltip("Multiplicador de la emisión al máximo.")]
    [SerializeField, Min(0f)] private float highlightMaxIntensity = 1.5f;
    [Tooltip("Qué tan rápido sube/baja el brillo al acercarte o alejarte.")]
    [SerializeField, Min(0.1f)] private float highlightSmoothing = 6f;
    [Tooltip("Pulso del brillo cuando ya puedes recogerlo (0 = sin pulso).")]
    [SerializeField, Range(0f, 1f)] private float pulseAmount = 0.25f;
    [SerializeField, Min(0.1f)] private float pulseSpeed = 3f;

    [Tooltip("Alternativa más vistosa (una silueta/contorno real): un GameObject aparte ya armado con Shaders/Outline_URP.shader, que se activa al estar en rango de interacción. Necesita duplicar el mesh; no hace falta si te alcanza con la emisión de arriba.")]
    [SerializeField] private GameObject highlightRoot;

    private float _glow; // 0..1 suavizado

    private MaterialPropertyBlock _highlightMpb;

    private Transform _playerRef;
    private PlayerController _playerController;
    private bool _isPromptVisible;

    private void Awake()
    {
        All.Add(this);

        var playerGo = GameObject.FindGameObjectWithTag("Player");
        if (playerGo != null)
        {
            _playerRef = playerGo.transform;
            _playerController = playerGo.GetComponent<PlayerController>();
        }

        if (promptRoot != null) promptRoot.SetActive(false);
        SetHighlightActive(false);
        if (pickupButton != null) pickupButton.onClick.AddListener(Collect);
    }

    private void OnDestroy()
    {
        All.Remove(this);
    }

    private void Update()
    {
        if (_playerRef == null) return;

        float dist = Vector3.Distance(transform.position, _playerRef.position);
        bool available = requiredIllumination == null || requiredIllumination.IsActivated;

        UpdateGlow(dist, available);

        bool inRange = dist <= interactionRange && available && !GameplayInput.IsBlocked;
        if (inRange != _isPromptVisible)
        {
            _isPromptVisible = inRange;
            if (promptRoot != null) promptRoot.SetActive(inRange);
            SetHighlightActive(inRange);
        }

        if (!_isPromptVisible) return;

        if (Input.GetKeyDown(interactKey))
        {
            Collect();
        }
    }

    /// <summary>Contorno opcional (highlightRoot). El brillo de emisión lo maneja UpdateGlow, de forma gradual.</summary>
    private void SetHighlightActive(bool active)
    {
        if (highlightRoot != null) highlightRoot.SetActive(active);
        if (!active && highlightRoot == null && _glow <= 0f) ApplyGlow(0f);
    }

    // Brillo gradual: 0 más allá de highlightRange, 1 dentro de interactionRange, suave entre los dos.
    private void UpdateGlow(float dist, bool available)
    {
        if (highlightRenderer == null) return;

        float goal = 0f;
        if (available)
        {
            float t = 1f - Mathf.InverseLerp(interactionRange, Mathf.Max(highlightRange, interactionRange + 0.01f), dist);
            goal = Mathf.SmoothStep(0f, 1f, t);
        }

        _glow = Mathf.Lerp(_glow, goal, 1f - Mathf.Exp(-highlightSmoothing * Time.unscaledDeltaTime));
        if (_glow < 0.002f && goal == 0f) _glow = 0f;

        float pulse = 1f;
        if (pulseAmount > 0f && dist <= interactionRange)
            pulse = 1f - pulseAmount + pulseAmount * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed));

        ApplyGlow(_glow * pulse);
    }

    private void ApplyGlow(float amount)
    {
        if (highlightRenderer == null) return;
        if (_highlightMpb == null) _highlightMpb = new MaterialPropertyBlock();

        highlightRenderer.GetPropertyBlock(_highlightMpb);
        _highlightMpb.SetColor("_EmissionColor", highlightEmissionColor * (highlightMaxIntensity * amount));
        highlightRenderer.SetPropertyBlock(_highlightMpb);
    }

    private void Collect()
    {
        if (!_isPromptVisible) return; // por si el botón queda "clickeable" un frame después de salir de rango

        if (item != null && item.IsInstantRecharge)
        {
            // Recarga inmediata: NO entra al inventario. Si ya está todo lleno y el item lo pide, se deja donde está.
            GameObject playerObj = _playerRef != null ? _playerRef.gameObject : null;
            var charge = playerObj != null ? playerObj.GetComponentInChildren<FocusCharge>() : null;

            if (charge != null && charge.IsFull && item.blockPickupWhenFull)
            {
                if (UIManager.Instance != null) UIManager.Instance.ShowMessage(item.alreadyFullMessage);
                return;
            }
        }

        // AddItem aplica la recarga si el item es de recogida inmediata (y no lo guarda); si no, lo mete al inventario.
        InventoryManager.Instance.AddItem(item, amount);

        if (pickupVfx != null)
            Instantiate(pickupVfx, transform.position, Quaternion.identity);

        if (dialogueOnPickup != null && DialogueManager.Instance != null)
            DialogueManager.Instance.StartDialogue(dialogueOnPickup);

        _playerController?.PlayPickUpAnimation();

        _isPromptVisible = false;
        if (promptRoot != null) promptRoot.SetActive(false);
        SetHighlightActive(false);

        gameObject.SetActive(false);
    }

    /// <summary>
    /// Fuerza el estado de recogido/no-recogido de ESTE pickup puntual, usado por
    /// CheckpointManager.RestoreCheckpoint() al rebobinar a un checkpoint anterior.
    /// No dispara diálogo ni cuenta para la secuencia de sombra — eso solo pasa por
    /// una recogida real del jugador (Collect()). Esto únicamente sincroniza el
    /// mundo y el inventario con lo que dice el snapshot del checkpoint.
    /// </summary>
    public void SetCollectedState(bool collected)
    {
        bool isCurrentlyCollected = !gameObject.activeSelf;
        if (collected == isCurrentlyCollected) return; // ya está en el estado pedido

        bool inInventory = item == null || !item.IsInstantRecharge; // los de recarga inmediata nunca estuvieron en el inventario

        if (collected)
        {
            gameObject.SetActive(false);
            if (inInventory) InventoryManager.Instance.AddItem(item, amount);
        }
        else
        {
            gameObject.SetActive(true);
            if (inInventory) InventoryManager.Instance.RemoveItem(item, amount);
        }
    }

    private void OnDrawGizmos()
    {
        if (alwaysShowGizmos) DrawRange(0.5f);
    }

    private void OnDrawGizmosSelected()
    {
        DrawRange(1f);
    }

    private void DrawRange(float alpha)
    {
        if (highlightRenderer != null || highlightRoot != null)
        {
            Color glowCol = new Color(1f, 0.3f, 0.9f, alpha * 0.8f);
            Gizmos.color = glowCol;
            Gizmos.DrawWireSphere(transform.position, Mathf.Max(highlightRange, interactionRange));
            GizmoDraw.Label(transform.position + Vector3.up * (Mathf.Max(highlightRange, interactionRange) + 0.2f),
                $"Empieza a brillar: {highlightRange:0.#} m", glowCol);
        }

        // Gris si exige estar iluminado y aún no lo está (en Play); cian en cualquier otro caso.
        bool waitingForLight = Application.isPlaying && requiredIllumination != null && !requiredIllumination.IsActivated;
        Color c = waitingForLight ? new Color(0.6f, 0.6f, 0.6f, alpha) : new Color(0.3f, 0.8f, 1f, alpha);
        GizmoDraw.RangeSphere(transform.position, interactionRange, c);
        GizmoDraw.Label(transform.position + Vector3.up * (interactionRange + 0.2f),
            $"Recoger: {interactionRange:0.#} m", c);
    }
}
