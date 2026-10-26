using UnityEngine;

/// <summary>Los dos modos de vista de la ÚNICA cámara del juego.</summary>
public enum CameraViewMode
{
    /// <summary>Vista isométrica fija desde arriba; el cursor está libre y la cabeza apunta hacia el mouse.</summary>
    Isometric,
    /// <summary>Tercera persona al hombro; el cursor se captura y la cabeza apunta a la cruz del centro.</summary>
    Shoulder,
}

/// <summary>
/// UNA sola cámara con dos perfiles (isométrico y al hombro) y una mezcla suave entre ellos (no hay cortes).
///
/// Por qué una cámara y no dos: con dos habría que cambiar el tag MainCamera y el AudioListener en cada cambio,
/// y todo lo que usa Camera.main (movimiento, apuntado de la cabeza, rueda, carteles) podría apuntar a la cámara
/// equivocada. Aquí se interpolan posición, rotación y FOV de la misma cámara, así que la transición es continua.
///
/// ISOMÉTRICO: ángulo fijo (Iso Yaw / Iso Pitch), seguimiento suave y ALTURA ajustable con la rueda del mouse
/// (entre Iso Min Height e Iso Max Height). Sube o baja la cámara manteniendo el ángulo.
/// Para el aspecto isométrico se usa perspectiva con FOV estrecho (la proyección ortográfica no se puede mezclar
/// con la de perspectiva sin un salto). Un FOV de 20–30 se ve casi plano.
///
/// AL HOMBRO: el mouse gira la cámara; está desplazada hacia un hombro (X cambia de hombro) y se acerca si hay una pared.
///
/// SETUP: este script en el objeto Camera (NO hijo del jugador); arrastra al jugador a 'Target'.
/// El componente Camera debe estar en Projection = Perspective (el script lo fuerza al iniciar).
///
/// Cursor: libre (visible) en isométrico, capturado al hombro, y siempre libre mientras GameplayInput.IsBlocked.
/// Corre antes que PlayerLightController ([DefaultExecutionOrder]) para que la cabeza apunte con la cámara ya actualizada.
/// </summary>
[RequireComponent(typeof(Camera))]
[DefaultExecutionOrder(50)]
public class ShoulderCameraController : MonoBehaviour
{
    [Header("Objetivo")]
    [SerializeField] private Transform target;
    [Tooltip("Punto de pivote sobre el target (aprox. a la altura del cuello/hombros).")]
    [SerializeField] private Vector3 pivotOffset = new Vector3(0f, 1.6f, 0f);

    [Header("Cambio de vista")]
    [SerializeField] private CameraViewMode startMode = CameraViewMode.Isometric;
    [SerializeField] private KeyCode toggleViewKey = KeyCode.V;
    [Tooltip("Segundos que dura la transición entre vistas.")]
    [SerializeField, Min(0.05f)] private float transitionDuration = 0.6f;

    [Header("Perfil ISOMÉTRICO")]
    [Tooltip("Giro horizontal fijo de la cámara (45 = clásico).")]
    [SerializeField] private float isoYaw = 45f;
    [Tooltip("Inclinación hacia abajo (35 ≈ isométrico clásico).")]
    [SerializeField, Range(10f, 80f)] private float isoPitch = 35f;
    [Tooltip("FOV estrecho = aspecto más plano/isométrico.")]
    [SerializeField, Range(10f, 90f)] private float isoFov = 28f;
    [Tooltip("Altura inicial de la cámara sobre el pivote (metros).")]
    [SerializeField, Min(1f)] private float isoHeight = 10f;
    [SerializeField, Min(1f)] private float isoMinHeight = 5f;
    [SerializeField, Min(1f)] private float isoMaxHeight = 18f;
    [Tooltip("Cuánto cambia la altura por cada paso de la rueda del mouse.")]
    [SerializeField, Min(0.1f)] private float isoHeightStep = 1f;
    [Tooltip("Si está tildado, la rueda del mouse sube/baja la cámara en isométrico (y deja de cambiar de luz en ese modo).")]
    [SerializeField] private bool isoScrollAdjustsHeight = true;
    [SerializeField] private float isoHeightSmoothing = 8f;
    [Tooltip("Qué tan rápido sigue la cámara al jugador (más alto = más pegada).")]
    [SerializeField] private float isoFollowSpeed = 8f;
    [Tooltip("Si está tildado, la cámara isométrica también se acerca cuando una pared se interpone (normalmente NO: en isométrico se desvanecen las paredes con WallFadeSystem).")]
    [SerializeField] private bool isoUsesCollision = false;
    [Tooltip("Cursor en isométrico: Confined lo mantiene dentro de la ventana.")]
    [SerializeField] private CursorLockMode isoCursorMode = CursorLockMode.Confined;

