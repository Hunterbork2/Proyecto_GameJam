using UnityEngine;
using UnityEngine.SceneManagement;


// Datos GLOBALES de la partida que deben sobrevivir entre escenas/niveles:
// qué nivel toca cargar y estadísticas de la run completa (pistas halladas, puzzles resueltos).

public class GameManager : Singleton<GameManager>
{
    [Header("Escenas (por nombre; deben estar en Build Settings)")]
    [Tooltip("Escena del menú principal.")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";
    [Tooltip("Primer nivel de la partida (adonde vuelve 'Reiniciar partida'). Si hay un menú o una cinemática antes, ponlo: sin nombre se usa la escena 0 de Build Settings.")]
    [SerializeField] private string firstLevelSceneName = "";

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

    
    // Carga la escena SIGUIENTE en Build Settings a la actual. Funciona aunque delante haya un menú o una cinemática
    // (antes contaba "niveles" desde 0 y apuntaba a la escena equivocada). Si no hay más escenas, vuelve al menú.
    
    public void LoadNextLevel()
    {
        int next = SceneManager.GetActiveScene().buildIndex + 1;
        if (next >= SceneManager.sceneCountInBuildSettings)
        {
            LoadMainMenu(); // fin del juego
            return;
        }

        currentLevelIndex = next;
        SceneManager.LoadScene(next);
    }

    //Reinicia la partida desde el primer nivel (reinicia también las estadísticas)
    public void RestartFromLevelOne()
    {
        currentLevelIndex = 0;
        _totalCluesFound = 0;
        _totalPuzzlesSolved = 0;
        _totalLevelsCompleted = 0;

        if (!string.IsNullOrEmpty(firstLevelSceneName)) SceneManager.LoadScene(firstLevelSceneName);
        else SceneManager.LoadScene(0); // sin nombre configurado: la escena 0 de Build Settings (válido solo si tu primer nivel es la 0)
    }

    public void LoadMainMenu()
    {
        SceneManager.LoadScene(mainMenuSceneName);
    }
}
