using UnityEngine;

/// <summary>
/// Control mínimo del nivel actual. Ya no hay enemigos ni "trys": el investigador no pierde
/// por que lo atrapen, solo avanza resolviendo puzzles. Lo que queda:
///   - CompleteLevel(): lo llama LevelExit al cumplirse los requisitos -> dispara OnLevelCompleted.
///   - RestartAttempt(): vuelve al último checkpoint y avisa (OnLevelRestarted) para que la cabeza
///     vuelva al cuello, etc. Llámalo desde donde lo necesites (una zona de caída, un botón de reintentar...).
/// </summary>
public class LevelManager : SceneSingleton<LevelManager>
{
    private void Start()
    {
        // Red de seguridad: si se cambió de escena con la rueda abierta, no arrancar el nivel congelado.
        Time.timeScale = 1f;
        GameplayInput.Reset();
    }

    public void CompleteLevel()
    {
        EventBus.RaiseLevelCompleted();
    }

    /// <summary>Reposiciona al jugador en el último checkpoint y reinicia lo que dependa de OnLevelRestarted.</summary>
    public void RestartAttempt()
    {
        EventBus.RaiseLevelRestarted();
        if (CheckpointManager.Instance != null) CheckpointManager.Instance.RespawnPlayer();
    }
}
