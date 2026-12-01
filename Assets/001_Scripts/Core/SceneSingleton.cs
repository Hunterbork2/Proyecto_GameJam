using UnityEngine;


// Singleton de alcance de ESCENA (no usa DontDestroyOnLoad)
// que deben existir una vez por nivel y reiniciarse limpio en cada escena nueva:
// LevelManager, InventoryManager, CheckpointManager, UIManager, DialogueManager.

// Para managers que sí deben sobrevivir entre escenas (música continua, datos
// globales de la partida), usa Singleton<T> en vez de este.

public abstract class SceneSingleton<T> : MonoBehaviour where T : Component
{
    private static T _instance;// instancia única de la clase T
    public static T Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = FindFirstObjectByType<T>();// busca la primera instancia de T en la escena
            }
            return _instance;
        }
    }

    protected virtual void Awake()
    {
        if (_instance == null)
        {
            _instance = this as T; // asigna la instancia única a this
        }
        else if (_instance != this)
        {
            Destroy(gameObject);
        }
    }

    protected virtual void OnDestroy() 
    {
        if (_instance == this as T) // si la instancia que se está destruyendo es la misma que la instancia única
        {
            _instance = null;// reinicia la instancia única a null para que pueda ser creada de nuevo en la siguiente escena
        }
    }
}
