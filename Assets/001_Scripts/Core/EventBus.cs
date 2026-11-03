using System;
using UnityEngine;

/// <summary>
/// EventBus centralizado. Todos los sistemas (luz, puzzles, UI, managers) se
/// comunican a través de estos eventos en vez de referenciarse directamente.
/// </summary>
public static class EventBus
{
    // --- Luz / cabeza linterna ---
    public static event Action<LightModeSO> OnLightModeChanged;      // el jugador cambió de tipo de luz
    public static event Action<bool> OnLightToggled;                 // true = linterna encendida
    public static event Action<bool> OnHeadDetached;                 // true = la cabeza quedó suelta en el mundo
    public static event Action<bool> OnLightWheelToggled;            // true = rueda abierta (tiempo detenido)
    public static event Action<Illuminable, LightModeSO> OnIlluminated;   // un objeto/NPC pasó a estar ACTIVADO por la luz
    public static event Action<Illuminable> OnUnilluminated;              // dejó de estarlo
    public static event Action<CameraViewMode> OnCameraModeChanged;       // isométrica <-> al hombro
    public static event Action<float, float> OnFocusChargeChanged;        // carga actual (en barras), máximo de barras
    public static event Action OnFocusDepleted;                           // se vació el haz concentrado
    public static event Action<float> OnFocusRecharged;                   // se recargó (barras añadidas)
    public static event Action OnFocusDenied;                             // intentó concentrar sin carga

    public static void RaiseLightModeChanged(LightModeSO mode) => OnLightModeChanged?.Invoke(mode);
    public static void RaiseLightToggled(bool on) => OnLightToggled?.Invoke(on);
    public static void RaiseHeadDetached(bool detached) => OnHeadDetached?.Invoke(detached);
    public static void RaiseLightWheelToggled(bool open) => OnLightWheelToggled?.Invoke(open);
    public static void RaiseIlluminated(Illuminable obj, LightModeSO mode) => OnIlluminated?.Invoke(obj, mode);
    public static void RaiseUnilluminated(Illuminable obj) => OnUnilluminated?.Invoke(obj);
    public static void RaiseCameraModeChanged(CameraViewMode mode) => OnCameraModeChanged?.Invoke(mode);
    public static void RaiseFocusChargeChanged(float current, float max) => OnFocusChargeChanged?.Invoke(current, max);
    public static void RaiseFocusDepleted() => OnFocusDepleted?.Invoke();
    public static void RaiseFocusRecharged(float bars) => OnFocusRecharged?.Invoke(bars);
    public static void RaiseFocusDenied() => OnFocusDenied?.Invoke();

    // --- Pistas y puzzles ---
    public static event Action<string> OnClueRevealed;               // id de la pista
    public static event Action<string> OnPuzzleSolved;               // id del puzzle
    public static void RaiseClueRevealed(string clueId) => OnClueRevealed?.Invoke(clueId);
    public static void RaisePuzzleSolved(string puzzleId) => OnPuzzleSolved?.Invoke(puzzleId);

    // --- Nivel ---
    public static event Action OnLevelCompleted;
    public static event Action OnLevelRestarted;
    public static void RaiseLevelCompleted() => OnLevelCompleted?.Invoke();
    public static void RaiseLevelRestarted() => OnLevelRestarted?.Invoke();

    // --- Inventario ---
    public static event Action<ItemSO, int> OnItemAdded;     // item, cantidad total que quedó
    public static event Action<ItemSO, int> OnItemRemoved;   // item, cantidad total que quedó
    public static event Action<bool> OnInventoryPanelToggled; // true = abierto
    public static event Action<ItemSO> OnItemUsed;

    public static void RaiseItemAdded(ItemSO item, int newTotal) => OnItemAdded?.Invoke(item, newTotal);
    public static void RaiseItemRemoved(ItemSO item, int newTotal) => OnItemRemoved?.Invoke(item, newTotal);
    public static void RaiseInventoryPanelToggled(bool open) => OnInventoryPanelToggled?.Invoke(open);
    public static void RaiseItemUsed(ItemSO item) => OnItemUsed?.Invoke(item);

    // --- Diálogo ---
    public static event Action<DialogueSequenceSO> OnDialogueStarted;
    public static event Action<DialogueSequenceSO> OnDialogueEnded;
    public static void RaiseDialogueStarted(DialogueSequenceSO sequence) => OnDialogueStarted?.Invoke(sequence);
    public static void RaiseDialogueEnded(DialogueSequenceSO sequence) => OnDialogueEnded?.Invoke(sequence);

    /// <summary>
    /// Llamar en la carga de cada nivel para evitar listeners fantasma
    /// de objetos destruidos en el nivel anterior.
    /// </summary>
    public static void ClearAllListeners()
    {
        OnLightModeChanged = null;
        OnLightToggled = null;
        OnHeadDetached = null;
        OnLightWheelToggled = null;
        OnIlluminated = null;
        OnUnilluminated = null;
        OnCameraModeChanged = null;
        OnFocusChargeChanged = null;
        OnFocusDepleted = null;
        OnFocusRecharged = null;
        OnFocusDenied = null;
        OnClueRevealed = null;
        OnPuzzleSolved = null;
        OnLevelCompleted = null;
        OnLevelRestarted = null;
        OnItemAdded = null;
        OnItemRemoved = null;
        OnInventoryPanelToggled = null;
        OnItemUsed = null;
        OnDialogueStarted = null;
        OnDialogueEnded = null;
    }
}
