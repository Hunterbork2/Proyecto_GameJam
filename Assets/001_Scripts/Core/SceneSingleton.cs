using UnityEngine;

/// <summary>
/// Singleton de alcance de ESCENA (no usa DontDestroyOnLoad). Úsalo para managers
/// que deben existir una vez por nivel y reiniciarse limpio en cada escena nueva:
/// LevelManager, InventoryManager, CheckpointManager, UIManager, DialogueManager.
///
/// Para managers que sí deben sobrevivir entre escenas (música continua, datos
/// globales de la partida), usa Singleton<T> en vez de este.
/// </summary>
public abstract class SceneSingleton<T> : MonoBehaviour where T : Component
{
    private static T _instance;
    public static T Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = FindFirstObjectByType<T>();
            }
            return _instance;
        }
    }

    protected virtual void Awake()
    {
        if (_instance == null)
        {
            _instance = this as T;
        }
        else if (_instance != this)
        {
            Destroy(gameObject);
        }
    }

    protected virtual void OnDestroy()
    {
        if (_instance == this as T)
        {
            _instance = null;
        }
    }
}
