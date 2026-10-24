using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Controla el menú principal: botón Jugar (carga el nivel configurado en el
/// inspector) y botón Opciones (abre un panel con sliders de volumen). Los
/// sliders controlan AudioManager directamente — como es persistente entre
/// escenas (Singleton, ver AudioManager.cs), el volumen que ajustés acá se
/// mantiene durante el resto del juego, no solo en este menú.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    [Header("Nivel a cargar")]
    [Tooltip("Nombre exacto de la escena del primer nivel (tiene que estar agregada en File > Build Settings > Scenes in Build).")]
    [SerializeField] private string levelSceneName;

    [Header("Botones")]
    [SerializeField] private Button playButton;
    [SerializeField] private Button optionsButton;
    [SerializeField] private Button closeOptionsButton;
    [Tooltip("Opcional.")]
    [SerializeField] private Button quitButton;

    [Header("Panel de opciones")]
    [SerializeField] private GameObject optionsPanelRoot;
    [SerializeField] private Slider masterVolumeSlider;
    [SerializeField] private Slider musicVolumeSlider;
    [SerializeField] private Slider sfxVolumeSlider;

    [Header("Música del menú (opcional)")]
    [Tooltip("Si se asigna, se reproduce apenas arranca el menú. Ver AudioManager.PlayMusic — cada nivel debería llamar a lo mismo con su propio tema, si no quieren que la música del menú siga sonando para siempre.")]
    [SerializeField] private AudioClip menuMusicClip;

    private void Awake()
    {
        if (playButton != null) playButton.onClick.AddListener(PlayGame);
        if (optionsButton != null) optionsButton.onClick.AddListener(OpenOptions);
        if (closeOptionsButton != null) closeOptionsButton.onClick.AddListener(CloseOptions);
        if (quitButton != null) quitButton.onClick.AddListener(QuitGame);

        if (optionsPanelRoot != null) optionsPanelRoot.SetActive(false);

        SetupVolumeSliders();

        if (menuMusicClip != null && AudioManager.Instance != null)
            AudioManager.Instance.PlayMusic(menuMusicClip, null);
    }

    private void SetupVolumeSliders()
    {
        if (AudioManager.Instance == null) return;

        // SetValueWithoutNotify: refleja el volumen guardado en PlayerPrefs sin
        // disparar OnValueChanged (que reescribiría el mismo valor sobre sí mismo).
        if (masterVolumeSlider != null)
        {
            masterVolumeSlider.SetValueWithoutNotify(AudioManager.Instance.MasterVolume);
            masterVolumeSlider.onValueChanged.AddListener(AudioManager.Instance.SetMasterVolume);
        }
        if (musicVolumeSlider != null)
        {
            musicVolumeSlider.SetValueWithoutNotify(AudioManager.Instance.MusicVolume);
            musicVolumeSlider.onValueChanged.AddListener(AudioManager.Instance.SetMusicVolume);
        }
        if (sfxVolumeSlider != null)
        {
            sfxVolumeSlider.SetValueWithoutNotify(AudioManager.Instance.SfxVolume);
            sfxVolumeSlider.onValueChanged.AddListener(AudioManager.Instance.SetSfxVolume);
        }
    }

    private void PlayGame()
    {
        if (string.IsNullOrEmpty(levelSceneName))
        {
            Debug.LogWarning("[MainMenuController] No asignaste 'Level Scene Name'.", this);
            return;
        }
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
