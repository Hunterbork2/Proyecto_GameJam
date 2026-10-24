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

    [SerializeField] private float currentScale = 1.15f;
    [SerializeField] private Color lockedColor = new Color(0.25f, 0.25f, 0.25f, 0.8f);

    public string Title { get; private set; }
    public string Description { get; private set; }

    private Action<LightWheelSlot> _onHover;
    private Action<LightWheelSlot> _onHoverEnd;

    private void Awake()
    {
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

        if (label != null) label.text = title;

        if (icon != null)
        {
            icon.gameObject.SetActive(iconSprite != null);
            icon.sprite = iconSprite;
            icon.color = interactable ? Color.white : new Color(1f, 1f, 1f, 0.35f);
        }

        if (background != null)
        {
            Color c = interactable ? color : lockedColor;
            if (interactable && !isCurrent) c = new Color(c.r * 0.55f, c.g * 0.55f, c.b * 0.55f, 0.9f);
            background.color = c;
        }

        transform.localScale = isCurrent ? Vector3.one * currentScale : Vector3.one;
    }

    public void OnPointerEnter(PointerEventData e) => _onHover?.Invoke(this);
    public void OnPointerExit(PointerEventData e) => _onHoverEnd?.Invoke(this);
    public void OnSelect(BaseEventData e) => _onHover?.Invoke(this);
    public void OnDeselect(BaseEventData e) => _onHoverEnd?.Invoke(this);
}
