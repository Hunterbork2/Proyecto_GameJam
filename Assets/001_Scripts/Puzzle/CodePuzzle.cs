using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Cerradura con código (caja fuerte, puerta con teclado...). Cuando el jugador se acerca y pulsa la
/// tecla de interacción se abre el teclado (CodeKeypadUI). Si acierta, dispara 'onSolved' — conéctalo
/// en el Inspector a lo que deba pasar (abrir una puerta, activar un Illuminable con ForceActivate()...).
///
/// El código se escribe UNA sola vez aquí. Las pistas (CodeDigitClue) leen sus dígitos de este mismo
/// componente, así que nunca se desincronizan si cambias el código.
/// </summary>
public class CodePuzzle : MonoBehaviour
{
    [Header("Código")]
    [Tooltip("Solo dígitos (0-9). La longitud del código define cuántos dígitos acepta el teclado.")]
    [SerializeField] private string correctCode = "4721";
    [Tooltip("Identificador para EventBus.OnPuzzleSolved (logros, guardado, HUD).")]
    [SerializeField] private string puzzleId = "puzzle_01";

    [Header("Interacción")]
    [Tooltip("Distancia (metros) a la que aparece el aviso y se puede abrir el teclado. Se ve como una esfera cian en la vista de Escena.")]
    [SerializeField, Min(0.1f)] private float interactionRange = 2.5f;
    [SerializeField] private KeyCode interactKey = KeyCode.F;
    [Tooltip("Aviso al acercarse (ej: un Canvas World Space con '[F] Introducir código'). Se activa/desactiva solo.")]
    [SerializeField] private GameObject promptRoot;

    [Header("Gizmos")]
    [SerializeField] private bool alwaysShowGizmos = true;

    [Header("Resultado")]
    [SerializeField] private DialogueSequenceSO dialogueOnSolved;
    public UnityEvent onSolved;
    public UnityEvent onWrongCode;

    [SerializeField] private GameObject keyPad;

    private Transform _player;
    private bool _promptVisible;

    public bool IsSolved { get; private set; }
    public string Code => correctCode;
    public int Length => correctCode.Length;

    private void Awake()
    {
        var playerGo = GameObject.FindGameObjectWithTag("Player");
        if (playerGo != null) _player = playerGo.transform;
        if (promptRoot != null) promptRoot.SetActive(false);
    }

    private void Update()
    {
        if (IsSolved || _player == null) { SetPrompt(false); return; }

        bool canInteract = !GameplayInput.IsBlocked &&
                           Vector3.Distance(transform.position, _player.position) <= interactionRange;
        SetPrompt(canInteract);

        if (canInteract && Input.GetKeyDown(interactKey) && CodeKeypadUI.Instance != null)
            CodeKeypadUI.Instance.Open(this);
    }

    private void SetPrompt(bool visible)
    {
        if (visible == _promptVisible) return;
        _promptVisible = visible;
        if (promptRoot != null) promptRoot.SetActive(visible);
    }

    /// <summary>Dígito 'index' del código (0 = primero). Lo usa CodeDigitClue.</summary>
    public char GetDigit(int index)
    {
        return index >= 0 && index < correctCode.Length ? correctCode[index] : '?';
    }

    /// <summary>Lo llama el teclado. Devuelve true si el código era correcto.</summary>
    public bool TrySubmit(string attempt)
    {
        if (IsSolved) return true;

        if (attempt == correctCode)
        {
            IsSolved = true;
            SetPrompt(false);
            onSolved.Invoke();
            EventBus.RaisePuzzleSolved(puzzleId);

            if (dialogueOnSolved != null && DialogueManager.Instance != null)
                DialogueManager.Instance.StartDialogue(dialogueOnSolved);
            return true;
        }

        onWrongCode.Invoke();
        return false;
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
        Color c = IsSolved ? new Color(0.4f, 1f, 0.4f, alpha) : new Color(0.3f, 0.8f, 1f, alpha);
        GizmoDraw.RangeSphere(transform.position, interactionRange, c);
        GizmoDraw.Label(transform.position + Vector3.up * (interactionRange + 0.2f),
            $"Código: {interactionRange:0.#} m", c);
    }

    public void DestroyKeypad()
    {
         // si estaba abierto, oculta el panel y libera el bloqueo de GameplayInput
        Destroy(keyPad);
    }
}
