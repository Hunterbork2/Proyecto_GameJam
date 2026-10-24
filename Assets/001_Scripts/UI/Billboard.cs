using UnityEngine;

/// <summary>
/// Hace que un objeto (normalmente un Canvas World Space con un aviso como "[F] Tomar") mire siempre hacia
/// la cámara. Hacía falta poco con la cámara isométrica (fija: bastaba orientarlos una vez a mano), pero
/// con la cámara al hombro, que orbita, un cartel colocado de frente se vería de canto.
/// Ponlo en la raíz de cada promptRoot de WorldItemPickup, Checkpoint (interactPromptUI) y CodePuzzle.
/// </summary>
public class Billboard : MonoBehaviour
{
    [Tooltip("Si está tildado, solo gira sobre el eje vertical (el cartel se queda recto aunque la cámara mire desde arriba).")]
    [SerializeField] private bool yAxisOnly = false;

    private Transform _cam;

    private void LateUpdate()
    {
        if (_cam == null)
        {
            if (Camera.main == null) return;
            _cam = Camera.main.transform;
        }

        if (yAxisOnly)
        {
            Vector3 flatForward = Vector3.ProjectOnPlane(_cam.forward, Vector3.up);
            if (flatForward.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(flatForward);
        }
        else
        {
            // Misma orientación que la cámara: el cartel queda paralelo a la pantalla, sin deformarse.
            transform.rotation = _cam.rotation;
        }
    }
}
