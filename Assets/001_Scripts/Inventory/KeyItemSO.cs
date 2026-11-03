using UnityEngine;

/// <summary>
/// Item llave: no se consume al usarse (queda en el inventario), solo habilita
/// el paso a la salida del nivel. Hereda de ItemSO como ItemType.KeyItem.
/// Puedes tener varios KeyItemSO distintos (llave roja, tarjeta de acceso, etc)
/// y una salida de nivel puede requerir uno o varios.
/// </summary>
[CreateAssetMenu(fileName = "NewKeyItem", menuName = "Investigator/Inventory/Key Item")]
public class KeyItemSO : ItemSO
{
    private void Reset()
    {
        itemType = ItemType.KeyItem;
        stackable = false; // normalmente una llave es única, no se acumula
        maxStack = 1;
    }
}
