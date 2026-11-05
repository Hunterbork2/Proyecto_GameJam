using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Las BARRITAS del haz concentrado: N segmentos (uno por carga) que se vacían de derecha a izquierda.
/// Los crea solos según FocusCharge.MaxBars (5 barras, 8 barras... lo que pongas en el Inspector de FocusCharge).
/// Lo alimenta UIManager (que escucha EventBus.OnFocusChargeChanged); este script solo dibuja.
///
/// COMO CONECTARLO (importante, aquí es donde suele fallar):
///   1. En el Canvas, un RectTransform vacío (esquina del HUD) con este componente. Ese objeto es 'Bars Root'.
///   2. Arrastra ESE objeto al campo 'Focus Charge Bars' del UIManager. Si no, las barras no se actualizan.
///   3. NO pongas segmentos a mano dentro: los genera el script (los que pongas a mano se quedarían quietos).
///   4. Tu propio segmento (opcional): 'Segment Prefab' = un objeto con un Image en la raíz (fondo) y UN HIJO Image que es el relleno.
///      Por defecto se busca un hijo llamado "Fill"; si el tuyo se llama distinto, escribe su nombre en 'Fill Child Name'
///      (si no lo encuentra, usa el primer hijo con Image y avisa en la consola).
///
/// El relleno se maneja siempre con Image Type = Filled / Horizontal / Left: el script lo FUERZA en tiempo de ejecución.
/// Un Image 'Filled' sin sprite no se rellena (límite de Unity), así que si el tuyo no tiene sprite se le pone uno blanco.
/// </summary>
public class FocusChargeBarsUI : MonoBehaviour
{
    [Header("Segmentos")]
    [Tooltip("Contenedor de los segmentos. Si lo dejas vacío usa este mismo objeto. Si no tiene un Layout Group se le añade un Horizontal Layout Group.")]
    [SerializeField] private RectTransform barsRoot;
    [Tooltip("OPCIONAL: tu propio segmento (Image de fondo en la raíz + un hijo Image como relleno). Vacío = se crean segmentos simples por código.")]
    [SerializeField] private GameObject segmentPrefab;
    [Tooltip("Nombre del hijo que hace de relleno dentro de tu prefab. Si no existe, se usa el primer hijo con Image.")]
    [SerializeField] private string fillChildName = "Fill";
    [Tooltip("Solo para los segmentos creados por código (sin prefab).")]
    [SerializeField] private Vector2 segmentSize = new Vector2(44f, 12f);
    [SerializeField, Min(0f)] private float spacing = 6f;

    [Header("Colores")]
    [Tooltip("Color del fondo de cada segmento. Si NO quieres que el script toque el color del fondo de tu prefab, destilda 'Tint Background'.")]
    [SerializeField] private Color backgroundColor = new Color(0f, 0f, 0f, 0.55f);
    [SerializeField] private bool tintBackground = true;
    [Tooltip("Color del relleno. Destilda 'Tint Fill' para conservar el color de tu prefab (el parpadeo de poca carga usará igualmente Low Color).")]
    [SerializeField] private Color fullColor = new Color(1f, 0.92f, 0.35f, 1f);
    [SerializeField] private bool tintFill = true;
    [Tooltip("Color cuando queda poca carga.")]
    [SerializeField] private Color lowColor = new Color(1f, 0.3f, 0.2f, 1f);
    [Tooltip("Cuando la carga total (en barras) baja de esto, el relleno pasa a 'Low Color' y parpadea.")]
    [SerializeField, Min(0f)] private float lowThresholdBars = 1f;
    [SerializeField, Min(0f)] private float lowBlinkSpeed = 6f;

    [Header("Aviso al intentar enfocar sin carga")]
    [SerializeField] private Color deniedFlashColor = new Color(1f, 0.15f, 0.15f, 1f);
    [SerializeField, Min(0.05f)] private float deniedFlashSeconds = 0.4f;

    private class Segment
    {
        public Image background;
        public Image fill;
        public Color fillOriginalColor = Color.white;
        public Color backgroundOriginalColor = Color.white;
    }

    private readonly List<Segment> _segments = new List<Segment>();
    private float _current;
    private float _max;
    private float _flashTimer;
    private static Sprite _whiteSprite;

