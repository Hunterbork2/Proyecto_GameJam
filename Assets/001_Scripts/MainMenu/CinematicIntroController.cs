using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

/// <summary>
/// Escena de cinemática: reproduce un MP4 con el VideoPlayer del mismo GameObject y, al terminar,
/// pasa a la escena de gameplay.
///
/// SETUP (escena "Cinematic"):
///  1. GameObject con un componente Video Player + este script.
///     - Video Clip: tu MP4 (o Source = URL si es WebGL / streaming).
///     - Render Mode: "Camera Far Plane" (con la Main Camera de la escena), o "Render Texture"
///       mostrada en un RawImage de un Canvas. Aspect Ratio: Fit Inside / Fit Outside.
///     - Audio Output Mode: Direct (PC) o Audio Source (arrastrando un AudioSource).
///     - No hace falta tildar Play On Awake ni Loop: el script los fuerza.
///  2. File > Build Settings: agregá las DOS escenas, la cinemática ANTES (índice 0).
///  3. 'Gameplay Scene Name' = nombre exacto de tu escena de juego (o dejalo vacío para cargar
///     la siguiente en Build Settings).
///
/// Mientras el video corre, la escena de gameplay se va cargando en segundo plano (queda en
/// pausa al 90% sin ejecutar nada) y se activa recién cuando termina el video: sin pantalla
/// negra de carga. Es seguro: ningún Awake/Start del gameplay corre antes de tiempo.
/// </summary>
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

    [Header("Transición (opcional)")]
    [Tooltip("CanvasGroup de un panel negro a pantalla completa. Si se asigna, hace fundido a negro antes de cambiar de escena.")]
    [SerializeField] private CanvasGroup fadeOverlay;
    [SerializeField] private float fadeOutDuration = 0.5f;

    private VideoPlayer _player;
    private AsyncOperation _loadOp;
    private bool _finishing;

    private void Awake()
    {
        Time.timeScale = 1f; // por si se llegó acá desde un menú de pausa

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
        _player.Prepare(); // empieza a reproducir en OnPrepared
    }

    private void OnDestroy()
    {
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
}
