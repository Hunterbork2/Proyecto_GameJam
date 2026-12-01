using UnityEngine;


// Singleton genérico persistente entre escenas.
// Si ya tienes tu propia clase Singleton<T> del RPG, usa esa y borra este archivo.

public abstract class Singleton<T> : MonoBehaviour where T : Component 
{
    private static T _instance;
    public static T Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = FindFirstObjectByType<T>();
                if (_instance == null)
                {
                    GameObject go = new GameObject(typeof(T).Name);
                    _instance = go.AddComponent<T>();
                }
            }
            return _instance;
        }
    }

    protected virtual void Awake()
    {
        if (_instance == null)
        {
            _instance = this as T;

            // DontDestroyOnLoad exige que el GameObject sea raíz (sin padre).
            // Si lo organizaste como hijo de un objeto vacío tipo "--- MANAGERS ---",
            // esto lo desancla automáticamente para evitar el error.
            if (transform.parent != null)
            {
                transform.SetParent(null);// desancla del padre para que DontDestroyOnLoad funcione
            }

            DontDestroyOnLoad(gameObject);
        }
        else if (_instance != this)
        {
            Destroy(gameObject);
        }
    }
}
