using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Semáforo global de "el jugador NO está controlando al personaje ahora mismo".
/// Cualquier UI que necesite el cursor libre (rueda de luces, teclado de código,
/// inventario, diálogos) hace Push() al abrirse y Pop() al cerrarse.
///
/// Lo leen: ShoulderCameraController (suelta/captura el cursor y deja de girar),
/// PlayerController y PlayerLightController (ignoran input), Illuminable no (la
/// luz sigue funcionando — salvo cuando Time.timeScale = 0, que lo congela todo solo).
///
/// IsBlocked también es true cuando Time.timeScale == 0, así que no hace falta
/// avisar por separado cuando se congela el tiempo.
/// </summary>
public static class GameplayInput
{
    private static int _blockers;

    public static bool IsBlocked => _blockers > 0 || Time.timeScale <= 0f;

    public static void Push() => _blockers++;
    public static void Pop() => _blockers = Mathf.Max(0, _blockers - 1);
    public static void Reset() => _blockers = 0;

    // Con "Enter Play Mode Options" (domain reload desactivado) las estáticas
    // sobreviven entre sesiones de Play; y si cambias de escena con un menú
    // abierto, nadie haría el Pop. Esto lo deja siempre limpio.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Init()
    {
        _blockers = 0;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => _blockers = 0;
}
