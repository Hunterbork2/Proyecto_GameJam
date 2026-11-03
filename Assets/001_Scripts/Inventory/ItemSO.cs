using UnityEngine;

public enum ItemType { KeyItem, Consumable, Tool }

/// <summary>Cómo recarga este item el haz concentrado. Son estados EXCLUYENTES.</summary>
public enum FocusRechargeUse
{
    None,
    /// <summary>Se guarda en el inventario y se usa a voluntad.</summary>
    StoreInInventory,
    /// <summary>Recarga al recogerlo y no se guarda.</summary>
    InstantOnPickup,
}

/// <summary>
/// Definición de un item de inventario. Los KeyItem (ej: llaves, notas de historia)
/// no se pueden usar/consumir, solo se poseen. Los Consumable llaman a UseEffect al usarse.
/// </summary>
[CreateAssetMenu(fileName = "NewItem", menuName = "Investigator/Inventory/Item")]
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

    [Header("Recarga del haz concentrado")]
    [Tooltip("None: no recarga.\n" +
             "StoreInInventory: se recoge y se QUEDA en el inventario; lo usas cuando quieras (botón 'Usar' o la tecla rápida de FocusCharge). No puede ser Key Item (esos no se usan).\n" +
             "InstantOnPickup: al recogerlo del mundo recarga AL INSTANTE y NO entra al inventario.\n" +
             "Son excluyentes: un item es una cosa o la otra, nunca las dos.")]
    public FocusRechargeUse focusRecharge = FocusRechargeUse.None;
    [Tooltip("Llena todas las barras en vez de 'Recharge Bars'.")]
    public bool rechargeFillsCompletely = false;
    [Tooltip("Barras que devuelve (si no llena todo). En una recogida inmediata se multiplica por la cantidad del pickup.")]
    [Min(0.1f)] public float rechargeBars = 2f;
    [Tooltip("InstantOnPickup: si las barras ya están llenas, no se recoge (así no se desperdicia) y sale el aviso de abajo.")]
    public bool blockPickupWhenFull = true;
    [Tooltip("Aviso al intentar usar/recoger con las barras ya llenas.")]
    public string alreadyFullMessage = "Ya tienes todas las cargas";

    public bool RechargesFromInventory => focusRecharge == FocusRechargeUse.StoreInInventory;
    public bool IsInstantRecharge => focusRecharge == FocusRechargeUse.InstantOnPickup;

    /// <summary>
    /// ¿Se puede usar ahora desde el inventario? Si devuelve false, el item NO se consume. Los items de recarga no se usan con las
    /// barras llenas. Sobreescribe en una subclase para añadir tus condiciones (y llama a base.CanUse).
    /// </summary>
    public virtual bool CanUse(GameObject playerObject)
    {
        if (IsInstantRecharge) return false; // los de recogida inmediata nunca se usan desde el inventario
        if (!RechargesFromInventory) return true;

        var charge = playerObject != null ? playerObject.GetComponentInChildren<FocusCharge>() : null;
        return charge != null && !charge.IsFull;
    }

    /// <summary>
    /// Efecto al usarse desde el inventario. Si lo sobreescribes en una subclase (ej: kit de humo), llama a base.OnUse(playerObject)
    /// para conservar la recarga del haz.
    /// </summary>
    public virtual void OnUse(GameObject playerObject)
    {
        if (RechargesFromInventory) ApplyFocusRecharge(playerObject, 1);
    }

    /// <summary>Aplica la recarga al jugador (la usan el uso desde inventario y la recogida inmediata). 'times' multiplica las barras.</summary>
    public void ApplyFocusRecharge(GameObject playerObject, int times)
    {
        if (playerObject == null) return;
        var charge = playerObject.GetComponentInChildren<FocusCharge>();
        if (charge == null) return;

        if (rechargeFillsCompletely) charge.RechargeFull();
        else charge.Recharge(rechargeBars * Mathf.Max(1, times));
    }

#if UNITY_EDITOR
    // Un KeyItem no se puede usar desde el inventario, así que "guardar para usar" no tendría sentido: se corrige solo.
    private void OnValidate()
    {
        if (focusRecharge == FocusRechargeUse.StoreInInventory && itemType == ItemType.KeyItem)
        {
            itemType = ItemType.Consumable;
            Debug.LogWarning($"[{name}] Un item de recarga guardado en el inventario no puede ser Key Item: se cambió a Consumable.", this);
        }
    }
#endif
}
