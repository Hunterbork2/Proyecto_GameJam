using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Las BARRITAS del haz concentrado: N segmentos (uno por carga) que se vacían de derecha a izquierda.
/// Los crea solos según FocusCharge.MaxBars (5 barras, 8 barras... lo que pongas en el Inspector de FocusCharge).
/// Lo alimenta UIManager (que escucha EventBus.OnFocusChargeChanged); este script solo dibuja.
///
/// Por qué no Sliders: un Slider es un control interactivo (handle, navegación, raycast) y aquí solo se MUESTRA un valor;
/// además habría que duplicarlos a mano cada vez que cambie el número de cargas. Cada segmento es un Image de fondo +
/// un Image de relleno cuyo ancho es la fracción de esa barra.
///
/// SETUP mínimo: un RectTransform vacío en el Canvas (esquina del HUD) -> ese es 'Bars Root'. Si no asignas prefab, los
/// segmentos se crean por código con 'Segment Size' y 'Spacing'. Si quieres tu propio estilo: 'Segment Prefab' = un objeto
/// con un Image en la raíz (fondo) y un hijo Image llamado "Fill" (si su Image Type es Filled/Horizontal se usa fillAmount;
/// si no, se escala su ancho).
/// </summary>
public class FocusChargeBarsUI : MonoBehaviour
{
    [Header("Segmentos")]
    [Tooltip("Contenedor de los segmentos. Si lo dejas vacío usa este mismo objeto. Si no tiene un Layout Group se le añade un Horizontal Layout Group.")]
    [SerializeField] private RectTransform barsRoot;
    [Tooltip("OPCIONAL: tu propio segmento (fondo en la raíz + hijo Image 'Fill'). Vacío = se crean segmentos simples por código.")]
    [SerializeField] private GameObject segmentPrefab;
    [SerializeField] private Vector2 segmentSize = new Vector2(44f, 12f);
    [SerializeField, Min(0f)] private float spacing = 6f;

    [Header("Colores")]
    [SerializeField] private Color backgroundColor = new Color(0f, 0f, 0f, 0.55f);
    [SerializeField] private Color fullColor = new Color(1f, 0.92f, 0.35f, 1f);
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
        public RectTransform fillRect;
    }

    private readonly List<Segment> _segments = new List<Segment>();
    private float _current;
    private float _max;
    private float _flashTimer;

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
            _segments.Add(segmentPrefab != null ? BuildFromPrefab() : BuildDefault(i));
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
        fillRt.pivot = new Vector2(0f, 0.5f);
        var fill = fillGo.GetComponent<Image>();
        fill.raycastTarget = false;

        return new Segment { background = bg, fill = fill, fillRect = fillRt };
    }

    private Segment BuildFromPrefab()
    {
        GameObject go = Instantiate(segmentPrefab, barsRoot);
        var bg = go.GetComponent<Image>();
        Transform fillT = go.transform.Find("Fill");
        Image fill = fillT != null ? fillT.GetComponent<Image>() : null;
        return new Segment { background = bg, fill = fill, fillRect = fillT as RectTransform };
    }

    private void Refresh()
    {
        bool low = _current > 0f && _current <= lowThresholdBars;
        float blink = low ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * lowBlinkSpeed)) : 1f;
        Color fillCol = low ? Color.Lerp(lowColor, fullColor, blink - 0.55f) : fullColor;
        fillCol.a = fullColor.a * (low ? blink : 1f);

        float flash = _flashTimer > 0f ? Mathf.Clamp01(_flashTimer / deniedFlashSeconds) : 0f;

        for (int i = 0; i < _segments.Count; i++)
        {
            var s = _segments[i];
            float amount = Mathf.Clamp01(_current - i); // la barra i está llena si current >= i + 1

            if (s.background != null) s.background.color = Color.Lerp(backgroundColor, deniedFlashColor, flash);

            if (s.fill != null)
            {
                s.fill.color = fillCol;
                s.fill.enabled = amount > 0.001f;

                if (s.fill.type == Image.Type.Filled)
                {
                    s.fill.fillAmount = amount;
                }
                else if (s.fillRect != null)
                {
                    // Sin sprite no hay Filled: se escala el ancho anclando a la izquierda.
                    Vector2 max = s.fillRect.anchorMax;
                    max.x = amount;
                    s.fillRect.anchorMax = max;
                }
            }
        }
    }
}
