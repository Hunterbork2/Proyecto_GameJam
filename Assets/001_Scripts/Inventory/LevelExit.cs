using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

/// <summary>
/// Punto de salida del nivel. El jugador debe tener todas las KeyItemSO
/// requeridas en su inventario para poder completar el nivel al entrar en contacto.
/// Al completarse, opcionalmente reproduce un videoclip (ver 'Video' más abajo) y
/// después carga la siguiente escena. La zona de salida es el Collider (isTrigger) de este
/// objeto: ajusta su tamaño en el propio Collider (se dibuja en azul en la vista de Escena).
/// </summary>
public class LevelExit : MonoBehaviour
{
    [Header("Gizmos")]
    [SerializeField] private bool alwaysShowGizmos = true;
    [SerializeField] private Color gizmoColor = new Color(0.3f, 0.6f, 1f, 1f);

    [Header("Requisitos")]
    [Tooltip("Llaves necesarias para poder salir. Si está vacío, no requiere ninguna.")]
    [SerializeField] private List<KeyItemSO> requiredKeys = new List<KeyItemSO>();

    [Tooltip("Si está marcado, las llaves se consumen (se quitan del inventario) al completar el nivel.")]
    [SerializeField] private bool consumeKeysOnExit = false;

    [Header("Siguiente escena")]
    [Tooltip("Nombre exacto de la escena a cargar (debe estar agregada en Build Settings). " +
             "Si lo dejas vacío, usa GameManager.LoadNextLevel() (avanza por índice automáticamente).")]
    [SerializeField] private string nextSceneName;
    [Tooltip("Segundos de espera antes de cargar la siguiente escena, SI NO hay un video asignado abajo (para dar tiempo a mostrar el panel de 'Nivel Completado'). Si hay un video, se ignora este valor y se espera a que termine el video en su lugar.")]
    [SerializeField] private float loadDelay = 2f;

    [Header("Video (opcional)")]
    [Tooltip("Si se asigna, se reproduce este clip al completar el nivel (ANTES de cargar la siguiente escena) en vez de la espera simple de 'Load Delay'. Necesita 'Video Player' y 'Video Panel Root' configurados abajo — ver instrucciones de setup.")]
    [SerializeField] private VideoClip exitVideoClip;
    [Tooltip("El VideoPlayer que va a reproducir el clip (Render Mode = Render Texture, ver setup).")]
    [SerializeField] private VideoPlayer videoPlayer;
    [Tooltip("El panel de UI (con un RawImage mostrando la Render Texture del Video Player) que se activa mientras dura el video.")]
    [SerializeField] private GameObject videoPanelRoot;
    [Tooltip("Si está tildado, congela el juego (Time.timeScale = 0) mientras dura el video, igual que en los diálogos — el video en sí sigue reproduciéndose en tiempo real, no depende de Time.timeScale.")]
    [SerializeField] private bool pauseGameplayDuringVideo = true;
    [Tooltip("Segundos que tarda en bajar/subir la música al empezar/terminar el video")]
    [SerializeField] private float musicDuckFadeDuration = 0.3f;

    [Header("Feedback")]
    [SerializeField] private GameObject lockedFeedbackVfx; // ej: puerta que "tiembla" o SFX de rechazo

    private bool _isCompleting; // evita disparar dos veces si el trigger se re-activa

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        if (_isCompleting) return;

        if (HasAllRequiredKeys())
        {
            if (consumeKeysOnExit)
            {
                foreach (var key in requiredKeys)
                    InventoryManager.Instance.RemoveItem(key, 1);
            }

            _isCompleting = true;
            LevelManager.Instance.CompleteLevel();
            StartCoroutine(FinishLevelSequence());
        }
        else
        {
            if (lockedFeedbackVfx != null)
                Instantiate(lockedFeedbackVfx, transform.position, Quaternion.identity);

            // Aquí podrías disparar un SFX de "puerta bloqueada" vía AudioManager,
            // o un texto de UI tipo "Necesitas la llave roja".
        }
    }

    private bool HasAllRequiredKeys()
    {
        foreach (var key in requiredKeys)
        {
            if (key == null) continue;
            if (!InventoryManager.Instance.HasItem(key, 1)) return false;
        }
        return true;
    }

    private IEnumerator FinishLevelSequence()
    {
        if (exitVideoClip != null && videoPlayer != null)
        {
            yield return PlayExitVideo();
        }
        else
        {
            yield return new WaitForSeconds(loadDelay);
        }

        LoadNextScene();
    }

    private IEnumerator PlayExitVideo()
    {
        videoPlayer.clip = exitVideoClip;

        // Mismo patrón que DialogueManager: desactivar input y (opcionalmente)
        // congelar el tiempo mientras dura el video.
        PlayerController playerController = null;
        var playerGo = GameObject.FindGameObjectWithTag("Player");
        if (playerGo != null) playerController = playerGo.GetComponent<PlayerController>();
        if (playerController != null) playerController.enabled = false;

        float previousTimeScale = Time.timeScale;
        if (pauseGameplayDuringVideo) Time.timeScale = 0f;

        if (videoPanelRoot != null) videoPanelRoot.SetActive(true);

        // Baja la música mientras dura el video (no toca la preferencia guardada del
        // jugador, ver AudioManager.SetMusicDuck) — se restaura automático al terminar,
        // incluso si el video se corta antes de tiempo por cualquier motivo raro.
        if (AudioManager.Instance != null) AudioManager.Instance.SetMusicDuck(0f, musicDuckFadeDuration);

        videoPlayer.Prepare();
        // 'yield return null' espera un frame renderizado real, no depende de
        // Time.deltaTime — sigue avanzando aunque el juego esté "congelado" arriba.
        while (!videoPlayer.isPrepared) yield return null;

        videoPlayer.Play();
        while (videoPlayer.isPlaying) yield return null;

        if (AudioManager.Instance != null) AudioManager.Instance.SetMusicDuck(1f, musicDuckFadeDuration);

        if (videoPanelRoot != null) videoPanelRoot.SetActive(false);
        if (pauseGameplayDuringVideo) Time.timeScale = previousTimeScale;
        if (playerController != null) playerController.enabled = true;
    }

    private void LoadNextScene()
    {
        if (!string.IsNullOrEmpty(nextSceneName))
        {
            // Nombre explícito asignado en el inspector: úsalo directo.
            // Asegúrate de que esté agregada en File > Build Settings > Scenes in Build.
            SceneManager.LoadScene(nextSceneName);
        }
        else if (GameManager.Instance != null)
        {
            // Sin nombre explícito: delega en GameManager, que avanza el índice global
            // y funciona bien si tienes varios niveles en secuencia (Level1, Level2...).
            GameManager.Instance.LoadNextLevel();
        }
        else
        {
            Debug.LogWarning("[LevelExit] No hay 'nextSceneName' asignado ni un GameManager en la escena. " +
                              "No se cargó ninguna escena nueva.", this);
        }
    }

    private void OnDrawGizmos()
    {
        if (alwaysShowGizmos) DrawZone(0.7f);
    }

    private void OnDrawGizmosSelected()
    {
        DrawZone(1f);
    }

    private void DrawZone(float alpha)
    {
        Color c = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, alpha);
        foreach (var col in GetComponents<Collider>())
            if (col.isTrigger) GizmoDraw.Collider(col, c);

        string keys = requiredKeys != null && requiredKeys.Count > 0 ? $" (requiere {requiredKeys.Count} llave/s)" : "";
        GizmoDraw.Label(transform.position + Vector3.up * 0.5f, "Salida del nivel" + keys, c);
    }
}