    [Header("Perfil AL HOMBRO")]
    [Tooltip("Cuánto se desplaza la cámara hacia el costado (metros). Positivo = hombro derecho.")]
    [SerializeField] private float shoulderOffset = 0.7f;
    [Tooltip("Distancia detrás del jugador (metros).")]
    [SerializeField] private float distance = 3f;
    [SerializeField, Range(30f, 100f)] private float shoulderFov = 60f;
    [Tooltip("Inclinación con la que empieza al pasar a esta vista.")]
    [SerializeField] private float shoulderStartPitch = 12f;
    [Tooltip("Cambia de hombro (izquierdo <-> derecho).")]
    [SerializeField] private KeyCode swapShoulderKey = KeyCode.X;
    [SerializeField] private float shoulderSwapSpeed = 8f;

    [Header("Mirada con mouse (al hombro)")]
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
    [Tooltip("Dibuja pivote, hombro, distancia y radio de colisión (naranja = isométrica, blanco = al hombro).")]
    [SerializeField] private bool drawGizmos = true;

    private Camera _cam;
    private CameraViewMode _targetMode;
    private float _blend;            // 0 = isométrico, 1 = al hombro
    private float _yaw;
    private float _pitch;
    private float _shoulderSign = 1f;
    private float _currentShoulder;
    private float _currentDistance;
    private bool _wasHit;
    private float _isoHeightTarget;
    private float _isoHeightCurrent;
    private Vector3 _isoPivot;
    private float _lastYaw;
    private float _lastPitch;

    /// <summary>Vista a la que se está yendo (o en la que está).</summary>
    public CameraViewMode Mode => _targetMode;
    public bool IsTransitioning => !Mathf.Approximately(_blend, _targetMode == CameraViewMode.Shoulder ? 1f : 0f);
    /// <summary>Giro horizontal actual de la cámara (grados).</summary>
    public float Yaw => _lastYaw;
    public float Pitch => _lastPitch;
    /// <summary>true en isométrico: la cabeza apunta hacia el cursor en vez de a la cruz del centro.</summary>
    public bool IsAimingWithMouse => _targetMode == CameraViewMode.Isometric;
    /// <summary>true cuando la rueda del mouse la está usando la cámara (altura isométrica), para que no cambie también de luz.</summary>
    public bool UsesScrollWheel => _targetMode == CameraViewMode.Isometric && isoScrollAdjustsHeight;

    private void Awake()
    {
        _cam = GetComponent<Camera>();
        if (_cam.orthographic) _cam.orthographic = false; // se mezcla con FOV; la ortográfica no se puede interpolar
    }

    private void Start()
    {
        _targetMode = startMode;
        _blend = startMode == CameraViewMode.Shoulder ? 1f : 0f;
        _yaw = target != null ? target.eulerAngles.y : isoYaw;
        _pitch = shoulderStartPitch;
        _currentShoulder = shoulderOffset;
        _currentDistance = distance;
        _isoHeightTarget = _isoHeightCurrent = Mathf.Clamp(isoHeight, isoMinHeight, isoMaxHeight);
        if (target != null) _isoPivot = target.position + pivotOffset;
    }

