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

    [Header("Resalte visual (opcional)")]
    [Tooltip("Camino MÁS SIMPLE: arrastrá el mismo Renderer que ya dibuja el objeto (el que tiene el Mesh Filter + Mesh Renderer actuales, sin duplicar nada). Mientras el jugador esté en rango, este script le sube el color de emisión — no hace falta ningún GameObject ni shader nuevo. REQUISITO: el material de ese objeto necesita tener 'Emission' tildado en su Inspector (Standard/Lit lo traen; si el checkbox está apagado, tildalo una vez ahí — después el color en sí lo maneja este script en runtime).")]
    [SerializeField] private Renderer highlightRenderer;
    [SerializeField] private Color highlightEmissionColor = Color.yellow;

    [Tooltip("Alternativa opcional, más vistosa (una silueta/contorno real en vez de que el objeto brille): un GameObject aparte ya armado con Shaders/Outline.shader, que se activa/desactiva. Necesita duplicar el mesh — no hace falta usar esto si con la emisión de arriba te alcanza.")]
    [SerializeField] private GameObject highlightRoot;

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

        bool inRange = Vector3.Distance(transform.position, _playerRef.position) <= interactionRange
                       && (requiredIllumination == null || requiredIllumination.IsActivated)
                       && !GameplayInput.IsBlocked;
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

    private void SetHighlightActive(bool active)
    {
        if (highlightRoot != null) highlightRoot.SetActive(active);

        if (highlightRenderer != null)
        {
            if (_highlightMpb == null) _highlightMpb = new MaterialPropertyBlock();
            highlightRenderer.GetPropertyBlock(_highlightMpb);
            _highlightMpb.SetColor("_EmissionColor", active ? highlightEmissionColor : Color.black);
            highlightRenderer.SetPropertyBlock(_highlightMpb);
        }
    }

    private void Collect()
    {
        if (!_isPromptVisible) return; // por si el botón queda "clickeable" un frame después de salir de rango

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

        if (collected)
        {
            gameObject.SetActive(false);
            InventoryManager.Instance.AddItem(item, amount);
        }
        else
        {
            gameObject.SetActive(true);
            InventoryManager.Instance.RemoveItem(item, amount);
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
        // Gris si exige estar iluminado y aún no lo está (en Play); cian en cualquier otro caso.
        bool waitingForLight = Application.isPlaying && requiredIllumination != null && !requiredIllumination.IsActivated;
        Color c = waitingForLight ? new Color(0.6f, 0.6f, 0.6f, alpha) : new Color(0.3f, 0.8f, 1f, alpha);
        GizmoDraw.RangeSphere(transform.position, interactionRange, c);
        GizmoDraw.Label(transform.position + Vector3.up * (interactionRange + 0.2f),
            $"Recoger: {interactionRange:0.#} m", c);
    }
}
