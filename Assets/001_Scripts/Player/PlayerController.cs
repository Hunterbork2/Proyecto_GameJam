using System.Collections.Generic;
using UnityEngine;

public enum PlayerMoveState { Idle, Walk, Crouch, CrouchWalk, Run }


// Controlador de movimiento en tercera persona (cámara al hombro). Conecta input ->
// CharacterController y -> Animator.

// Movimiento: WASD RELATIVO A LA CÁMARA (W = hacia donde mira la cámara en el plano del suelo).
// El personaje rota visualmente hacia donde camina. La CABEZA linterna apunta aparte, a donde
// mira la mira de la cámara (ver PlayerLightController), así puedes caminar en una dirección
// e iluminar otra.

// PARÁMETROS DEL ANIMATOR (todos opcionales: si no existen, simplemente se ignoran):
//   Bool  "IsMoving"            true mientras se desplaza
//   Bool  "IsCrouching"         true mientras se mantiene la tecla de agachado
//   Float "Speed"               0 / 0.5 / 1 (para un Blend Tree)
//   Float "MoveSpeedMultiplier" 1 normal, sube al correr (conéctalo al 'Speed' del estado Walk)
//   Trigger "PickUpObject"      lo dispara WorldItemPickup.Collect()
//   Trigger "DropHead"          lo dispara PlayerLightController al soltar la cabeza
//   Trigger "AttachHead"        lo dispara PlayerLightController al recogerla

// VISTA ISOMÉTRICA: con 'Face Aim In Isometric' el personaje gira hacia donde apunta la luz (el cursor del mouse), sea cual sea su dirección de
// movimiento. Solo en isométrica: en la vista al hombro sigue mandando 'Body Facing'. Gira el objeto raíz (no solo el modelo).

//Hacia dónde mira el CUERPO del personaje
public enum BodyFacing
{
    //Gira hacia donde camina (clásico de exploración; con tu clip de Walk hacia adelante se ve natural)
    MovementDirection,
    //Siempre mira hacia donde mira la cámara (estilo shooter al hombro). Caminar de lado/atrás es "strafe": necesita clips de strafe para verse bien
    CameraDirection,
}

