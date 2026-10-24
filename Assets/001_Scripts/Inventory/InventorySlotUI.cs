using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Prefab de un slot individual. Arrástralo como prefab (Image + TMP_Text + Button)
/// y asígnalo a InventoryPanelUI.slotPrefab.
/// </summary>
public class InventorySlotUI : MonoBehaviour
{
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text amountText;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private Button useButton;

    private ItemSO _item;

    public void Setup(ItemSO item, int amount)
    {
        _item = item;

        if (iconImage != null) iconImage.sprite = item.icon;
        if (nameText != null) nameText.text = item.itemName;
        if (amountText != null)
            amountText.text = item.stackable ? $"x{amount}" : "";

        if (useButton != null)
        {
            useButton.gameObject.SetActive(item.itemType != ItemType.KeyItem);
            useButton.onClick.RemoveAllListeners();
            useButton.onClick.AddListener(() => InventoryManager.Instance.UseItem(_item));
        }
    }
}
