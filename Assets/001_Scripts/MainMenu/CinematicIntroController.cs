using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;


// Escena de cinemática: reproduce un MP4 con el VideoPlayer del mismo GameObject y, al terminar,
// pasa a la escena de gameplay.

// FLUJO EN ESTE PROYECTO:  MainMenu  ->  Cinematic  ->  Nivel(es)
//   - En el MainMenuController pon 'Level Scene Name' = el nombre de la escena de la cinemática (no el del nivel).
//   - Aquí, 'Gameplay Scene Name' = el primer nivel.
//   - Build Settings, en este orden: MainMenu, Cinematic, Nivel 1, Nivel 2...
//   - El AudioManager vive en el MainMenu y persiste: este script baja la música del menú mientras suena el video y la restaura
//     al terminar, y el audio del video respeta los sliders de volumen del juego.
//
// SETUP (escena "Cinematic"):
//  1. GameObject con un componente Video Player + este script.
//     - Video Clip: tu MP4 (o Source = URL si es WebGL / streaming).
//     - Render Mode: "Camera Far Plane" (con la Main Camera de la escena), o "Render Texture"
//       mostrada en un RawImage de un Canvas. Aspect Ratio: Fit Inside / Fit Outside.
//     - Audio Output Mode: Direct (PC) o Audio Source (arrastrando un AudioSource).
//     - No hace falta tildar Play On Awake ni Loop: el script los fuerza.
//  2. File > Build Settings: agregá las escenas en el orden del flujo de arriba (la cinemática DESPUÉS del menú y ANTES del nivel).
//  3. 'Gameplay Scene Name' = nombre exacto de tu escena de juego (o dejalo vacío para cargar
//     la siguiente en Build Settings).

// Mientras el video corre, la escena de gameplay se va cargando en segundo plano (queda en
// pausa al 90% sin ejecutar nada) y se activa recién cuando termina el video: sin pantalla
// negra de carga. Es seguro: ningún Awake/Start del gameplay corre antes de tiempo.

public enum VideoVolumeChannel { Master, MasterTimesMusic, MasterTimesSfx }

[RequireComponent(typeof(VideoPlayer))]
public class CinematicIntroController : MonoBehaviour
{
    [Header("Destino")]
    [Tooltip("Nombre exacto de la escena de gameplay (debe estar en Build Settings). Vacío = la siguiente escena en Build Settings.")]
    [SerializeField] private string gameplaySceneName = "Gameplay";
    [Tooltip("Carga la escena de gameplay en segundo plano mientras suena el video, para que el cambio sea instantáneo.")]
    [SerializeField] private bool preloadGameplayScene = true;

    [Header("Saltar cinemática")]
    [SerializeField] private bool allowSkip = true;
    [SerializeField] private KeyCode[] skipKeys = { KeyCode.Escape, KeyCode.Space, KeyCode.Return };
    [SerializeField] private bool skipWithMouseClick = false;

    [Header("Integración con el juego")]
    [Tooltip("Baja la música del AudioManager a 0 mientras suena el video y la restaura al terminar (si no, la música del menú suena encima).")]
    [SerializeField] private bool duckMusicDuringVideo = true;
    [Tooltip("El audio del video usa los volúmenes del juego (los sliders del menú de opciones y de pausa). Sin esto suena siempre al 100 %.")]
    [SerializeField] private bool useGameVolume = true;
    [Tooltip("Qué volumen del juego manda sobre el audio del video.")]
    [SerializeField] private VideoVolumeChannel videoVolumeChannel = VideoVolumeChannel.MasterTimesMusic;
    [Tooltip("Oculta el cursor mientras suena el video (al terminar se restaura; en el nivel lo vuelve a gestionar la cámara).")]
    [SerializeField] private bool hideCursorDuringVideo = true;

    [Header("Transición (opcional)")]
    [Tooltip("CanvasGroup de un panel negro a pantalla completa. Si se asigna, hace fundido a negro antes de cambiar de escena.")]
    [SerializeField] private CanvasGroup fadeOverlay;
    [SerializeField] private float fadeOutDuration = 0.5f;

    private VideoPlayer _player;
    private AsyncOperation _loadOp;
    private bool _finishing;
    private AudioManager _audio;
    private bool _ducked;

    private void Awake()
    {
        Time.timeScale = 1f; // por si se llegó acá desde un menú de pausa
        GameplayInput.Reset(); // y sin ningún menú "abierto" arrastrado de la escena anterior

        // El AudioManager que ya existe (el del menú, persistente). Sin AudioManager.Instance a propósito: si no hubiera uno,
        // Instance crearía un AudioManager vacío y sin fuentes de audio.
        _audio = FindFirstObjectByType<AudioManager>();

        _player = GetComponent<VideoPlayer>();
        _player.playOnAwake = false;
        _player.isLooping = false;        // si loopea, nunca "termina"
        _player.waitForFirstFrame = true; // no mostrar un frame negro antes del primero real

        _player.prepareCompleted += OnPrepared;
        _player.loopPointReached += OnVideoFinished;
        _player.errorReceived += OnVideoError;

        if (fadeOverlay != null) fadeOverlay.alpha = 0f;
    }

