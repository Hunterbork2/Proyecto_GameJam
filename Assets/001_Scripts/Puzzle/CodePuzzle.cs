using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

//Qué escena cargar cuando se acierta el código
public enum SolvedSceneAction
{
    //No cambia de escena (por defecto): solo se disparan los eventos de siempre
    None,
    //Carga la escena cuyo nombre escribas en 'Scene Name' (debe estar en Build Settings)
    LoadSceneByName,
    //Carga la SIGUIENTE escena de Build Settings respecto a la actual (si no hay más, vuelve al menú principal)
    LoadNextScene,
}


// Cerradura con código (caja fuerte, puerta con teclado...). Cuando el jugador se acerca y pulsa la
// tecla de interacción se abre el teclado (CodeKeypadUI). Si acierta, dispara 'onSolved' — conéctalo
// en el Inspector a lo que deba pasar (abrir una puerta, activar un Illuminable con ForceActivate()...).

// El código se escribe UNA sola vez aquí. Las pistas (CodeDigitClue) leen sus dígitos de este mismo
// componente, así que nunca se desincronizan si cambias el código.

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

    [Header("Cambio de escena al acertar")]
    [Tooltip("None: no cambia de escena. LoadSceneByName: carga la escena de 'Scene Name'. LoadNextScene: la siguiente en Build Settings. Ocurre DESPUÉS de los eventos de 'On Solved'.")]
    [SerializeField] private SolvedSceneAction sceneAction = SolvedSceneAction.None;
    [Tooltip("Nombre EXACTO de la escena (debe estar agregada en File > Build Settings > Scenes In Build). Solo con LoadSceneByName.")]
    [SerializeField] private string sceneName;
    [Tooltip("Segundos de espera antes de cambiar de escena (para que se vea el 'Código correcto', un sonido o una animación). Cuenta en tiempo real.")]
    [SerializeField, Min(0f)] private float sceneDelaySeconds = 1.5f;
    [Tooltip("Si hay 'Dialogue On Solved', espera a que termine antes de empezar la cuenta atrás, para no cortar la frase del investigador.")]
    [SerializeField] private bool waitForDialogueToEnd = true;
    [Tooltip("Antes de cambiar, marca el nivel como COMPLETADO (LevelManager.CompleteLevel: panel de nivel completado, música fuera y sonido de fin de nivel). Útil si este código es la salida del nivel.")]
    [SerializeField] private bool markLevelCompleted = false;

    [Header("Gizmos")]
    [SerializeField] private bool alwaysShowGizmos = true;

    [Header("Resultado")]
    [SerializeField] private DialogueSequenceSO dialogueOnSolved;
    public UnityEvent onSolved;
    public UnityEvent onWrongCode;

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

        // Aviso temprano: mejor enterarse al iniciar que cuando el jugador ya resolvió el puzzle y no pasa nada.
        if (sceneAction == SolvedSceneAction.LoadSceneByName)
        {
            if (string.IsNullOrEmpty(sceneName))
                Debug.LogWarning("[CodePuzzle] 'Scene Action' es LoadSceneByName pero 'Scene Name' está vacío.", this);
            else if (!Application.CanStreamedLevelBeLoaded(sceneName))
                Debug.LogWarning($"[CodePuzzle] La escena '{sceneName}' no existe o no está en Build Settings: no se podrá cambiar de escena al acertar.", this);
        }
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

    private void BeginSceneChange()
    {
        if (sceneAction == SolvedSceneAction.None) return;

        if (sceneAction == SolvedSceneAction.LoadSceneByName &&
            (string.IsNullOrEmpty(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName)))
        {
            Debug.LogError($"[CodePuzzle] No se puede cargar la escena '{sceneName}' (vacía o fuera de Build Settings). El jugador se queda en esta escena.", this);
            return;
        }

        if (markLevelCompleted && LevelManager.Instance != null) LevelManager.Instance.CompleteLevel();

        // La espera corre en el GameManager (persistente) y NO en este objeto: si 'On Solved' desactiva o destruye este objeto
        // (la caja fuerte que se abre, la puerta que desaparece...), una corrutina propia se cortaría y la escena nunca cambiaría.
        bool waitDialogue = waitForDialogueToEnd && dialogueOnSolved != null;
        GameManager.Instance.StartCoroutine(SceneChangeRoutine(sceneAction, sceneName, sceneDelaySeconds, waitDialogue));
    }

    private static IEnumerator SceneChangeRoutine(SolvedSceneAction action, string targetScene, float delay, bool waitDialogue)
    {
        yield return null; // un frame, para que el diálogo (si lo hay) ya haya arrancado

        if (waitDialogue)
        {
            while (DialogueManager.Instance != null && DialogueManager.Instance.IsPlaying) yield return null;
        }

        if (delay > 0f) yield return new WaitForSecondsRealtime(delay);

        Time.timeScale = 1f; // por si un diálogo con pausa dejó el tiempo detenido

        if (action == SolvedSceneAction.LoadNextScene) GameManager.Instance.LoadNextLevel();
        else SceneManager.LoadScene(targetScene);
    }

    //Dígito 'index' del código (0 = primero). Lo usa CodeDigitClue
    public char GetDigit(int index)
    {
        return index >= 0 && index < correctCode.Length ? correctCode[index] : '?';
    }

    //Lo llama el teclado. Devuelve true si el código era correcto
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

            BeginSceneChange();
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
}
