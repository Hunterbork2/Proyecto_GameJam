using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Datos GLOBALES de la partida que deben sobrevivir entre escenas/niveles:
/// qué nivel toca cargar y estadísticas de la run completa (pistas halladas, puzzles resueltos).
/// </summary>
public class GameManager : Singleton<GameManager>
{
    [Header("Progreso de la partida")]
    [SerializeField] private int currentLevelIndex = 0;

    private int _totalCluesFound;
    private int _totalPuzzlesSolved;
    private int _totalLevelsCompleted;

    public int CurrentLevelIndex => currentLevelIndex;
    public int TotalCluesFound => _totalCluesFound;
    public int TotalPuzzlesSolved => _totalPuzzlesSolved;
    public int TotalLevelsCompleted => _totalLevelsCompleted;

    // Métodos con nombre (no lambdas) para poder desuscribirse de verdad en OnDisable.
    private void OnEnable()
    {
        EventBus.OnClueRevealed += HandleClueRevealed;
        EventBus.OnPuzzleSolved += HandlePuzzleSolved;
        EventBus.OnLevelCompleted += HandleLevelCompleted;
    }

    private void OnDisable()
    {
        EventBus.OnClueRevealed -= HandleClueRevealed;
        EventBus.OnPuzzleSolved -= HandlePuzzleSolved;
        EventBus.OnLevelCompleted -= HandleLevelCompleted;
    }

    private void HandleClueRevealed(string clueId) => _totalCluesFound++;
    private void HandlePuzzleSolved(string puzzleId) => _totalPuzzlesSolved++;
    private void HandleLevelCompleted() => _totalLevelsCompleted++;

    /// <summary>Llama a esto desde el botón "Siguiente Nivel" o al completar el LevelExit.</summary>
    public void LoadNextLevel()
    {
        currentLevelIndex++;
        SceneManager.LoadScene(currentLevelIndex);
    }

    public void RestartFromLevelOne()
    {
        currentLevelIndex = 0;
        _totalCluesFound = 0;
        _totalPuzzlesSolved = 0;
        _totalLevelsCompleted = 0;
        SceneManager.LoadScene(0);
    }

    public void LoadMainMenu()
    {
        SceneManager.LoadScene("MainMenu"); // ajusta el nombre de tu escena de menú
    }
}
