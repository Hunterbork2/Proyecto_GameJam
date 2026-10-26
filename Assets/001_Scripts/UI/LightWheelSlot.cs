using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Un botón de la rueda de luces. Va en el PREFAB de slot (Button + Image de fondo + un Image hijo
/// "Icon" + un TMP_Text hijo "Label"). LightWheelUI lo instancia una vez por tipo de luz y lo configura
/// con Setup(); si no arrastras las referencias a mano, las busca solo en los hijos.
/// Avisa a la rueda cuando el mouse (o el mando) lo señala, para mostrar su nombre y descripción al centro.
/// </summary>
[RequireComponent(typeof(Button))]
public class LightWheelSlot : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    [SerializeField] private Button button;
    [SerializeField] private Image background;
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text label;

    [Header("Aspecto (todo opcional: apágalo para que mande tu prefab)")]
    [Tooltip("Destildado: el script NUNCA toca la escala del prefab. Tildado: el botón de la luz actual se agranda MULTIPLICANDO la escala que ya tenga el prefab.")]
    [SerializeField] private bool scaleWhenCurrent = false;
    [Tooltip("Multiplicador sobre la escala del prefab para la luz actual (1.15 = 15 % más grande). Solo si 'Scale When Current' está tildado.")]
    [SerializeField, Min(0.1f)] private float currentScaleMultiplier = 1.15f;
    [Tooltip("Destildado: el script NO cambia el color del fondo (usa los colores de tu prefab / del Button).")]
    [SerializeField] private bool tintBackground = true;
    [Tooltip("Brillo del color de las luces que NO son la actual (1 = igual que la actual).")]
    [SerializeField, Range(0f, 1f)] private float notCurrentBrightness = 0.55f;
    [SerializeField] private Color lockedColor = new Color(0.25f, 0.25f, 0.25f, 0.8f);
    [Tooltip("Formato del texto del botón. {0} = el nombre. Ej: \"[{0}]\". El tamaño, fuente y color del texto los defines tú en el TMP_Text del prefab: este script solo cambia el contenido.")]
    [SerializeField] private string labelFormat = "{0}";

    public string Title { get; private set; }
    public string Description { get; private set; }

    private Vector3 _baseScale = Vector3.one;
    private bool _baseScaleCaptured;
    private Action<LightWheelSlot> _onHover;
    private Action<LightWheelSlot> _onHoverEnd;

    private void Awake()
    {
        if (!_baseScaleCaptured)
        {
            _baseScale = transform.localScale; // la escala con la que viene el prefab
            _baseScaleCaptured = true;
        }

        if (button == null) button = GetComponent<Button>();
        if (background == null) background = GetComponent<Image>();
        if (label == null) label = GetComponentInChildren<TMP_Text>(true);
        if (icon == null)
        {
            // Primer Image hijo que no sea el propio fondo.
            foreach (var img in GetComponentsInChildren<Image>(true))
            {
                if (img != background) { icon = img; break; }
            }
        }
    }

    public void Setup(string title, string description, Sprite iconSprite, Color color,
                      bool interactable, bool isCurrent,
                      Action onClick, Action<LightWheelSlot> onHover, Action<LightWheelSlot> onHoverEnd)
    {
        Awake(); // por si Setup se llama antes del Awake (se instancia y configura en el mismo frame)

        Title = title;
        Description = description;
        _onHover = onHover;
        _onHoverEnd = onHoverEnd;

        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() => onClick?.Invoke());
        button.interactable = interactable;

        if (label != null) label.text = labelFormat.Replace("{0}", title); // Replace (no string.Format): unas llaves sueltas en el formato no deben romper nada

        if (icon != null)
        {
            icon.gameObject.SetActive(iconSprite != null);
            icon.sprite = iconSprite;
            icon.color = interactable ? Color.white : new Color(1f, 1f, 1f, 0.35f);
        }

        if (background != null && tintBackground)
        {
            Color c = interactable ? color : lockedColor;
            if (interactable && !isCurrent)
                c = new Color(c.r * notCurrentBrightness, c.g * notCurrentBrightness, c.b * notCurrentBrightness, 0.9f);
            background.color = c;
        }

        // Siempre relativo a la escala del prefab (y solo si lo pides).
        transform.localScale = scaleWhenCurrent && isCurrent ? _baseScale * currentScaleMultiplier : _baseScale;
    }

    public void OnPointerEnter(PointerEventData e) => _onHover?.Invoke(this);
    public void OnPointerExit(PointerEventData e) => _onHoverEnd?.Invoke(this);
    public void OnSelect(BaseEventData e) => _onHover?.Invoke(this);
    public void OnDeselect(BaseEventData e) => _onHoverEnd?.Invoke(this);
}