    private void Start()
    {
        if (hideCursorDuringVideo)
        {
            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.Locked;
        }

        _player.Prepare(); // empieza a reproducir en OnPrepared
    }

    private void OnDestroy()
    {
        if (hideCursorDuringVideo)
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        if (_player == null) return;
        _player.prepareCompleted -= OnPrepared;
        _player.loopPointReached -= OnVideoFinished;
        _player.errorReceived -= OnVideoError;
    }

    private void Update()
    {
        if (!allowSkip || _finishing) return;

        bool skip = skipWithMouseClick && Input.GetMouseButtonDown(0);
        if (!skip)
        {
            foreach (var key in skipKeys)
            {
                if (Input.GetKeyDown(key)) { skip = true; break; }
            }
        }

        if (skip) Finish();
    }

    private void OnPrepared(VideoPlayer source)
    {
        ApplyGameVolume();

        if (duckMusicDuringVideo && _audio != null)
        {
            _audio.SetMusicDuck(0f);
            _ducked = true;
        }

        _player.Play();

        // Recién ahora (con el video ya corriendo) arrancamos la carga en segundo plano.
        if (preloadGameplayScene) _loadOp = BeginLoad();
    }

    private void OnVideoFinished(VideoPlayer source) => Finish();

    private void OnVideoError(VideoPlayer source, string message)
    {
        // Si el video no se puede reproducir, no dejamos al jugador trabado en una escena vacía.
        Debug.LogError("CinematicIntroController: error de video — " + message + ". Se salta la cinemática.", this);
        Finish();
    }

    private void Finish()
    {
        if (_finishing) return;
        _finishing = true;
        StartCoroutine(FinishRoutine());
    }

    private IEnumerator FinishRoutine()
    {
        if (_player.isPlaying) _player.Pause(); // el último frame se queda en pantalla durante el fundido

        // AudioManager es persistente: si no se restaura aquí, el duck sobreviviría al cambio de escena y el nivel arrancaría sin música.
        if (_ducked && _audio != null)
        {
            _audio.SetMusicDuck(1f);
            _ducked = false;
        }

        if (fadeOverlay != null && fadeOutDuration > 0f)
        {
            for (float t = 0f; t < fadeOutDuration; t += Time.unscaledDeltaTime)
            {
                fadeOverlay.alpha = t / fadeOutDuration;
                yield return null;
            }
            fadeOverlay.alpha = 1f;
        }

        if (_loadOp == null) _loadOp = BeginLoad();
        if (_loadOp != null) _loadOp.allowSceneActivation = true;
    }

    private AsyncOperation BeginLoad()
    {
        AsyncOperation op;

        if (string.IsNullOrEmpty(gameplaySceneName))
        {
            int next = SceneManager.GetActiveScene().buildIndex + 1;
            if (next >= SceneManager.sceneCountInBuildSettings)
            {
                Debug.LogError("CinematicIntroController: no hay una escena después de esta en Build Settings.", this);
                return null;
            }
            op = SceneManager.LoadSceneAsync(next);
        }
        else
        {
            if (!Application.CanStreamedLevelBeLoaded(gameplaySceneName))
            {
                Debug.LogError("CinematicIntroController: la escena '" + gameplaySceneName + "' no existe o no está en Build Settings.", this);
                return null;
            }
            op = SceneManager.LoadSceneAsync(gameplaySceneName);
        }

        if (op != null) op.allowSceneActivation = false; // queda lista al 90%, se activa al terminar el video
        return op;
    }

    // El audio del video no pasa por el AudioManager: se le aplica a mano el volumen del juego.
    private void ApplyGameVolume()
    {
        if (!useGameVolume || _audio == null) return;

        float volume = _audio.MasterVolume;
        if (videoVolumeChannel == VideoVolumeChannel.MasterTimesMusic) volume *= _audio.MusicVolume;
        else if (videoVolumeChannel == VideoVolumeChannel.MasterTimesSfx) volume *= _audio.SfxVolume;

        switch (_player.audioOutputMode)
        {
            case VideoAudioOutputMode.Direct:
                for (ushort track = 0; track < _player.audioTrackCount; track++)
                    _player.SetDirectAudioVolume(track, volume);
                break;

            case VideoAudioOutputMode.AudioSource:
                for (ushort track = 0; track < _player.audioTrackCount; track++)
                {
                    AudioSource source = _player.GetTargetAudioSource(track);
                    if (source != null) source.volume = volume;
                }
                break;
        }
    }
}
