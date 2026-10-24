using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// "La luz permite ver cosas que no hay." Objetos que SOLO existen (se ven y/o son sólidos)
/// mientras la luz correcta los ilumina: una pista escrita con tinta UV, un puente fantasma,
/// una huella, un código en la pared.
///
/// Con 'inverse' hace lo contrario: el objeto existe a oscuras y DESAPARECE al iluminarlo
/// (un muro de sombra que se disuelve con la luz, un obstáculo que la luz "sortea").
///
/// IMPORTANTE: arrastra a las listas los objetos HIJOS/aparte que se muestran u ocultan.
/// El GameObject que lleva este componente debe quedarse siempre activo (ver Illuminable).
/// Para que una pista quede visible para siempre una vez descubierta, tilda
/// 'stayActivatedForever' (heredado de Illuminable).
/// </summary>
public class LightRevealedObject : Illuminable
{
    [Header("Qué se revela")]
    [Tooltip("GameObjects enteros que se activan al revelarse (el caso más simple: un hijo con el modelo/texto de la pista).")]
    [SerializeField] private List<GameObject> objectsToToggle = new List<GameObject>();
    [Tooltip("Para controlar sólo el aspecto visual (sin tocar el GameObject).")]
    [SerializeField] private List<Renderer> renderersToToggle = new List<Renderer>();
    [Tooltip("Para controlar sólo la solidez (ej: un puente invisible que solo se puede pisar bajo la luz UV).")]
    [SerializeField] private List<Collider> collidersToToggle = new List<Collider>();
    [Tooltip("Invierte el efecto: existe a oscuras y desaparece al iluminarlo.")]
    [SerializeField] private bool inverse = false;

    [Header("Pista (opcional)")]
    [Tooltip("Si no está vacío, la PRIMERA vez que se revela se anuncia por EventBus.OnClueRevealed con este id (para diario de pistas, logros, HUD, etc.).")]
    [SerializeField] private string clueId;
    [Tooltip("Frase del investigador la primera vez que descubre esto (ej: 'Hay algo escrito aquí...').")]
    [SerializeField] private DialogueSequenceSO dialogueOnFirstReveal;

    private void Start()
    {
        // Evita el error clásico de "me oculté a mí mismo y nunca más me iluminé".
        objectsToToggle.RemoveAll(go => go == gameObject);
        ApplyVisibility(inverse); // estado inicial: sin luz -> normal oculto, inverse visible
    }

    protected override void OnActivated(bool firstTime)
    {
        ApplyVisibility(!inverse);

        if (firstTime)
        {
            if (!string.IsNullOrEmpty(clueId)) EventBus.RaiseClueRevealed(clueId);
            if (dialogueOnFirstReveal != null && DialogueManager.Instance != null)
                DialogueManager.Instance.StartDialogue(dialogueOnFirstReveal);
        }
    }

    protected override void OnDeactivated() => ApplyVisibility(inverse);

    private void ApplyVisibility(bool visible)
    {
        foreach (var go in objectsToToggle) if (go != null) go.SetActive(visible);
        foreach (var r in renderersToToggle) if (r != null) r.enabled = visible;
        foreach (var c in collidersToToggle) if (c != null) c.enabled = visible;
    }

    protected override void DrawGizmoContent()
    {
        base.DrawGizmoContent();

        // Violeta = lo que se revela; rojo = lo que desaparece (modo Inverse).
        Color link = inverse ? new Color(1f, 0.4f, 0.4f) : new Color(0.8f, 0.4f, 1f);
        foreach (var go in objectsToToggle) if (go != null) DrawLink(go.transform.position, link);
        foreach (var r in renderersToToggle) if (r != null) DrawLink(r.bounds.center, link);
        foreach (var c in collidersToToggle) if (c != null) DrawLink(c.bounds.center, link);
    }
}
