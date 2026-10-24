using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Controla el panel de inventario: se abre/cierra con un botón de UI (o una tecla,
/// ej. Tab/I) y genera un slot por cada item que el jugador posee, repartido en
/// SECCIONES según la categoría de cada ItemSO (ver InventoryCategorySO).
///
/// Para agregar una sección nueva (ej: "Herramientas") NO hace falta tocar código:
/// 1) Creás un asset InventoryCategorySO nuevo.
/// 2) En la Hierarchy, creás un contenedor nuevo (con su propio Layout Group) dentro
///    del panel, igual que los que ya tengas.
/// 3) Agregás un elemento a la lista 'Sections' de este componente, apuntando la
///    categoría nueva al contenedor nuevo.
/// Ver el comentario largo más abajo (o pedile a Claude el resumen) para el setup
/// completo de jerarquía en el Canvas.
/// </summary>
public class InventoryPanelUI : MonoBehaviour
{
    [System.Serializable]
    public class InventorySection
    {
        [Tooltip("Solo para identificar la fila en la lista del inspector, no se muestra en pantalla.")]
        public string label;

        [Tooltip("La categoría que va en esta sección. DEJALA VACÍA para convertir esta sección " +
                 "en el 'catch-all': ahí caen todos los items que no matcheen ninguna categoría " +
                 "de las otras secciones (incluidos los items sin categoría asignada). Como máximo " +
                 "tiene sentido tener UNA sección así — si dejás varias vacías, se usa la primera.")]
        public InventoryCategorySO category;

        [Tooltip("El Transform con el Layout Group (Grid/Vertical/Horizontal) donde se instancian los slots de esta sección.")]
        public Transform container;
    }

    [Header("Referencias")]
    [SerializeField] private GameObject panelRoot;      // el panel completo (se activa/desactiva)
    [SerializeField] private InventorySlotUI slotPrefab;
    [SerializeField] private Button toggleButton;

    [Header("Secciones")]
    [SerializeField] private List<InventorySection> sections = new List<InventorySection>();

    [Header("Input")]
    [SerializeField] private KeyCode toggleKey = KeyCode.Tab;

    private readonly List<InventorySlotUI> _spawnedSlots = new List<InventorySlotUI>();
    private bool _isOpen;

    private void Awake()
    {
        if (toggleButton != null) toggleButton.onClick.AddListener(TogglePanel);
        if (panelRoot != null) panelRoot.SetActive(false);

        // Chequeo de un error MUY común: si este script está en el mismo GameObject
        // que panelRoot, al cerrarse (SetActive(false)) se desactiva también a sí mismo,
        // y Update() deja de correr — la tecla nunca vuelve a registrarse para reabrir.
        // Solución: este script debe vivir en un objeto SEPARADO que se mantenga
        // siempre activo (ej: un "InventoryController" padre del Canvas), y panelRoot
        // debe ser una referencia a un hijo distinto que sí se oculta.
        if (panelRoot != null && panelRoot == gameObject)
        {
            Debug.LogError("[InventoryPanelUI] Este script está en el MISMO GameObject que 'panelRoot'. " +
                            "Al cerrarse el panel, el script se desactiva a sí mismo y la tecla de toggle deja de funcionar. " +
                            "Muévelo a un objeto padre separado que permanezca siempre activo.", this);
        }

        // Misma validación de antes, pero ahora por cada contenedor de sección: si
        // 'container' apunta a un asset de Project en vez de un objeto de la escena
        // (arrastraste el prefab en vez del contenedor real del Canvas), Unity tira
        // "Cannot instantiate objects with a parent which is persistent". Avisa apenas arranca.
        foreach (var section in sections)
        {
            if (section.container != null && section.container.gameObject.scene.name == null)
            {
                Debug.LogError($"[InventoryPanelUI] El contenedor de la sección '{section.label}' parece ser un asset de Project, no un objeto de la escena. " +
                                "Arrastra un Transform desde la Hierarchy (ej: el objeto con Layout Group dentro de tu Canvas), no desde la carpeta de Project.", this);
            }
        }
    }

    private void OnEnable()
    {
        EventBus.OnItemAdded += HandleInventoryChanged;
        EventBus.OnItemRemoved += HandleInventoryChanged;
    }

    private void OnDisable()
    {
        EventBus.OnItemAdded -= HandleInventoryChanged;
        EventBus.OnItemRemoved -= HandleInventoryChanged;

        if (_isOpen) // no dejar el cursor/personaje bloqueados si se desactiva con el panel abierto
        {
            _isOpen = false;
            GameplayInput.Pop();
        }
    }

    private void HandleInventoryChanged(ItemSO item, int newTotal) => RefreshSlots();

    private void Update()
    {
        if (!Input.GetKeyDown(toggleKey)) return;
        if (!_isOpen && GameplayInput.IsBlocked) return; // no abrir sobre la rueda, un diálogo, el teclado...
        TogglePanel();
    }

    public void TogglePanel()
    {
        _isOpen = !_isOpen;
        panelRoot?.SetActive(_isOpen);
        if (_isOpen) GameplayInput.Push(); else GameplayInput.Pop(); // cursor libre mientras está abierto
        EventBus.RaiseInventoryPanelToggled(_isOpen);

        if (_isOpen) RefreshSlots();

        // Sugerencia: pausar detección/tiempo mientras el inventario está abierto.
        // Time.timeScale = _isOpen ? 0f : 1f;
    }

    private void RefreshSlots()
    {
        foreach (var slot in _spawnedSlots)
            if (slot != null) Destroy(slot.gameObject);
        _spawnedSlots.Clear();

        foreach (var kvp in InventoryManager.Instance.Items)
        {
            ItemSO item = kvp.Key;
            int amount = kvp.Value;

            Transform targetContainer = FindContainerFor(item);
            if (targetContainer == null)
            {
                Debug.LogWarning($"[InventoryPanelUI] El item '{item.itemName}' no matchea ninguna sección configurada y no hay una sección 'catch-all' (con category vacía). No se va a mostrar en el panel.", this);
                continue;
            }

            var slotInstance = Instantiate(slotPrefab, targetContainer);
            slotInstance.Setup(item, amount);
            _spawnedSlots.Add(slotInstance);
        }
    }

    private Transform FindContainerFor(ItemSO item)
    {
        InventorySection catchAll = null;

        foreach (var section in sections)
        {
            if (section.category == null)
            {
                if (catchAll == null) catchAll = section; // si hay varias vacías, se usa la primera
                continue;
            }

            if (section.category == item.category)
                return section.container;
        }

        // Ninguna sección con categoría específica matcheó (o el item no tiene
        // categoría asignada): cae en la sección catch-all, si hay una configurada.
        return catchAll?.container;
    }
}
