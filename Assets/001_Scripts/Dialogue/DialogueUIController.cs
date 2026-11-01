using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Vista pura del diálogo: no decide CUÁNDO mostrar nada, solo dibuja lo que le
/// pasa DialogueManager. Todo se conecta a mano en el inspector, mismo patrón
/// que UIManager: arrastrás tus GameObjects de Canvas acá.
///
/// SETUP RECOMENDADO EN EL CANVAS (todo dentro de dialoguePanelRoot):
///   DialoguePanelRoot          (el GameObject que se activa/desactiva entero)
///    ├─ LeftPortraitImage      (Image, anclado abajo-izquierda)
///    ├─ RightPortraitImage     (Image, anclado abajo-derecha)
///    └─ TextPanel              (fondo del cuadro de texto + nombre)
///        ├─ SpeakerNameText    (TMP_Text)
///        ├─ DialogueText       (TMP_Text)
///        ├─ AdvanceButton      (Button, ej: click en cualquier parte del cuadro)
///        └─ AdvanceIndicator   (opcional, ej: una flechita parpadeante)
///
/// Para que el panel de texto quede SIEMPRE superpuesto sobre la imagen del
/// personaje: ponelo más abajo que los dos retratos en la jerarquía (mayor
/// sibling index = se dibuja encima). Por las dudas, este script también lo
/// fuerza en código con SetAsLastSibling() cada vez que muestra una línea, así
/// no depende de que te acuerdes de ordenarlo bien en el editor.
///
/// Conversación de dos personajes: cada DialogueLine solo necesita el retrato
/// de quien habla ESA línea (ver DialogueLine.portrait). El retrato del otro
/// lado se queda con el último que tenía — no hace falta repetirlo en cada
/// línea — y se atenúa (inactiveSpeakerAlpha) para marcar quién no está
/// hablando ahora mismo.
/// </summary>
public class DialogueUIController : SceneSingleton<DialogueUIController>
{
    [Header("Panel raíz")]
    [SerializeField] private GameObject dialoguePanelRoot;

    [Header("Retratos")]
    [SerializeField] private Image leftPortraitImage;
    [SerializeField] private Image rightPortraitImage;
    [Tooltip("Opacidad del retrato del lado que NO está hablando ahora mismo, para distinguir quién habla en una conversación de dos. En 0 queda invisible del todo.")]
    [Range(0f, 1f)]
    [SerializeField] private float inactiveSpeakerAlpha = 0.5f;

    [Header("Texto")]
    [Tooltip("El contenedor (fondo + nombre + texto) que debe quedar SIEMPRE por encima de los retratos. Ver comentario de la clase.")]
    [SerializeField] private RectTransform textPanel;
    [SerializeField] private TMP_Text speakerNameText;
    [SerializeField] private TMP_Text dialogueText;

    [Header("Avanzar")]
    [SerializeField] private Button advanceButton;
    [Tooltip("Tecla alternativa al botón para avanzar el diálogo (además de hacer click en el botón).")]
    [SerializeField] private KeyCode advanceKey = KeyCode.E;
    [Tooltip("Objeto opcional (ej: una flechita) que se prende solo cuando ya se puede avanzar, es decir cuando terminó de tipear la línea actual.")]
    [SerializeField] private GameObject advanceIndicator;

    [Header("Efecto de tipeo (opcional)")]
    [Tooltip("Caracteres por segundo al 'tipear' cada línea. Poné 0 para que el texto aparezca completo de una, sin animación.")]
    [SerializeField] private float charactersPerSecond = 40f;

    [Header("Voz: blips al tipear")]
    [Tooltip("Blip que suena si la línea no trae uno propio (DialogueLine.voiceBlip). Déjalo vacío para que solo suenen las líneas que tengan blip.")]
    [SerializeField] private AudioClip defaultVoiceBlip;
    [Tooltip("Suena un blip cada cuántos caracteres visibles (2-3 suele sonar natural).")]
    [SerializeField, Min(1)] private int charactersPerBlip = 2;
    [SerializeField, Range(0f, 1f)] private float blipVolume = 0.6f;
    [Tooltip("Cada blip se reproduce con un tono al azar dentro de este rango (x = mínimo, y = máximo) para que no suene robótico. 1 = tono original.")]
    [SerializeField] private Vector2 blipPitchRange = new Vector2(0.92f, 1.08f);
    [Tooltip("No suena en espacios ni signos de puntuación (queda más natural).")]
    [SerializeField] private bool skipSpacesAndPunctuation = true;

    private Coroutine _typeCoroutine;
    private string _fullLineText = "";
    private bool _isTyping;
    private AudioClip _currentBlip;
    private int _charsSinceBlip;

    protected override void Awake()
    {
        base.Awake();
        if (advanceButton != null) advanceButton.onClick.AddListener(OnAdvancePressed);
        HidePanel();
    }

    private void Update()
    {
        if (dialoguePanelRoot == null || !dialoguePanelRoot.activeSelf) return;
        // GetKeyDown no depende de Time.timeScale, así que funciona aunque el
        // diálogo tenga pauseGameplay = true (Time.timeScale = 0).
        if (Input.GetKeyDown(advanceKey)) OnAdvancePressed();
    }