    // Un Image 'Filled' necesita un sprite para rellenarse; si el tuyo no tiene, se usa este (un cuadrado blanco).
    private static Sprite WhiteSprite
    {
        get
        {
            if (_whiteSprite == null)
            {
                Texture2D t = Texture2D.whiteTexture;
                _whiteSprite = Sprite.Create(t, new Rect(0f, 0f, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
                _whiteSprite.name = "FocusBarWhite";
            }
            return _whiteSprite;
        }
    }

    private void Awake()
    {
        if (barsRoot == null) barsRoot = (RectTransform)transform;
    }

    /// <summary>Lo llama UIManager con la carga en barras (3.4 = tres llenas y la cuarta al 40 %).</summary>
    public void SetCharge(float current, float max)
    {
        int count = Mathf.Max(1, Mathf.RoundToInt(max));
        if (count != _segments.Count) Rebuild(count);

        _current = current;
        _max = max;
        Refresh();
    }

    /// <summary>Parpadeo rojo (ej: pulsaste enfocar con 0 barras).</summary>
    public void FlashDenied() => _flashTimer = deniedFlashSeconds;

    private void Update()
    {
        // Tiempo real: que parpadee también con el tiempo detenido (rueda abierta).
        if (_flashTimer > 0f) _flashTimer -= Time.unscaledDeltaTime;
        if (_flashTimer > 0f || (_current > 0f && _current <= lowThresholdBars)) Refresh();
    }

    private void Rebuild(int count)
    {
        foreach (var s in _segments)
            if (s != null && s.background != null) Destroy(s.background.gameObject);
        _segments.Clear();

        if (barsRoot.GetComponent<LayoutGroup>() == null)
        {
            var layout = barsRoot.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            layout.spacing = spacing;
        }

        for (int i = 0; i < count; i++)
            _segments.Add(segmentPrefab != null ? BuildFromPrefab(i) : BuildDefault(i));
    }

    private Segment BuildDefault(int index)
    {
        var go = new GameObject($"Bar_{index}", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(barsRoot, false);
        ((RectTransform)go.transform).sizeDelta = segmentSize;
        var bg = go.GetComponent<Image>();
        bg.raycastTarget = false;

        var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fillGo.transform.SetParent(go.transform, false);
        var fillRt = (RectTransform)fillGo.transform;
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = new Vector2(2f, 2f);
        fillRt.offsetMax = new Vector2(-2f, -2f);
        var fill = fillGo.GetComponent<Image>();
        fill.raycastTarget = false;
        PrepareFill(fill);

        return new Segment { background = bg, fill = fill };
    }

    private Segment BuildFromPrefab(int index)
    {
        GameObject go = Instantiate(segmentPrefab, barsRoot);
        go.name = $"Bar_{index}";

        Image bg = go.GetComponent<Image>(); // el fondo es el Image de la raíz (si no hay, no se tiñe nada)

        // El relleno: el hijo con el nombre indicado; si no existe, el primer hijo con Image (que no sea la raíz).
        Image fill = null;
        Transform named = go.transform.Find(fillChildName);
        if (named != null) fill = named.GetComponent<Image>();

        if (fill == null)
        {
            foreach (var img in go.GetComponentsInChildren<Image>(true))
            {
                if (img.gameObject != go) { fill = img; break; }
            }

            if (index == 0)
            {
                Debug.LogWarning(fill != null
                    ? $"[FocusChargeBarsUI] El prefab no tiene un hijo llamado '{fillChildName}'. Se usa '{fill.name}' como relleno; escribe ese nombre en 'Fill Child Name' para quitar este aviso."
                    : "[FocusChargeBarsUI] El prefab no tiene ningún hijo con un componente Image para el relleno: las barras no se podrán vaciar. " +
                      "Estructura esperada: la raíz con un Image (fondo) y un hijo Image (relleno).", this);
            }
        }

        if (fill != null) PrepareFill(fill);

        return new Segment
        {
            background = bg,
            fill = fill,
            fillOriginalColor = fill != null ? fill.color : Color.white,
            backgroundOriginalColor = bg != null ? bg.color : Color.white,
        };
    }

    // Fuerza el modo de relleno que sí funciona: Filled / Horizontal / izquierda, con un sprite (el blanco si no tiene).
    private static void PrepareFill(Image fill)
    {
        if (fill.sprite == null) fill.sprite = WhiteSprite;
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.fillAmount = 1f;
    }

    private void Refresh()
    {
        bool low = _current > 0f && _current <= lowThresholdBars;
        float blink = low ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * lowBlinkSpeed)) : 1f;
        Color lowBlend = Color.Lerp(lowColor, fullColor, blink - 0.55f);
        lowBlend.a = fullColor.a * blink;

        float flash = _flashTimer > 0f ? Mathf.Clamp01(_flashTimer / deniedFlashSeconds) : 0f;

        for (int i = 0; i < _segments.Count; i++)
        {
            var s = _segments[i];
            float amount = Mathf.Clamp01(_current - i); // la barra i está llena si current >= i + 1

            if (s.background != null && (tintBackground || flash > 0f))
            {
                Color baseBg = tintBackground ? backgroundColor : s.backgroundOriginalColor;
                s.background.color = Color.Lerp(baseBg, deniedFlashColor, flash);
            }

            if (s.fill != null)
            {
                s.fill.fillAmount = amount;
                s.fill.enabled = amount > 0.001f;

                if (low) s.fill.color = lowBlend;                          // poca carga: siempre rojo parpadeante
                else s.fill.color = tintFill ? fullColor : s.fillOriginalColor;
            }
        }
    }
}
