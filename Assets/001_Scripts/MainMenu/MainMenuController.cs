using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Controla el menú principal: botón Jugar (carga el nivel configurado en el inspector), botón
/// Opciones (panel con sliders de volumen) y Salir. Los sliders controlan AudioManager, que es
/// persistente entre escenas (Singleton, ver AudioManager.cs): el volumen que ajustes acá se
/// mantiene durante el resto del juego.
///
/// SETUP: la escena del menú necesita (1) un EventSystem, (2) un AudioManager con sus AudioSources
/// asignados — es el que sobrevive a los cambios de escena —, y (3) la escena de destino agregada
/// en File > Build Settings > Scenes in Build.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    [Header("Nivel a cargar")]
    [Tooltip("Nombre exacto de la escena a cargar al presionar Jugar (la cinemática o el primer nivel). Tiene que estar en Build Settings. Si lo dejas vacío, carga la siguiente escena de Build Settings.")]
    [SerializeField] private string levelSceneName;

    [Header("Botones")]
    [SerializeField] private Button playButton;
    [SerializeField] private Button optionsButton;
    [SerializeField] private Button closeOptionsButton;
    [Tooltip("Opcional.")]
    [SerializeField] private Button quitButton;

    [Header("Panel de opciones")]
    [Tooltip("El panel de opciones. Este script NO debe estar dentro de este panel.")]
    [SerializeField] private GameObject optionsPanelRoot;
    [SerializeField] private Slider masterVolumeSlider;
    [SerializeField] private Slider musicVolumeSlider;
    [SerializeField] private Slider sfxVolumeSlider;

    [Header("Música del menú (opcional)")]
    [Tooltip("Si se asigna, se reproduce apenas arranca el menú. Ver AudioManager.PlayMusic — cada nivel debería llamar a lo mismo con su propio tema, si no la música del menú sigue sonando para siempre.")]
    [SerializeField] private AudioClip menuMusicClip;

    private bool _loading;

    private void Awake()
    {
        // Llegamos acá desde la pausa o desde un nivel: tiempo normal, input sin bloqueos y
        // cursor libre. Sin esto los botones pueden no responder (cursor capturado / tiempo en 0).
        Time.timeScale = 1f;
        GameplayInput.Reset();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (playButton != null) playButton.onClick.AddListener(PlayGame);
        if (optionsButton != null) optionsButton.onClick.AddListener(OpenOptions);
        if (closeOptionsButton != null) closeOptionsButton.onClick.AddListener(CloseOptions);
        if (quitButton != null) quitButton.onClick.AddListener(QuitGame);

        if (optionsPanelRoot != null) optionsPanelRoot.SetActive(false);
    }

    private void Start()
    {
        // El audio se configura en Start y NO en Awake: si AudioManager.Instance se toca antes de
        // que el propio AudioManager corra su Awake, los sliders mostrarían el valor por defecto
        // en vez del guardado en PlayerPrefs, y el AudioManager podría no marcarse como persistente.
        SetupAudio();
    }

    private void Update()
    {
        if (optionsPanelRoot != null && optionsPanelRoot.activeSelf && Input.GetKeyDown(KeyCode.Escape))
            CloseOptions();
    }

    private void SetupAudio()
    {
        if (FindFirstObjectByType<AudioManager>() == null)
        {
            Debug.LogWarning("[MainMenuController] No hay un AudioManager en la escena del menú. " +
                             "Agrégalo aquí (con sus AudioSources asignados): es el que persiste a los niveles. " +
                             "Sin él no hay música y el volumen no se conserva.", this);
        }

        var audio = AudioManager.Instance;
        if (audio == null) return;

        SetupSlider(masterVolumeSlider, audio.MasterVolume, audio.SetMasterVolume);
        SetupSlider(musicVolumeSlider, audio.MusicVolume, audio.SetMusicVolume);
        SetupSlider(sfxVolumeSlider, audio.SfxVolume, audio.SetSfxVolume);

        if (menuMusicClip != null) audio.PlayMusic(menuMusicClip, null);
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

    private void PlayGame()
    {
        if (_loading) return; // evita doble clic / doble carga

        if (string.IsNullOrEmpty(levelSceneName))
        {
            int next = SceneManager.GetActiveScene().buildIndex + 1;
            if (next >= SceneManager.sceneCountInBuildSettings)
            {
                Debug.LogError("[MainMenuController] 'Level Scene Name' está vacío y no hay una escena después del menú en Build Settings.", this);
                return;
            }
            _loading = true;
            SceneManager.LoadScene(next);
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(levelSceneName))
        {
            Debug.LogError($"[MainMenuController] La escena '{levelSceneName}' no existe o no está en File > Build Settings > Scenes in Build. " +
                           "Revisa que el nombre esté escrito exactamente igual (mayúsculas incluidas).", this);
            return;
        }

        _loading = true;
        SceneManager.LoadScene(levelSceneName);
    }

    private void OpenOptions()
    {
        if (optionsPanelRoot != null) optionsPanelRoot.SetActive(true);
    }

    private void CloseOptions()
    {
        if (optionsPanelRoot != null) optionsPanelRoot.SetActive(false);
    }

    private void QuitGame()
    {
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }
}
