using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Guarda el checkpoint activo del nivel actual. No persiste entre niveles
/// (se resetea al cargar uno nuevo, ver ResetForNewLevel).
///
/// Además de la posición, cada vez que se ACTIVA un checkpoint (Checkpoint.cs,
/// al interactuar) se guarda una foto de qué WorldItemPickup del nivel ya
/// estaban recogidos en ese instante. RestoreCheckpoint() usa esa foto para
/// "rebobinar" el mundo entero (reaparecen los items tomados después de ese
/// checkpoint, y se les quitan del inventario) — no solo la posición.
/// RespawnPlayer() (el respawn normal por perder un try) NO toca los items a
/// propósito: seguís conservando lo que recogiste, como hasta ahora.
/// </summary>
public class CheckpointManager : SceneSingleton<CheckpointManager>
{
    [SerializeField] private Transform levelStartPoint; // fallback si no se activó ningún checkpoint
    [SerializeField] private Transform player;

    private int _activeCheckpointId = -1;
    private Vector3 _activeCheckpointPosition;

    // Por cada checkpointId, qué pickups ya estaban recogidos (inactivos) en el
    // instante en que ESE checkpoint se activó. Id -1 (nunca se activó ninguno,
    // "inicio del nivel") no tiene entrada acá a propósito: se interpreta como
    // "nada recogido todavía" en RestoreCheckpoint, sin necesidad de guardar nada.
    private readonly Dictionary<int, List<WorldItemPickup>> _collectedAtCheckpoint = new Dictionary<int, List<WorldItemPickup>>();

    public bool HasActiveCheckpoint => _activeCheckpointId != -1;

    /// <summary>-1 si todavía no se activó ningún checkpoint en este nivel.</summary>
    public int ActiveCheckpointId => _activeCheckpointId;

    /// <summary>Posición del checkpoint activo, o el inicio del nivel si no hay ninguno.</summary>
    public Vector3 ActiveCheckpointPosition => HasActiveCheckpoint ? _activeCheckpointPosition : levelStartPoint.position;

    public void ActivateCheckpoint(int id, Vector3 position)
    {
        if (id == _activeCheckpointId) return; // ya estaba activo, evita spam de logs/vfx
        _activeCheckpointId = id;
        _activeCheckpointPosition = position;

        var alreadyCollected = new List<WorldItemPickup>();
        foreach (var pickup in WorldItemPickup.All)
        {
            if (pickup != null && !pickup.gameObject.activeSelf)
                alreadyCollected.Add(pickup);
        }
        _collectedAtCheckpoint[id] = alreadyCollected;
    }

    /// <summary>
    /// Fuerza el checkpoint activo a uno específico (id + posición), reposiciona
    /// al jugador ahí, Y rebobina todos los WorldItemPickup del nivel al estado
    /// que tenían en el instante en que ESE checkpoint se activó (reaparecen los
    /// que se recogieron después, y se les quita del inventario). A diferencia de
    /// RespawnPlayer() (que usa el checkpoint YA activo y no toca items), este
    /// permite "viajar" a uno anterior aunque el jugador haya activado uno más
    /// nuevo después — útil para cualquier mecánica que necesite volver
    /// al checkpoint de ANTES de cierta llave, con las llaves y todo lo demás
    /// recogido después de vuelta en el mundo.
    /// </summary>
    public void RestoreCheckpoint(int id, Vector3 position)
    {
        _activeCheckpointId = id;
        _activeCheckpointPosition = position;
        RespawnPlayer();

        // Si id nunca tuvo un snapshot guardado (ej: id == -1, "inicio del nivel"),
        // se interpreta como "en ese momento no había nada recogido todavía".
        List<WorldItemPickup> wasCollected = _collectedAtCheckpoint.TryGetValue(id, out var found)
            ? found
            : new List<WorldItemPickup>();

        foreach (var pickup in WorldItemPickup.All)
        {
            if (pickup == null) continue;
            pickup.SetCollectedState(wasCollected.Contains(pickup));
        }
    }

    /// <summary>Reposiciona al jugador en el último checkpoint (o el inicio del nivel si no hay ninguno).</summary>
    public void RespawnPlayer()
    {
        Vector3 respawnPoint = HasActiveCheckpoint ? _activeCheckpointPosition : levelStartPoint.position;

        if (player.TryGetComponent<CharacterController>(out var cc))
        {
            cc.enabled = false;
            player.position = respawnPoint;
            cc.enabled = true;
        }
        else
        {
            player.position = respawnPoint;
        }
    }

    /// <summary>Llamar al cargar un nivel nuevo (no en un simple retry) para limpiar el checkpoint anterior.</summary>
    public void ResetForNewLevel()
    {
        _activeCheckpointId = -1;
        _collectedAtCheckpoint.Clear();
    }
}
