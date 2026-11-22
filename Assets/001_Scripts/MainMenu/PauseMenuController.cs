using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// Menú de pausa. Congela el tiempo (Time.timeScale = 0), libera el cursor y bloquea el input del
/// personaje a través de GameplayInput (el mismo semáforo que usan el inventario, los diálogos y
/// el teclado de código). Los sliders de volumen controlan AudioManager, que es persistente.
///
/// IMPORTANTE (setup): este script tiene que estar en un GameObject que SIEMPRE esté activo
/// (ej: un objeto vacío "PauseMenu" o el Canvas), NUNCA en el panel que se oculta. Si estuviera
/// en el propio panel, al desactivarlo el Update deja de correr y no se podría volver a abrir.
///
/// Reglas de apertura: Escape NO abre la pausa si ya hay algo abierto que bloquea el input
/// (diálogo, rueda de luces, inventario, teclado de código). Así Escape cierra primero el teclado
/// de código y no abre la pausa en el mismo frame.
/// </summary>
public class PauseMenuController : MonoBehaviour
{
    [Header("Panel")]
    [Tooltip("El panel que se muestra al pausar. NO puede ser el mismo objeto (ni un padre) del que tiene este script.")]
    [SerializeField] private GameObject pausePanelRoot;
    [SerializeField] private KeyCode toggleKey = KeyCode.Escape;

    [Header("Botones (todos opcionales)")]
    [SerializeField] private Button resumeButton;
    [Tooltip("Recarga la escena del nivel actual desde cero.")]
    [SerializeField] private Button restartLevelButton;
    [Tooltip("Vuelve a la escena del menú principal (GameManager.LoadMainMenu).")]
    [SerializeField] private Button mainMenuButton;
    [Tooltip("Reinicia la partida completa desde el primer nivel (GameManager.RestartFromLevelOne). Antes se llamaba 'Restart Book Button'.")]
    [FormerlySerializedAs("restartBookButton")]
    [SerializeField] private Button restartGameButton;
    [Tooltip("Salir de verdad de la aplicación.")]
    [SerializeField] private Button quitToDesktopButton;

    [Header("Sliders de volumen (0-1)")]
    [SerializeField] private Slider masterVolumeSlider;
    [SerializeField] private Slider musicVolumeSlider;
    [SerializeField] private Slider sfxVolumeSlider;

    public bool IsPaused { get; private set; }

    private float _timeScaleBeforePause = 1f;
    private bool _blockedLastFrame;

    private void Awake()
    {
        if (pausePanelRoot != null && transform.IsChildOf(pausePanelRoot.transform))
        {
            Debug.LogError("[PauseMenuController] Este script está en el panel de pausa (o dentro de él). " +
                           "Al ocultar el panel el Update deja de correr y no se podrá abrir/cerrar la pausa. " +
                           "Muévelo a un objeto que siempre esté activo (ej: un 'PauseMenu' vacío o el Canvas).", this);
        }

        if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
        if (restartLevelButton != null) restartLevelButton.onClick.AddListener(RestartLevel);
        if (mainMenuButton != null) mainMenuButton.onClick.AddListener(GoToMainMenu);
        if (restartGameButton != null) restartGameButton.onClick.AddListener(RestartGame);
        if (quitToDesktopButton != null) quitToDesktopButton.onClick.AddListener(QuitGame);

        if (pausePanelRoot != null) pausePanelRoot.SetActive(false);
    }

    private void Start()
    {
        // En Start (no en Awake) para que AudioManager ya haya cargado el volumen guardado.
        SetupVolumeSliders();
    }

    private void SetupVolumeSliders()
    {
        var audio = AudioManager.Instance;
        if (audio == null) return;

        SetupSlider(masterVolumeSlider, audio.MasterVolume, audio.SetMasterVolume);
        SetupSlider(musicVolumeSlider, audio.MusicVolume, audio.SetMusicVolume);
        SetupSlider(sfxVolumeSlider, audio.SfxVolume, audio.SetSfxVolume);
    }

    private static void SetupSlider(Slider slider, float initialValue, UnityEngine.Events.UnityAction<float> onChanged)
    {
        if (slider == null) return;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.wholeNumbers = false;
        // SetValueWithoutNotify: refleja el volumen guardado sin disparar onValueChanged.
        slider.SetValueWithoutNotify(initialValue);
        slider.onValueChanged.AddListener(onChanged);
    }

    private void Update()
    {
        if (!Input.GetKeyDown(toggleKey)) return;

        if (IsPaused)
        {
            Resume();
            return;
        }

        // No pausar encima de un diálogo, la rueda, el inventario o el teclado de código.
        // _blockedLastFrame cubre el caso de que ese otro UI se haya cerrado con esta misma
        // tecla en este frame (el orden de los Update no está garantizado).
        if (GameplayInput.IsBlocked || _blockedLastFrame) return;

        Pause();
    }

    private void LateUpdate()
    {
        _blockedLastFrame = GameplayInput.IsBlocked;
    }

    public void TogglePause()
    {
        if (IsPaused) Resume(); else Pause();
    }

    public void Pause()
    {
        if (IsPaused) return;

        if (pausePanelRoot == null)
            Debug.LogWarning("[PauseMenuController] 'Pause Panel Root' está vacío: el juego se pausa pero no se ve ningún menú.", this);

        IsPaused = true;
        _timeScaleBeforePause = Time.timeScale > 0f ? Time.timeScale : 1f;

        GameplayInput.Push();   // el personaje y la cámara dejan de leer input, y el cursor se libera
        Time.timeScale = 0f;

        // La cámara ya libera el cursor sola mientras GameplayInput.IsBlocked, pero lo dejamos
        // explícito por si la cámara tiene 'manageCursor' apagado.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (pausePanelRoot != null) pausePanelRoot.SetActive(true);
    }

    public void Resume()
    {
        if (!IsPaused) return;

        IsPaused = false;
        GameplayInput.Pop();
        Time.timeScale = _timeScaleBeforePause;

        if (pausePanelRoot != null) pausePanelRoot.SetActive(false);
        // El cursor lo vuelve a capturar ShoulderCameraController en su siguiente LateUpdate.
    }

    private void RestartLevel()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        Resume(); // restaura timeScale y cierra el panel antes de cambiar de escena
        SceneManager.LoadScene(sceneName);
    }

    private void RestartGame()
    {
        Resume();
        GameManager.Instance.RestartFromLevelOne();
    }

    private void GoToMainMenu()
    {
        Resume();
        GameManager.Instance.LoadMainMenu();
    }

    private void QuitGame()
    {
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    private void OnDisable()
    {
        // Si este objeto se desactiva con la pausa abierta, no dejar el juego congelado.
        if (IsPaused) Resume();
    }

    private void OnDestroy()
    {
        // Por si la escena se descarga en pausa — nunca dejar timeScale en 0 pegado.
        if (IsPaused)
        {
            IsPaused = false;
            Time.timeScale = _timeScaleBeforePause;
        }
    }
}
