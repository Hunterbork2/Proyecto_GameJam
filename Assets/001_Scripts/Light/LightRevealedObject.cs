using System.Collections.Generic;
using UnityEngine;


// "La luz permite ver cosas que no hay." Objetos que SOLO existen (se ven y/o son sólidos)
// mientras la luz correcta los ilumina: una pista escrita con tinta UV, un puente fantasma,
// una huella, un código en la pared.

// Con 'inverse' hace lo contrario: el objeto existe a oscuras y DESAPARECE al iluminarlo
// (un muro de sombra que se disuelve con la luz, un obstáculo que la luz "sortea").

// IMPORTANTE: arrastra a las listas los objetos HIJOS/aparte que se muestran u ocultan.
// El GameObject que lleva este componente debe quedarse siempre activo (ver Illuminable).
// Para que una pista quede visible para siempre una vez descubierta, tilda
// 'stayActivatedForever' (heredado de Illuminable).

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

    [Header("Transición gradual")]
    [Tooltip("Envía el % de revelado al material (propiedad '_Reveal') de todos los renderers afectados. Funciona con el shader Investigator/LightDissolve; con otros materiales el objeto aparece de golpe en cuanto empieza la transición. En 'Inverse' el valor va al revés: el objeto se desintegra al iluminarlo.")]
    [SerializeField] private bool useDissolve = true;
    [SerializeField] private string revealProperty = "_Reveal";
    [Tooltip("Alternativa sin shader: escala los objetos de 'Objects To Toggle' de 0 a 1 con el revelado.")]
    [SerializeField] private bool scaleWithReveal = false;
    [Tooltip("A partir de qué % de revelado los colliders se vuelven sólidos (así un puente no se pisa a medio aparecer).")]
    [SerializeField, Range(0f, 1f)] private float colliderThreshold = 0.6f;

    [Header("Pista (opcional)")]
    [Tooltip("Si no está vacío, la PRIMERA vez que se revela se anuncia por EventBus.OnClueRevealed con este id (para diario de pistas, logros, HUD, etc.).")]
    [SerializeField] private string clueId;
    [Tooltip("Frase del investigador la primera vez que descubre esto (ej: 'Hay algo escrito aquí...').")]
    [SerializeField] private DialogueSequenceSO dialogueOnFirstReveal;

    private readonly List<Renderer> _dissolveRenderers = new List<Renderer>();
    private Vector3[] _baseScales;
    private MaterialPropertyBlock _mpb;
    private int _revealId;
    private float _lastReveal = -1f;

    private void Start()
    {
        // Evita el error clásico de "me oculté a mí mismo y nunca más me iluminé".
        objectsToToggle.RemoveAll(go => go == gameObject);

        _revealId = Shader.PropertyToID(revealProperty);// Para no buscar el ID cada vez que se actualiza el valor.
        _mpb = new MaterialPropertyBlock();// Para no instanciar materiales, sino modificar el valor de la propiedad en cada renderer.

        _baseScales = new Vector3[objectsToToggle.Count];// Para escalar los objetos de forma proporcional al revelado.
        for (int i = 0; i < objectsToToggle.Count; i++)// Guardar la escala original de cada objeto para poder escalarlo con el revelado.
        {
            if (objectsToToggle[i] == null) continue;// Evita errores si se borró un objeto de la lista en el editor.
            _baseScales[i] = objectsToToggle[i].transform.localScale;// Guardar la escala original para poder escalarlo con el revelado.
            foreach (var r in objectsToToggle[i].GetComponentsInChildren<Renderer>(true))
                if (!_dissolveRenderers.Contains(r)) _dissolveRenderers.Add(r);// Agregar todos los renderers de los objetos a la lista de renderers a disolver.
        }
        //foreach (var r in renderersToToggle)
           //if (r != null && !_dissolveRenderers.Contains(r)) _dissolveRenderers.Add(r);// Agregar todos los renderers de la lista a la lista de renderers a disolver.
        for (int i = 0; i < renderersToToggle.Count; i++)// Evita errores si se borró un renderer de la lista en el editor.
        {
            if (renderersToToggle[i] == null) continue;
            if (!_dissolveRenderers.Contains(renderersToToggle[i])) _dissolveRenderers.Add(renderersToToggle[i]);
        }
        // Estado inicial: sin luz - normal oculto (0), inverse visible (1).
        ApplyReveal(inverse ? 1f : 0f);
    }

    protected override void OnVisualChanged(float visual01)// visual01 = 0 = invisible, 1 = visible (sin Inverse aplicado).
    {
        ApplyReveal(inverse ? 1f - visual01 : visual01);// Inverse: el valor de visual01 va al revés.
    }

    protected override void OnActivated(bool firstTime)
    {
        if (!firstTime) return;

        if (!string.IsNullOrEmpty(clueId)) EventBus.RaiseClueRevealed(clueId);// Anunciar la pista revelada la primera vez.
        if (dialogueOnFirstReveal != null && DialogueManager.Instance != null)
            DialogueManager.Instance.StartDialogue(dialogueOnFirstReveal);// Iniciar el diálogo la primera vez que se revela.
    }

    /// <param name="reveal">0 = invisible, 1 = completo (ya con Inverse aplicado).</param>
    private void ApplyReveal(float reveal)
    {
        if (Mathf.Approximately(reveal, _lastReveal)) return;// Evita actualizar si el valor no ha cambiado.
        _lastReveal = reveal;// Guardar el valor actual para compararlo en la próxima actualización.
        
        bool visible = reveal > 0.001f;// Determinar si los objetos deben ser visibles.

        for (int i = 0; i < objectsToToggle.Count; i++)
        {
            var go = objectsToToggle[i];// Evita errores si se borró un objeto de la lista en el editor.
            if (go == null) continue;
            if (go.activeSelf != visible) go.SetActive(visible);// Activar/desactivar el GameObject según el valor de reveal.
            if (scaleWithReveal) go.transform.localScale = _baseScales[i] * reveal;// Escalar el objeto según el valor de reveal.
        }

        foreach (var r in renderersToToggle)
            if (r != null) r.enabled = visible;// Activar/desactivar el renderer según el valor de reveal.

        if (useDissolve)// Enviar el valor de reveal al shader de todos los renderers afectados.
        {
            foreach (var r in _dissolveRenderers)
            {
                if (r == null) continue;// Evita errores si se borró un renderer de la lista en el editor.
                r.GetPropertyBlock(_mpb);// Evita instanciar materiales, sino modificar el valor de la propiedad en cada renderer.
                _mpb.SetFloat(_revealId, reveal);// Enviar el valor de reveal al shader (propiedad _Reveal) de cada renderer.
                r.SetPropertyBlock(_mpb);// Aplicar el valor de la propiedad al renderer.
            }
        }

        bool solid = reveal >= colliderThreshold;// Determinar si los colliders deben ser sólidos según el valor de reveal y el umbral.
        foreach (var c in collidersToToggle)// Evita errores si se borró un collider de la lista en el editor.
            if (c != null) c.enabled = solid;// Activar/desactivar el collider según el valor de reveal y el umbral.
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
