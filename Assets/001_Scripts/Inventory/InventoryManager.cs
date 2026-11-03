using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Inventario del jugador. Persiste solo durante el nivel actual por defecto
/// (se resetea en OnLevelRestarted); si quieres que los KeyItem sobrevivan
/// entre niveles de una misma partida, mueve ese reset a que ignore ItemType.KeyItem.
/// </summary>
public class InventoryManager : SceneSingleton<InventoryManager>
{
    [SerializeField] private GameObject playerObject;

    private Dictionary<ItemSO, int> _items = new Dictionary<ItemSO, int>();
    public IReadOnlyDictionary<ItemSO, int> Items => _items;

    private void OnEnable()
    {
        EventBus.OnLevelRestarted += HandleLevelRestarted;
    }

    private void OnDisable()
    {
        EventBus.OnLevelRestarted -= HandleLevelRestarted;
    }

    private void HandleLevelRestarted()
    {
        // Al perder un try se respawnea en el checkpoint: las llaves recogidas hasta
        // ahora deben conservarse (si no, sería injusto tener que volver a buscarlas).
        // Solo se pierden los consumibles/herramientas del intento.
        var keysToRemove = new List<ItemSO>();
        foreach (var kvp in _items)
        {
            if (kvp.Key.itemType != ItemType.KeyItem)
                keysToRemove.Add(kvp.Key);
        }

        foreach (var item in keysToRemove)
        {
            _items.Remove(item);
            EventBus.RaiseItemRemoved(item, 0);
        }
    }

    public void ClearAllForNewLevel()
    {
        var allItems = new List<ItemSO>(_items.Keys);
        _items.Clear();
        foreach (var item in allItems)
            EventBus.RaiseItemRemoved(item, 0);
    }

    // El jugador: la referencia del Inspector, o (si no la asignaste) el objeto con tag "Player".
    private GameObject Player
    {
        get
        {
            if (playerObject == null) playerObject = GameObject.FindGameObjectWithTag("Player");
            return playerObject;
        }
    }

    public void AddItem(ItemSO item, int amount = 1)
    {
        if (item == null || amount <= 0) return;

        // Un item de recarga INMEDIATA nunca se guarda, venga de donde venga (pickup, diálogo, recompensa, script...):
        // recarga al instante y listo. Así no depende de que cada punto de entrada se acuerde de comprobarlo.
        if (item.IsInstantRecharge)
        {
            item.ApplyFocusRecharge(Player, amount);
            return;
        }

        if (!_items.ContainsKey(item)) _items[item] = 0;

        int newAmount = item.stackable
            ? Mathf.Min(_items[item] + amount, item.maxStack)
            : 1;

        _items[item] = newAmount;
        EventBus.RaiseItemAdded(item, newAmount);
    }

    public bool RemoveItem(ItemSO item, int amount = 1)
    {
        if (item == null || !_items.ContainsKey(item)) return false;
        if (_items[item] < amount) return false;

        _items[item] -= amount;
        int remaining = _items[item];

        if (remaining <= 0) _items.Remove(item);

        EventBus.RaiseItemRemoved(item, remaining);
        return true;
    }

    public bool HasItem(ItemSO item, int amount = 1)
    {
        return _items.TryGetValue(item, out int count) && count >= amount;
    }

    public int GetCount(ItemSO item)
    {
        return _items.TryGetValue(item, out int count) ? count : 0;
    }

    private static bool ShouldExplainRefusal(ItemSO item) => item.RechargesFromInventory && !string.IsNullOrEmpty(item.alreadyFullMessage);

    public void UseItem(ItemSO item)
    {
        if (item == null || item.itemType == ItemType.KeyItem) return;
        if (!HasItem(item)) return;

        // Un item que no se puede usar ahora (ej: recarga con las barras llenas) no se gasta.
        if (!item.CanUse(Player))
        {
            if (ShouldExplainRefusal(item) && UIManager.Instance != null) UIManager.Instance.ShowMessage(item.alreadyFullMessage);
            return;
        }

        item.OnUse(Player);
        RemoveItem(item, 1);
        EventBus.RaiseItemUsed(item);
    }
}
