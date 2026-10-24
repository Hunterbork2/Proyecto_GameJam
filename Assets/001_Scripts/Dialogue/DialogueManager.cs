using UnityEngine;

/// <summary>
/// Orquesta la reproducción de diálogos: recibe una DialogueSequenceSO desde un
/// trigger (DialogueTriggerZone o WorldItemPickup), se la pasa a la UI, y avanza
/// línea por línea cuando DialogueUIController llama a Advance() (botón o tecla).
///
/// No sabe nada de CÓMO se ve el diálogo en pantalla — de eso se encarga
/// DialogueUIController, al que solo le pasa datos. Mismo patrón que el resto
/// de los managers del proyecto (SceneSingleton, se reinicia solo por nivel).
/// </summary>
public class DialogueManager : SceneSingleton<DialogueManager>
{
    [Header("Referencias")]
    [Tooltip("Se autocompleta buscando el tag 'Player' si lo dejás vacío (mismo patrón que el resto de managers).")]
    [SerializeField] private PlayerController playerController;

    private DialogueSequenceSO _current;
    private int _lineIndex;
    private bool _restoredTimeScaleAtStart;
    private float _timeScaleBeforeDialogue;

    /// <summary>True mientras hay una conversación activa en pantalla.</summary>
    public bool IsPlaying { get; private set; }

    protected override void Awake()
    {
        base.Awake();
        if (playerController == null)
        {
            var playerGo = GameObject.FindGameObjectWithTag("Player");
            if (playerGo != null) playerController = playerGo.GetComponent<PlayerController>();
        }
    }

    /// <summary>
    /// Llamalo desde un DialogueTriggerZone, un WorldItemPickup, o cualquier otro
    /// disparador que quieras agregar más adelante (ej: un botón de interacción con NPC).
    /// Si ya hay un diálogo corriendo, ignora el pedido (no se superponen conversaciones).
    /// </summary>
    public void StartDialogue(DialogueSequenceSO sequence)
    {
        if (sequence == null || sequence.lines == null || sequence.lines.Count == 0) return;
        if (IsPlaying) return;

        _current = sequence;
        _lineIndex = 0;
        IsPlaying = true;

        if (playerController != null) playerController.enabled = false;
        GameplayInput.Push();

        _restoredTimeScaleAtStart = sequence.pauseGameplay;
        if (_restoredTimeScaleAtStart)
        {
            _timeScaleBeforeDialogue = Time.timeScale;
            Time.timeScale = 0f;
        }

        EventBus.RaiseDialogueStarted(sequence);
        ShowCurrentLine();
    }

    /// <summary>Llamado desde DialogueUIController al presionar el botón/tecla de avanzar.</summary>
    public void Advance()
    {
        if (!IsPlaying) return;

        _lineIndex++;
        if (_lineIndex >= _current.lines.Count)
        {
            EndDialogue();
            return;
        }

        ShowCurrentLine();
    }

    private void ShowCurrentLine()
    {
        var ui = DialogueUIController.Instance;
        if (ui == null)
        {
            Debug.LogWarning("DialogueManager: no hay un DialogueUIController en la escena — no se puede mostrar el diálogo. Abortando.", this);
            EndDialogue();
            return;
        }

        ui.DisplayLine(_current.lines[_lineIndex]);
    }

    private void EndDialogue()
    {
        IsPlaying = false;

        if (playerController != null) playerController.enabled = true;
        GameplayInput.Pop();
        if (_restoredTimeScaleAtStart) Time.timeScale = _timeScaleBeforeDialogue;

        DialogueUIController.Instance?.HidePanel();

        var finished = _current;
        _current = null;
        EventBus.RaiseDialogueEnded(finished);
    }
}