    public void ToggleMode()
    {
        SetMode(_targetMode == CameraViewMode.Isometric ? CameraViewMode.Shoulder : CameraViewMode.Isometric);
    }

    public void SetMode(CameraViewMode mode)
    {
        if (mode == _targetMode) return;

        if (mode == CameraViewMode.Shoulder && _blend < 0.01f)
        {
            // Arranca desde donde estaba la vista isométrica para que no haya salto.
            _yaw = isoYaw;
            _pitch = shoulderStartPitch;
        }

        _targetMode = mode;
        EventBus.RaiseCameraModeChanged(mode);
    }

    private void LateUpdate()
    {
        if (target == null) return;

        bool blocked = GameplayInput.IsBlocked;
        float dt = Time.unscaledDeltaTime;

        HandleCursor(blocked);

        if (!blocked)
        {
            if (Input.GetKeyDown(toggleViewKey)) ToggleMode();

            if (_targetMode == CameraViewMode.Shoulder)
            {
                _yaw += Input.GetAxis("Mouse X") * sensitivityX;
                _pitch += Input.GetAxis("Mouse Y") * sensitivityY * (invertY ? 1f : -1f);
                _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);

                if (Input.GetKeyDown(swapShoulderKey)) _shoulderSign = -_shoulderSign;
            }
            else if (isoScrollAdjustsHeight)
            {
                float scroll = Input.mouseScrollDelta.y;
                if (Mathf.Abs(scroll) > 0.01f)
                    _isoHeightTarget = Mathf.Clamp(_isoHeightTarget - scroll * isoHeightStep, isoMinHeight, isoMaxHeight);
            }
        }

        // --- mezcla entre vistas ---
        float blendGoal = _targetMode == CameraViewMode.Shoulder ? 1f : 0f;
        _blend = Mathf.MoveTowards(_blend, blendGoal, dt / transitionDuration);
        float t = Mathf.SmoothStep(0f, 1f, _blend);

        _isoHeightCurrent = Mathf.Lerp(_isoHeightCurrent, _isoHeightTarget, 1f - Mathf.Exp(-isoHeightSmoothing * dt));
        _currentShoulder = Mathf.Lerp(_currentShoulder, _shoulderSign * shoulderOffset, 1f - Mathf.Exp(-shoulderSwapSpeed * dt));

        Vector3 desiredPivot = target.position + pivotOffset;
        _isoPivot = Vector3.Lerp(_isoPivot, desiredPivot, 1f - Mathf.Exp(-isoFollowSpeed * dt));
        Vector3 pivot = Vector3.Lerp(_isoPivot, desiredPivot, t);

        float yaw = Mathf.LerpAngle(isoYaw, _yaw, t);
        float pitch = Mathf.Lerp(isoPitch, _pitch, t);
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 back = rotation * Vector3.back;

        // Distancia deseada: en isométrico sale de la ALTURA (misma diagonal, distinta altura).
        float isoDistance = _isoHeightCurrent / Mathf.Max(0.05f, Mathf.Sin(isoPitch * Mathf.Deg2Rad));
        float desiredDistance = Mathf.Lerp(isoDistance, distance, t);

        bool useCollision = _targetMode == CameraViewMode.Shoulder || isoUsesCollision;

        // Desplazamiento lateral (solo existe al hombro): si hay una pared pegada, el hombro se acerca al cuerpo.
        float sideSigned = _currentShoulder * t;
        float sideLen = Mathf.Abs(sideSigned);
        Vector3 sideDir = rotation * Vector3.right * (sideSigned >= 0f ? 1f : -1f);
        if (useCollision && sideLen > 0.01f &&
            Physics.SphereCast(pivot, collisionRadius, sideDir, out RaycastHit sideHit, sideLen,
                collisionMask, QueryTriggerInteraction.Ignore))
        {
            sideLen = Mathf.Max(0f, sideHit.distance);
        }
        Vector3 shoulderPoint = pivot + sideDir * sideLen;

