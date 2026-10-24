using UnityEngine;

public enum ItemType { KeyItem, Consumable, Tool }

/// <summary>
/// Definición de un item de inventario. Los KeyItem (ej: llaves, notas de historia)
/// no se pueden usar/consumir, solo se poseen. Los Consumable llaman a UseEffect al usarse.
/// </summary>
[CreateAssetMenu(fileName = "NewItem", menuName = "StealthGame/Inventory/Item")]
public class ItemSO : ScriptableObject
{
    [Header("Info")]
    public string itemName;
    public Sprite icon;
    [TextArea] public string description;

    [Header("Comportamiento")]
    public ItemType itemType = ItemType.KeyItem;
    public bool stackable = true;
    public int maxStack = 99;

    [Header("UI")]
    [Tooltip("En qué sección del panel de inventario aparece este item (ver InventoryPanelUI). " +
             "Dejalo vacío para que caiga en la sección 'catch-all' (la que en InventoryPanelUI " +
             "no tenga ninguna categoría asignada), si tenés una configurada como 'Otros'.")]
    public InventoryCategorySO category;

    /// <summary>Sobreescribe en una subclase si el item tiene un efecto al usarse (ej: kit de humo).</summary>
    public virtual void OnUse(GameObject playerObject) { }
}