[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [Header("Velocidades")]
    [SerializeField] private float walkSpeed = 3.5f;
    [SerializeField] private float crouchSpeed = 1.8f;
    [SerializeField] private float runSpeed = 6.5f;

    [Header("Salto")]
    [SerializeField] private bool canJump = true;
    [SerializeField] private KeyCode jumpKey = KeyCode.Space;
    [Tooltip("Altura máxima del salto en metros (se ve como una esfera en el Gizmo al seleccionar al jugador).")]
    [SerializeField, Min(0.1f)] private float jumpHeight = 1.2f;
    [Tooltip("Multiplica la gravedad (1 = la de Physics). Más alto = saltos más 'pesados' y rápidos.")]
    [SerializeField, Min(0.1f)] private float gravityMultiplier = 1f;
    [Tooltip("Segundos tras salir de un borde en los que todavía se puede saltar (evita 'no me dejó saltar' por un frame).")]
    [SerializeField, Min(0f)] private float coyoteTime = 0.12f;
    [Tooltip("Si pulsas saltar justo ANTES de aterrizar, el salto se guarda estos segundos y se hace al tocar el suelo.")]
    [SerializeField, Min(0f)] private float jumpBufferTime = 0.12f;
    [Tooltip("Velocidad horizontal en el aire respecto a la del suelo (1 = igual, 0.5 = la mitad).")]
    [SerializeField, Range(0f, 1f)] private float airControl = 1f;
    [SerializeField] private bool canJumpWhileCrouching = false;

    [Header("Animación")]
    [Tooltip("Cuánto más rápido se reproduce el clip de Walk mientras corre (ver 'MoveSpeedMultiplier' en el comentario de arriba). No tiene efecto si no conectaste ese parámetro al estado 'Walk' en el Animator.")]
    [SerializeField] private float runAnimSpeedMultiplier = 1.5f;

    [Header("Rotación")]
    [Tooltip("MovementDirection: el cuerpo gira hacia donde caminas (la cabeza apunta libre a la mira). CameraDirection: el cuerpo siempre mira donde la cámara.")]
    [SerializeField] private BodyFacing bodyFacing = BodyFacing.MovementDirection;
    [SerializeField] private float rotationSmoothing = 12f;

    [Header("Rotación en vista isométrica")]
    [Tooltip("SOLO en la vista isométrica: el personaje gira hacia donde apunta la luz (el cursor), aunque camine en otra dirección. En la vista al hombro no cambia nada (sigue 'Body Facing').")]
    [SerializeField] private bool faceAimInIsometric = true;
    [Tooltip("Qué tan rápido gira hacia el cursor (más alto = más pegado al mouse).")]
    [SerializeField, Min(0.1f)] private float isoFacingSmoothing = 15f;
    [Tooltip("Altura sobre los pies del plano con el que se cruza el rayo del mouse. Pon el MISMO valor que 'Iso Aim Height' del PlayerLightController para que el cuerpo y la luz apunten exactamente al mismo punto.")]
    [SerializeField, Min(0f)] private float isoAimHeight = 1f;
    [Tooltip("Si el cursor está a menos de esta distancia (metros) del personaje, no gira (evita que se voltee de golpe al pasar el mouse por encima de él).")]
    [SerializeField, Min(0f)] private float isoAimDeadZone = 0.3f;

    [Header("Input")]
    [SerializeField] private KeyCode crouchKey = KeyCode.LeftControl;
    [SerializeField] private KeyCode runKey = KeyCode.LeftShift;

    [Header("Referencias")]
    [SerializeField] private Animator animator;
    [Tooltip("Transform de la cámara que define 'adelante'. Si lo dejas vacío usa Camera.main.")]
    [SerializeField] private Transform cameraTransform;
    [Tooltip("La cámara de dos vistas (para saber si estamos en isométrica). Si lo dejas vacío se busca en la cámara.")]
    [SerializeField] private ShoulderCameraController cameraController;

    private CharacterController _controller;
    private PlayerMoveState _currentState = PlayerMoveState.Idle;
    private Vector3 _velocity;
    private bool _isCrouching;
    private bool _isRunning;
    private float _coyoteTimer;
    private float _jumpBufferTimer;
    private HashSet<int> _animatorParamHashes;
    private Camera _camera;

    private static readonly int SpeedParam = Animator.StringToHash("Speed");
    private static readonly int IsMovingParam = Animator.StringToHash("IsMoving");
    private static readonly int IsCrouchingParam = Animator.StringToHash("IsCrouching");
    private static readonly int MoveSpeedMultiplierParam = Animator.StringToHash("MoveSpeedMultiplier");
    private static readonly int IsGroundedParam = Animator.StringToHash("IsGrounded");
    private static readonly int JumpTrigger = Animator.StringToHash("Jump");
    private static readonly int PickUpObjectTrigger = Animator.StringToHash("PickUpObject");
    private static readonly int DropHeadTrigger = Animator.StringToHash("DropHead");
    private static readonly int AttachHeadTrigger = Animator.StringToHash("AttachHead");

    public bool IsGrounded => _controller != null && _controller.isGrounded;

    //True si el cuerpo siempre mira hacia donde mira la cámara (ver BodyFacing)
    public bool FacesCamera => bodyFacing == BodyFacing.CameraDirection;

    private void Awake()
    {
        _controller = GetComponent<CharacterController>();
        ResolveCamera();
        CacheAnimatorParams();
    }

    // Si la cámara no existía todavía en Awake (o Camera.main devolvió null), el movimiento caería
    // silenciosamente a ejes de mundo y WASD "no coincidiría" con la pantalla. Se reintenta cada frame.
    private void ResolveCamera()
    {
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;

        if (cameraTransform != null)
        {
            if (_camera == null) _camera = cameraTransform.GetComponent<Camera>();
            if (cameraController == null) cameraController = cameraTransform.GetComponent<ShoulderCameraController>();
        }
    }

    // Unity tira una excepción (no solo un warning) si le mandás SetFloat/SetBool/
    // SetTrigger a un parámetro que no creaste en el Animator Controller. Para no
    // depender de que hayas armado TODOS los parámetros opcionales (ej:
    // MoveSpeedMultiplier), se cachea una sola vez cuáles existen de verdad, y
    // HasParam() se usa antes de cada llamada.
    private void CacheAnimatorParams()
    {
        _animatorParamHashes = new HashSet<int>();
        if (animator == null) return;
        foreach (var p in animator.parameters)
            _animatorParamHashes.Add(p.nameHash);
    }

    private bool HasParam(int hash) => _animatorParamHashes != null && _animatorParamHashes.Contains(hash);

    private void Update()
    {
        HandleInputState();
        HandleMovement();
        UpdateAnimator();
    }

    // Si un diálogo/menú desactiva este componente a mitad de un paso, el Animator se
    // quedaría con IsMoving = true (personaje "patinando" en pose de caminar).
    private void OnDisable()
    {
        if (animator == null || _animatorParamHashes == null) return;
        if (HasParam(IsMovingParam)) animator.SetBool(IsMovingParam, false);
        if (HasParam(SpeedParam)) animator.SetFloat(SpeedParam, 0f);
    }

    private void HandleInputState()
    {
        bool blocked = GameplayInput.IsBlocked;
        _isCrouching = !blocked && Input.GetKey(crouchKey);
        _isRunning = !blocked && Input.GetKey(runKey) && !_isCrouching;
    }

    private void HandleMovement()
    {
        ResolveCamera();// reintenta si la cámara no estaba lista en Awake
        bool blocked = GameplayInput.IsBlocked;// bloquea todo el movimiento y salto si un diálogo/menú está activo
        float h = blocked ? 0f : Input.GetAxisRaw("Horizontal");// -1 = izquierda, 1 = derecha
        float v = blocked ? 0f : Input.GetAxisRaw("Vertical");// -1 = atrás, 1 = adelante
        Vector3 inputDir = new Vector3(h, 0f, v);// sin normalizar: permite detectar si el jugador está pulsando una dirección aunque no se mueva (ej: pared delante)
        inputDir = Vector3.ClampMagnitude(inputDir, 1f);// evita que diagonal sea más rápido que recto

        bool isMoving = inputDir.sqrMagnitude > 0.01f;// si el jugador está pulsando alguna dirección (aunque no se mueva por un obstáculo)

        // Determinar estado de movimiento actual
        if (!isMoving)
        {
            _currentState = _isCrouching ? PlayerMoveState.Crouch : PlayerMoveState.Idle;// si no se mueve, el estado es Idle o Crouch según la tecla de agachado
        }
        else if (_isCrouching)
        {
            _currentState = PlayerMoveState.CrouchWalk;// si se mueve y está agachado, el estado es CrouchWalk
        }
        else if (_isRunning)
        {
            _currentState = PlayerMoveState.Run;// si se mueve y está corriendo, el estado es Run
        }
        else
        {
            _currentState = PlayerMoveState.Walk;// si se mueve y no está corriendo ni agachado, el estado es Walk
        }

        float currentSpeed = _currentState switch// velocidad según el estado de movimiento
        {
            PlayerMoveState.CrouchWalk => crouchSpeed,// agachado caminando
            PlayerMoveState.Run => runSpeed,
            PlayerMoveState.Walk => walkSpeed,
            _ => 0f,
        };

        // WASD relativo a la cámara: W = hacia donde mira la cámara (proyectado al suelo).
        Vector3 moveDirection;
        if (cameraTransform != null)// si hay cámara, proyecta el input a los ejes de la cámara
        {
            Vector3 camForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;// proyección al plano horizontal
            Vector3 camRight = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
            moveDirection = camRight * inputDir.x + camForward * inputDir.z;// ejes de la cámara
        }
        else
        {
            moveDirection = new Vector3(inputDir.x, 0f, inputDir.z); // sin cámara: ejes de mundo
        }

        bool grounded = _controller.isGrounded;// true si el CharacterController está tocando el suelo
        float horizontalScale = grounded ? 1f : airControl;// escala de velocidad horizontal en el aire (0 = sin control, 1 = igual que en el suelo)
        _controller.Move(moveDirection.normalized * currentSpeed * horizontalScale * Time.deltaTime);// mueve el CharacterController según la dirección y velocidad calculadas

        //Salto: con "coyote time" (margen tras salir de un borde) y "jump buffer" (pulsar justo antes de aterrizar)
        _coyoteTimer = grounded ? coyoteTime : _coyoteTimer - Time.deltaTime;
        if (!blocked && Input.GetKeyDown(jumpKey)) _jumpBufferTimer = jumpBufferTime;
        else _jumpBufferTimer -= Time.deltaTime;

        // Gravedad simple para que el CharacterController se mantenga pegado al suelo
        if (grounded && _velocity.y < 0f) _velocity.y = -2f;

        float gravity = Physics.gravity.y * gravityMultiplier; // negativa
        if (canJump && !blocked && _jumpBufferTimer > 0f && _coyoteTimer > 0f && (!_isCrouching || canJumpWhileCrouching))
        {
            _velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity); // v = sqrt(2·g·h): llega justo a 'jumpHeight'
            _jumpBufferTimer = 0f;
            _coyoteTimer = 0f;
            if (animator != null && HasParam(JumpTrigger)) animator.SetTrigger(JumpTrigger);// activa el trigger Jump del Animator
        }

        _velocity.y += gravity * Time.deltaTime;
        _controller.Move(_velocity * Time.deltaTime);

        // Orientación del cuerpo
        Vector3 facingDir = Vector3.zero;
        float facingSmoothing = rotationSmoothing;

        // Vista isométrica: el cuerpo mira hacia donde apunta la luz (el cursor), con independencia de hacia dónde camine.
        bool aimFacing = faceAimInIsometric && cameraController != null && cameraController.Mode == CameraViewMode.Isometric;
        if (aimFacing)
        {
            facingSmoothing = isoFacingSmoothing;
            if (!blocked && TryGetIsoAimDirection(out Vector3 aimDir)) facingDir = aimDir;
        }
        else if (bodyFacing == BodyFacing.CameraDirection)// si el cuerpo siempre mira hacia donde mira la cámara
        {
            if (cameraTransform != null && !blocked)
                facingDir = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up);// proyección al plano horizontal
        }
        else if (isMoving)// si se está moviendo, el cuerpo mira en la dirección del movimiento
        {
            facingDir = moveDirection;// no normalizado: permite detectar si el jugador está pulsando una dirección aunque no se mueva 
        }

        if (facingDir.sqrMagnitude > 0.0001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(facingDir.normalized);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation,
                1f - Mathf.Exp(-facingSmoothing * Time.deltaTime));
        }
    }

    // Dirección horizontal desde el personaje hasta el punto del mundo al que apunta el cursor (el mismo cálculo que usa la luz en isométrica:
    // el rayo del mouse se cruza con un plano horizontal a la altura del torso). Devuelve false si no hay un punto fiable.
    private bool TryGetIsoAimDirection(out Vector3 direction)
    {
        direction = Vector3.zero;
        if (_camera == null) return false;

        Ray ray = _camera.ScreenPointToRay(Input.mousePosition);
        var plane = new Plane(Vector3.up, new Vector3(0f, transform.position.y + isoAimHeight, 0f));
        if (!plane.Raycast(ray, out float enter)) return false; // el cursor mira por encima del horizonte

        Vector3 flat = ray.GetPoint(enter) - transform.position;
        flat.y = 0f;
        if (flat.sqrMagnitude < isoAimDeadZone * isoAimDeadZone) return false;

        direction = flat;
        return true;
    }

    private void UpdateAnimator()
    {
        if (animator == null) return;

        bool isMoving = _currentState == PlayerMoveState.Walk // true si el personaje se está moviendo (para el parámetro IsMoving del Animator)
                     || _currentState == PlayerMoveState.CrouchWalk
                     || _currentState == PlayerMoveState.Run;

        float speedValue = _currentState switch
        {
            PlayerMoveState.Idle => 0f,
            PlayerMoveState.Crouch => 0f,
            PlayerMoveState.CrouchWalk => 0.5f,
            PlayerMoveState.Walk => 0.5f,
            PlayerMoveState.Run => 1f,
            _ => 0f,
        };

        
        float runMultiplier = _currentState == PlayerMoveState.Run ? runAnimSpeedMultiplier : 1f;
        // multiplicador de velocidad de animación al correr (para el parámetro MoveSpeedMultiplier del Animator)

        if (HasParam(SpeedParam)) animator.SetFloat(SpeedParam, speedValue, 0.1f, Time.deltaTime); // suaviza la transición del parámetro Speed del Animator
        if (HasParam(IsMovingParam)) animator.SetBool(IsMovingParam, isMoving);// actualiza el parámetro IsMoving del Animator
        if (HasParam(IsCrouchingParam)) animator.SetBool(IsCrouchingParam, _isCrouching);// actualiza el parámetro IsCrouching del Animator
        if (HasParam(IsGroundedParam)) animator.SetBool(IsGroundedParam, _controller.isGrounded);// actualiza el parámetro IsGrounded del Animator
        if (HasParam(MoveSpeedMultiplierParam)) animator.SetFloat(MoveSpeedMultiplierParam, runMultiplier);// actualiza el parámetro MoveSpeedMultiplier del Animator
    }

    public PlayerMoveState CurrentState => _currentState;

    //Llamado por WorldItemPickup.Collect() al recoger un item
    public void PlayPickUpAnimation()
    {
        if (animator != null && HasParam(PickUpObjectTrigger)) animator.SetTrigger(PickUpObjectTrigger);
    }

    //Llamado por PlayerLightController al soltar la cabeza
    public void PlayDropHeadAnimation()
    {
        if (animator != null && HasParam(DropHeadTrigger)) animator.SetTrigger(DropHeadTrigger);
    }

    //Llamado por PlayerLightController al recoger la cabeza
    public void PlayAttachHeadAnimation()
    {
        if (animator != null && HasParam(AttachHeadTrigger)) animator.SetTrigger(AttachHeadTrigger);
    }

    // Alcance del salto: altura máxima (esfera naranja) y distancia recorrida en el aire caminando / corriendo (círculos).
    private void OnDrawGizmosSelected()
    {
        float g = Mathf.Abs(Physics.gravity.y * gravityMultiplier);
        if (g < 0.01f) return;

        Vector3 feet = transform.position;
        var cc = GetComponent<CharacterController>();
        if (cc != null) feet += Vector3.down * (cc.height * 0.5f - cc.center.y);

        Color c = new Color(1f, 0.6f, 0.15f, 0.9f);
        Vector3 apex = feet + Vector3.up * jumpHeight;
        Gizmos.color = c;
        Gizmos.DrawLine(feet, apex);
        Gizmos.DrawWireSphere(apex, 0.15f);

        float airTime = 2f * Mathf.Sqrt(2f * jumpHeight / g);
        GizmoDraw.Circle(feet, Vector3.up, walkSpeed * airTime * airControl);
        GizmoDraw.Circle(feet, Vector3.up, runSpeed * airTime * airControl);
        GizmoDraw.Label(apex + Vector3.up * 0.2f,
            $"Salto: {jumpHeight:0.#} m · camina {walkSpeed * airTime * airControl:0.#} m · corre {runSpeed * airTime * airControl:0.#} m", c);
    }
}
