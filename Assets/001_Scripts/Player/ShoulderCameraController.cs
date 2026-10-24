using UnityEngine;

/// <summary>
/// Cámara en TERCERA PERSONA AL HOMBRO (reemplaza a la cámara isométrica y a la primera persona).
/// El mouse gira la cámara alrededor del jugador; la cámara queda desplazada hacia un hombro para que
/// la mira (centro de la pantalla) no quede tapada por el cuerpo — es hacia ahí donde apunta la
/// cabeza linterna. Si hay una pared detrás, la cámara se acerca en vez de atravesarla.
///
/// SETUP: pon este script en el objeto Camera (NO como hijo del jugador) y arrastra al jugador a 'target'.
/// IMPORTANTE (viene de la cámara isométrica): en el componente Camera, Projection debe ser PERSPECTIVE
/// (la isométrica era Orthographic). Este script fija la posición Y la rotación cada frame, así que
/// el ángulo (30, 45, 0) que tenía puesto a mano ya no cuenta.
///
/// Cursor: se captura (oculto y centrado) mientras juegas, y se libera solo cuando
/// GameplayInput.IsBlocked es true (rueda de luces, teclado del código, inventario, diálogos...).
/// Corre antes que PlayerLightController ([DefaultExecutionOrder]) para que la cabeza apunte con la
/// orientación de cámara de este mismo frame.
/// </summary>
[DefaultExecutionOrder(50)]
public class ShoulderCameraController : MonoBehaviour
{
    [Header("Objetivo")]
    [SerializeField] private Transform target;
    [Tooltip("Punto de pivote sobre el target (aprox. a la altura del cuello/hombros).")]
    [SerializeField] private Vector3 pivotOffset = new Vector3(0f, 1.6f, 0f);

    [Header("Encuadre al hombro")]
    [Tooltip("Cuánto se desplaza la cámara hacia el costado (metros). Positivo = hombro derecho.")]
    [SerializeField] private float shoulderOffset = 0.7f;
    [Tooltip("Distancia detrás del jugador (metros).")]
    [SerializeField] private float distance = 3f;
    [Tooltip("Cambia de hombro (izquierdo <-> derecho).")]
    [SerializeField] private KeyCode swapShoulderKey = KeyCode.X;
    [SerializeField] private float shoulderSwapSpeed = 8f;

    [Header("Mirada con mouse")]
    [SerializeField] private float sensitivityX = 3f;
    [SerializeField] private float sensitivityY = 2f;
    [SerializeField] private float minPitch = -35f;
    [SerializeField] private float maxPitch = 60f;
    [SerializeField] private bool invertY = false;

    [Header("Colisión con el escenario")]
    [Tooltip("Qué layers empujan la cámara hacia adelante (paredes, suelo). EXCLUYE al Player y a la cabeza.")]
    [SerializeField] private LayerMask collisionMask = ~0;
    [SerializeField] private float collisionRadius = 0.25f;
    [SerializeField] private float minDistance = 0.6f;
    [Tooltip("Qué tan rápido vuelve a alejarse al despejarse la pared (al acercarse es instantáneo).")]
    [SerializeField] private float distanceRecoverSpeed = 6f;

    [Header("Cursor")]
    [SerializeField] private bool manageCursor = true;

    [Header("Gizmos")]
    [Tooltip("Dibuja el pivote, el hombro, la distancia y el radio de colisión de la cámara. Se ve aunque la cámara no esté seleccionada.")]
    [SerializeField] private bool drawGizmos = true;

    private float _yaw;
    private float _pitch = 12f;
    private float _shoulderSign = 1f;
    private float _currentShoulder;
    private float _currentDistance;

    /// <summary>Giro horizontal actual de la cámara (grados).</summary>
    public float Yaw => _yaw;
    public float Pitch => _pitch;

    private void Start()
    {
        _currentDistance = distance;
        _currentShoulder = shoulderOffset;
        if (target != null) _yaw = target.eulerAngles.y;
    }

    private void LateUpdate()
    {
        if (target == null) return;

        bool blocked = GameplayInput.IsBlocked;

        if (manageCursor)
        {
            Cursor.lockState = blocked ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = blocked;
        }

        if (!blocked)
        {
            _yaw += Input.GetAxis("Mouse X") * sensitivityX;
            _pitch += Input.GetAxis("Mouse Y") * sensitivityY * (invertY ? 1f : -1f);
            _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);

            if (Input.GetKeyDown(swapShoulderKey)) _shoulderSign = -_shoulderSign;
        }