        // Colisión hacia atrás: se acerca al instante, se aleja suave al despejarse.
        float allowed = desiredDistance;
        bool hit = false;
        if (useCollision &&
            Physics.SphereCast(shoulderPoint, collisionRadius, back, out RaycastHit hitInfo, desiredDistance,
                collisionMask, QueryTriggerInteraction.Ignore))
        {
            hit = true;
            allowed = Mathf.Max(minDistance, hitInfo.distance);
        }

        if (allowed < _currentDistance || !_wasHit)
            _currentDistance = allowed;
        else
            _currentDistance = Mathf.Lerp(_currentDistance, allowed, 1f - Mathf.Exp(-distanceRecoverSpeed * dt));
        _wasHit = hit;

        transform.SetPositionAndRotation(shoulderPoint + back * _currentDistance, rotation);
        _cam.fieldOfView = Mathf.Lerp(isoFov, shoulderFov, t);

        _lastYaw = yaw;
        _lastPitch = pitch;
    }

    private void HandleCursor(bool blocked)
    {
        if (!manageCursor) return;

        if (blocked)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else if (_targetMode == CameraViewMode.Shoulder)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else
        {
            Cursor.lockState = isoCursorMode;
            Cursor.visible = true;
        }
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
        _isoPivot = target.position + pivotOffset;
    }

    private void OnDrawGizmos()
    {
        if (!drawGizmos || target == null) return;

        Vector3 pivot = target.position + pivotOffset;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(pivot, 0.12f);
        GizmoDraw.Label(pivot + Vector3.up * 0.2f, "Pivote cámara", Color.yellow);

        // --- Isométrico (naranja): posición con la altura actual y los límites min/max ---
        Quaternion isoRot = Quaternion.Euler(isoPitch, isoYaw, 0f);
        Vector3 isoBack = isoRot * Vector3.back;
        float sin = Mathf.Max(0.05f, Mathf.Sin(isoPitch * Mathf.Deg2Rad));
        float h = Application.isPlaying ? _isoHeightCurrent : Mathf.Clamp(isoHeight, isoMinHeight, isoMaxHeight);
        Color orange = new Color(1f, 0.6f, 0.15f);
        Gizmos.color = orange;
        Vector3 isoPos = pivot + isoBack * (h / sin);
        Gizmos.DrawLine(pivot, isoPos);
        Gizmos.DrawWireSphere(isoPos, 0.3f);
        Gizmos.DrawLine(pivot + isoBack * (isoMinHeight / sin), pivot + isoBack * (isoMaxHeight / sin));
        GizmoDraw.Label(isoPos + Vector3.up * 0.4f, $"Isométrica: altura {h:0.#} m ({isoMinHeight:0.#}–{isoMaxHeight:0.#})", orange);

        // --- Al hombro (blanco / cian / rojo) ---
        float yaw = Application.isPlaying ? _yaw : target.eulerAngles.y;
        float pitch = Application.isPlaying ? _pitch : shoulderStartPitch;
        float shoulder = Application.isPlaying ? _currentShoulder : shoulderOffset;

        Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 shoulderPoint = pivot + rot * Vector3.right * shoulder;
        Vector3 back = rot * Vector3.back;
        Vector3 ideal = shoulderPoint + back * distance;
        Vector3 closest = shoulderPoint + back * minDistance;

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(pivot, shoulderPoint);
        Gizmos.DrawWireSphere(shoulderPoint, collisionRadius * 0.5f);

        Gizmos.color = Color.white;
        Gizmos.DrawLine(shoulderPoint, ideal);
        Gizmos.DrawWireSphere(ideal, collisionRadius);
        GizmoDraw.Label(ideal + Vector3.up * 0.3f, $"Al hombro: {distance:0.#} m · colisión r={collisionRadius:0.##}", Color.white);

        Gizmos.color = new Color(1f, 0.3f, 0.3f);
        Gizmos.DrawWireSphere(closest, collisionRadius * 0.6f);
    }
}
