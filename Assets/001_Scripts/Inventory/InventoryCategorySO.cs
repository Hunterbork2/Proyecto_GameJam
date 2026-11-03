using UnityEngine;

/// <summary>
/// Una categoría de inventario para organizar la UI en secciones — "Llaves",
/// "Consumibles", "Herramientas", o cualquier otra que se te ocurra.
///
/// Es independiente de ItemSO.itemType (KeyItem/Consumable/Tool): itemType
/// controla COMPORTAMIENTO (ej: si se puede "usar"), esto solo controla en
/// qué SECCIÓN de la UI aparece el item. Podés tener dos categorías distintas
/// que agrupen items del mismo itemType, o al revés.
///
/// Para crear una sección nueva: click derecho en Project -> Create -> Investigator
/// -> Inventory -> Category. Ver InventoryPanelUI para cómo conectarla a un
/// contenedor de la UI.
/// </summary>
[CreateAssetMenu(fileName = "NewCategory", menuName = "Investigator/Inventory/Category")]
public class InventoryCategorySO : ScriptableObject
{
    [Tooltip("Solo para vos, a modo de referencia en el inspector (no se muestra en pantalla salvo que tu UI lo use).")]
    public string displayName = "Categoría";
}