        _currentShoulder = Mathf.Lerp(_currentShoulder, _shoulderSign * shoulderOffset,
            1f - Mathf.Exp(-shoulderSwapSpeed * Time.unscaledDeltaTime));

        Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        Vector3 pivot = target.position + pivotOffset;

        // Primero el desplazamiento lateral: si hay una pared pegada al hombro, el punto del hombro se
        // acerca al cuerpo en vez de quedar dentro de la pared (de ahí saldría el rayo hacia atrás).
        Vector3 sideDir = rotation * Vector3.right * Mathf.Sign(_currentShoulder == 0f ? 1f : _currentShoulder);
        float sideLen = Mathf.Abs(_currentShoulder);
        if (sideLen > 0.01f &&
            Physics.SphereCast(pivot, collisionRadius, sideDir, out RaycastHit sideHit, sideLen,
                collisionMask, QueryTriggerInteraction.Ignore))
        {
            sideLen = Mathf.Max(0f, sideHit.distance);
        }

        // Origen del "rayo de la cámara": el hombro, no el centro del cuerpo.
        Vector3 shoulderPoint = pivot + sideDir * sideLen;
        Vector3 backDir = rotation * Vector3.back;

        // Colisión: se acerca al instante si hay algo detrás, y se aleja suave cuando se despeja.
        float allowed = distance;
        if (Physics.SphereCast(shoulderPoint, collisionRadius, backDir, out RaycastHit hit,
                distance, collisionMask, QueryTriggerInteraction.Ignore))
        {
            allowed = Mathf.Max(minDistance, hit.distance);
        }

        _currentDistance = allowed < _currentDistance
            ? allowed
            : Mathf.Lerp(_currentDistance, allowed, 1f - Mathf.Exp(-distanceRecoverSpeed * Time.unscaledDeltaTime));

        transform.SetPositionAndRotation(shoulderPoint + backDir * _currentDistance, rotation);
    }

    // Al salir del nivel (volver al menú) o desactivar la cámara, el cursor no debe quedarse capturado.
    private void OnDisable()
    {
        if (!manageCursor) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    /// <summary>Recoloca la cámara detrás del jugador (ej: tras un respawn o una cinemática).</summary>
    public void SnapBehindTarget()
    {
        if (target == null) return;
        _yaw = target.eulerAngles.y;
        _currentDistance = distance;
    }

    private void OnDrawGizmos()
    {
        if (!drawGizmos || target == null) return;

        // En Play usa los valores reales; en el Editor, una vista previa detrás del jugador.
        float yaw = Application.isPlaying ? _yaw : target.eulerAngles.y;
        float pitch = Application.isPlaying ? _pitch : 12f;
        float shoulder = Application.isPlaying ? _currentShoulder : shoulderOffset;

        Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 pivot = target.position + pivotOffset;
        Vector3 shoulderPoint = pivot + rot * Vector3.right * shoulder;
        Vector3 back = rot * Vector3.back;
        Vector3 ideal = shoulderPoint + back * distance;
        Vector3 closest = shoulderPoint + back * minDistance;

        // Amarillo: pivote.  Cian: desplazamiento al hombro.  Blanco: distancia y esfera de colisión.  Rojo: distancia mínima.
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(pivot, 0.12f);
        GizmoDraw.Label(pivot + Vector3.up * 0.2f, "Pivote cámara", Color.yellow);

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(pivot, shoulderPoint);
        Gizmos.DrawWireSphere(shoulderPoint, collisionRadius * 0.5f);

        Gizmos.color = Color.white;
        Gizmos.DrawLine(shoulderPoint, ideal);
        Gizmos.DrawWireSphere(ideal, collisionRadius);
        GizmoDraw.Label(ideal + Vector3.up * 0.3f, $"Distancia {distance:0.#} m · colisión r={collisionRadius:0.##}", Color.white);

        Gizmos.color = new Color(1f, 0.3f, 0.3f);
        Gizmos.DrawWireSphere(closest, collisionRadius * 0.6f);
    }
}
