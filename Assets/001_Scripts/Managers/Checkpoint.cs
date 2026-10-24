using UnityEngine;

/// <summary>
/// Punto de guardado dentro del nivel. A diferencia de un checkpoint automático,
/// este requiere que el jugador esté dentro del collider Y presione la tecla de
/// interacción (F por defecto) para activarlo — así el jugador decide conscientemente
/// cuándo "gastar" el checkpoint en vez de que se dispare solo al pasar cerca.
/// </summary>
public class Checkpoint : MonoBehaviour
{
    [Header("Zona")]
    [Tooltip("La zona de activación es el Collider (isTrigger) de este objeto: ajusta su tamaño en el propio Collider. Aquí solo se configura cómo se dibuja.")]
    [SerializeField] private bool alwaysShowGizmos = true;
    [SerializeField] private Color gizmoColor = new Color(0.3f, 1f, 0.4f, 1f);

    [Header("Checkpoint")]
    [SerializeField] private int checkpointId;
    [SerializeField] private KeyCode interactKey = KeyCode.F;
    [SerializeField] private GameObject activatedVfx;
    [SerializeField] private GameObject interactPromptUI; // ej: "Presiona F para guardar"

    private bool _playerInRange;
    private bool _isActivated;

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        _playerInRange = true;

        if (!_isActivated && interactPromptUI != null)
            interactPromptUI.SetActive(true);
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        _playerInRange = false;

        if (interactPromptUI != null)
            interactPromptUI.SetActive(false);
    }

    private void Update()
    {
        if (!_playerInRange || _isActivated) return;

        if (Input.GetKeyDown(interactKey))
        {
            Activate();
        }
    }

    private void Activate()
    {
        _isActivated = true;
        CheckpointManager.Instance.ActivateCheckpoint(checkpointId, transform.position);

        if (activatedVfx != null) activatedVfx.SetActive(true);
        if (interactPromptUI != null) interactPromptUI.SetActive(false);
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
        Color c = _isActivated ? new Color(0.5f, 0.5f, 0.5f, alpha) : new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, alpha);
        foreach (var col in GetComponents<Collider>())
            if (col.isTrigger) GizmoDraw.Collider(col, c);

        GizmoDraw.Label(transform.position + Vector3.up * 0.5f, $"Checkpoint #{checkpointId}", c);
    }
}
