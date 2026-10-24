using UnityEngine;

/// <summary>
/// Colócalo en un GameObject con Collider isTrigger para disparar una conversación
/// cuando el jugador entra en la zona (ej: al cruzar un umbral, entrar a una sala).
/// Mismo patrón que WorldItemPickup para recoger objetos.
/// </summary>
public class DialogueTriggerZone : MonoBehaviour
{
    [Tooltip("La zona es el Collider (isTrigger) de este objeto: ajusta su tamaño en el propio Collider. Se dibuja en rosa en la vista de Escena.")]
    [SerializeField] private bool alwaysShowGizmos = true;
    [SerializeField] private Color gizmoColor = new Color(1f, 0.5f, 0.8f, 1f);
    [SerializeField] private DialogueSequenceSO dialogue;
    [Tooltip("Si está tildado, esta zona solo dispara la PRIMERA vez que el jugador entra; después queda inerte. Destildalo para diálogos ambientales que se repiten cada vez que se vuelve a entrar.")]
    [SerializeField] private bool triggerOnce = true;

    private bool _hasTriggered;

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        if (triggerOnce && _hasTriggered) return;
        if (DialogueManager.Instance == null || DialogueManager.Instance.IsPlaying) return;

        _hasTriggered = true;
        DialogueManager.Instance.StartDialogue(dialogue);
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
        // Gris cuando ya disparó y es de una sola vez (en Play).
        bool spent = Application.isPlaying && triggerOnce && _hasTriggered;
        Color c = spent ? new Color(0.5f, 0.5f, 0.5f, alpha) : new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, alpha);
        foreach (var col in GetComponents<Collider>())
            if (col.isTrigger) GizmoDraw.Collider(col, c);

        GizmoDraw.Label(transform.position + Vector3.up * 0.5f, dialogue != null ? "Diálogo" : "Diálogo (sin asignar)", c);
    }
}