    private void OnAdvancePressed()
    {
        if (_isTyping)
        {
            // Primer click/tecla: completa la línea de una en vez de avanzar directo
            // a la siguiente (estándar en cualquier juego con diálogo tipeado).
            SkipTypewriter();
            return;
        }
        DialogueManager.Instance?.Advance();
    }

    /// <summary>Llamado por DialogueManager cada vez que toca mostrar una línea nueva.</summary>
    public void DisplayLine(DialogueLine line)
    {
        if (dialoguePanelRoot != null) dialoguePanelRoot.SetActive(true);
        if (textPanel != null) textPanel.SetAsLastSibling();

        bool speakerIsLeft = line.side == DialogueLine.Side.Left;
        Image activeImage = speakerIsLeft ? leftPortraitImage : rightPortraitImage;
        Image inactiveImage = speakerIsLeft ? rightPortraitImage : leftPortraitImage;

        // Solo pisa el sprite del lado que habla ahora, y solo si la línea trae uno
        // nuevo. El otro lado (y el propio, si esta línea no trae retrato) se queda
        // con lo último que tenía puesto — así una conversación de dos personajes
        // no necesita repetir el retrato de cada uno en cada línea.
        if (activeImage != null && line.portrait != null)
        {
            activeImage.sprite = line.portrait;
        }
        SetPortraitAlpha(activeImage, 1f);
        SetPortraitAlpha(inactiveImage, inactiveSpeakerAlpha);

        if (speakerNameText != null) speakerNameText.text = line.speakerName;

        if (advanceIndicator != null) advanceIndicator.SetActive(false);

        if (_typeCoroutine != null) StopCoroutine(_typeCoroutine);
        _fullLineText = line.text ?? "";
        _currentBlip = line.voiceBlip != null ? line.voiceBlip : defaultVoiceBlip;
        _charsSinceBlip = charactersPerBlip; // el primer carácter visible suena enseguida

        if (charactersPerSecond <= 0f || !gameObject.activeInHierarchy)
        {
            if (dialogueText != null) dialogueText.text = _fullLineText;
            _isTyping = false;
            if (advanceIndicator != null) advanceIndicator.SetActive(true);
            PlayBlip(); // texto instantáneo: un solo blip al aparecer la línea
        }
        else
        {
            _typeCoroutine = StartCoroutine(TypeText());
        }
    }

    private void SetPortraitAlpha(Image img, float alpha)
    {
        // Si nunca tuvo sprite asignado (el personaje todavía no "entró" a la
        // conversación), lo dejamos invisible sin importar el alpha pedido.
        if (img == null || img.sprite == null)
        {
            if (img != null)
            {
                Color hidden = img.color;
                hidden.a = 0f;
                img.color = hidden;
            }
            return;
        }

        Color c = img.color;
        c.a = alpha;
        img.color = c;
    }

    private IEnumerator TypeText()
    {
        _isTyping = true;
        if (dialogueText != null) dialogueText.text = "";
        float delay = 1f / charactersPerSecond;

        for (int i = 0; i < _fullLineText.Length; i++)
        {
            char c = _fullLineText[i];
            if (dialogueText != null) dialogueText.text += c;

            bool audible = !skipSpacesAndPunctuation || char.IsLetterOrDigit(c);
            if (audible && ++_charsSinceBlip >= charactersPerBlip)
            {
                _charsSinceBlip = 0;
                PlayBlip();
            }
            // WaitForSecondsRealtime porque el diálogo suele correr con
            // Time.timeScale = 0 (ver DialogueSequenceSO.pauseGameplay).
            yield return new WaitForSecondsRealtime(delay);
        }

        _isTyping = false;
        if (advanceIndicator != null) advanceIndicator.SetActive(true);
    }

    private void PlayBlip()
    {
        if (_currentBlip == null || AudioManager.Instance == null) return;
        float pitch = Random.Range(Mathf.Min(blipPitchRange.x, blipPitchRange.y), Mathf.Max(blipPitchRange.x, blipPitchRange.y));
        AudioManager.Instance.PlayVoiceBlip(_currentBlip, blipVolume, pitch);
    }

    private void SkipTypewriter()
    {
        if (_typeCoroutine != null) StopCoroutine(_typeCoroutine);
        if (dialogueText != null) dialogueText.text = _fullLineText;
        _isTyping = false;
        if (advanceIndicator != null) advanceIndicator.SetActive(true);
    }

    /// <summary>Llamado por DialogueManager al terminar la conversación (o al arrancar, para resetear).</summary>
    public void HidePanel()
    {
        if (_typeCoroutine != null) StopCoroutine(_typeCoroutine);
        _isTyping = false;

        if (leftPortraitImage != null) leftPortraitImage.sprite = null;
        if (rightPortraitImage != null) rightPortraitImage.sprite = null;

        if (dialoguePanelRoot != null) dialoguePanelRoot.SetActive(false);
    }
}
