using System.Collections.Generic;
using UnityEngine;

public enum PlayerMoveState { Idle, Walk, Crouch, CrouchWalk, Run }

/// <summary>
/// Controlador de movimiento en tercera persona (cámara al hombro). Conecta input ->
/// CharacterController y -> Animator.
///
/// Movimiento: WASD RELATIVO A LA CÁMARA (W = hacia donde mira la cámara en el plano del suelo).
/// El personaje rota visualmente hacia donde camina. La CABEZA linterna apunta aparte, a donde
/// mira la mira de la cámara (ver PlayerLightController), así puedes caminar en una dirección
/// e iluminar otra.
///
/// PARÁMETROS DEL ANIMATOR (todos opcionales: si no existen, simplemente se ignoran):
///   Bool  "IsMoving"            true mientras se desplaza
///   Bool  "IsCrouching"         true mientras se mantiene la tecla de agachado
///   Float "Speed"               0 / 0.5 / 1 (para un Blend Tree)
///   Float "MoveSpeedMultiplier" 1 normal, sube al correr (conéctalo al 'Speed' del estado Walk)
///   Trigger "PickUpObject"      lo dispara WorldItemPickup.Collect()
///   Trigger "DropHead"          lo dispara PlayerLightController al soltar la cabeza
///   Trigger "AttachHead"        lo dispara PlayerLightController al recogerla
/// </summary>
/// <summary>Hacia dónde mira el CUERPO del personaje.</summary>
public enum BodyFacing
{
    /// <summary>Gira hacia donde camina (clásico de exploración; con tu clip de Walk hacia adelante se ve natural).</summary>
    MovementDirection,
    /// <summary>Siempre mira hacia donde mira la cámara (estilo shooter al hombro). Caminar de lado/atrás es "strafe": necesita clips de strafe para verse bien.</summary>
    CameraDirection,
}

[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [Header("Velocidades")]
    [SerializeField] private float walkSpeed = 3.5f;
    [SerializeField] private float crouchSpeed = 1.8f;
    [SerializeField] private float runSpeed = 6.5f;

    [Header("Animación")]
    [Tooltip("Cuánto más rápido se reproduce el clip de Walk mientras corre (ver 'MoveSpeedMultiplier' en el comentario de arriba). No tiene efecto si no conectaste ese parámetro al estado 'Walk' en el Animator.")]
    [SerializeField] private float runAnimSpeedMultiplier = 1.5f;

    [Header("Rotación")]
    [Tooltip("MovementDirection: el cuerpo gira hacia donde caminas (la cabeza apunta libre a la mira). CameraDirection: el cuerpo siempre mira donde la cámara.")]
    [SerializeField] private BodyFacing bodyFacing = BodyFacing.MovementDirection;
    [SerializeField] private float rotationSmoothing = 12f;

    [Header("Input")]
    [SerializeField] private KeyCode crouchKey = KeyCode.LeftControl;
    [SerializeField] private KeyCode runKey = KeyCode.LeftShift;

    [Header("Referencias")]
    [SerializeField] private Animator animator;
    [Tooltip("Transform de la cámara que define 'adelante'. Si lo dejas vacío usa Camera.main.")]
    [SerializeField] private Transform cameraTransform;

    private CharacterController _controller;
    private PlayerMoveState _currentState = PlayerMoveState.Idle;
    private Vector3 _velocity;
    private bool _isCrouching;
    private bool _isRunning;
    private HashSet<int> _animatorParamHashes;

    private static readonly int SpeedParam = Animator.StringToHash("Speed");
    private static readonly int IsMovingParam = Animator.StringToHash("IsMoving");
    private static readonly int IsCrouchingParam = Animator.StringToHash("IsCrouching");
    private static readonly int MoveSpeedMultiplierParam = Animator.StringToHash("MoveSpeedMultiplier");
    private static readonly int PickUpObjectTrigger = Animator.StringToHash("PickUpObject");
    private static readonly int DropHeadTrigger = Animator.StringToHash("DropHead");
    private static readonly int AttachHeadTrigger = Animator.StringToHash("AttachHead");

    /// <summary>True si el cuerpo siempre mira hacia donde mira la cámara (ver BodyFacing).</summary>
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
        ResolveCamera();
        bool blocked = GameplayInput.IsBlocked;
        float h = blocked ? 0f : Input.GetAxisRaw("Horizontal");
        float v = blocked ? 0f : Input.GetAxisRaw("Vertical");
        Vector3 inputDir = new Vector3(h, 0f, v);
        inputDir = Vector3.ClampMagnitude(inputDir, 1f);

        bool isMoving = inputDir.sqrMagnitude > 0.01f;

        // Determinar estado de movimiento actual
        if (!isMoving)
        {
            _currentState = _isCrouching ? PlayerMoveState.Crouch : PlayerMoveState.Idle;
        }
        else if (_isCrouching)
        {
            _currentState = PlayerMoveState.CrouchWalk;
        }
        else if (_isRunning)
        {
            _currentState = PlayerMoveState.Run;
        }
        else
        {
            _currentState = PlayerMoveState.Walk;
        }

        float currentSpeed = _currentState switch
        {
            PlayerMoveState.CrouchWalk => crouchSpeed,
            PlayerMoveState.Run => runSpeed,
            PlayerMoveState.Walk => walkSpeed,
            _ => 0f,
        };

        // WASD relativo a la cámara: W = hacia donde mira la cámara (proyectado al suelo).
        Vector3 moveDirection;
        if (cameraTransform != null)
        {
            Vector3 camForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
            Vector3 camRight = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
            moveDirection = camRight * inputDir.x + camForward * inputDir.z;
        }
        else
        {
            moveDirection = new Vector3(inputDir.x, 0f, inputDir.z); // sin cámara: ejes de mundo
        }

        _controller.Move(moveDirection.normalized * currentSpeed * Time.deltaTime);

        // Gravedad simple para que el CharacterController se mantenga pegado al suelo
        if (_controller.isGrounded && _velocity.y < 0f) _velocity.y = -2f;
        _velocity.y += Physics.gravity.y * Time.deltaTime;
        _controller.Move(_velocity * Time.deltaTime);

        // Orientación del cuerpo
        Vector3 facingDir = Vector3.zero;
        if (bodyFacing == BodyFacing.CameraDirection)
        {
            if (cameraTransform != null && !blocked)
                facingDir = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up);
        }
        else if (isMoving)
        {
            facingDir = moveDirection;
        }

        if (facingDir.sqrMagnitude > 0.0001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(facingDir.normalized);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation,
                1f - Mathf.Exp(-rotationSmoothing * Time.deltaTime));
        }
    }

    private void UpdateAnimator()
    {
        if (animator == null) return;

        bool isMoving = _currentState == PlayerMoveState.Walk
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

        // Solo tiene efecto si conectaste 'MoveSpeedMultiplier' como el 'Speed' del
        // estado 'Walk' en el Animator (ver comentario de la clase) — así reusás el
        // mismo clip para Run sin necesitar uno dedicado.
        float runMultiplier = _currentState == PlayerMoveState.Run ? runAnimSpeedMultiplier : 1f;

        if (HasParam(SpeedParam)) animator.SetFloat(SpeedParam, speedValue, 0.1f, Time.deltaTime); // damped para transición suave
        if (HasParam(IsMovingParam)) animator.SetBool(IsMovingParam, isMoving);
        if (HasParam(IsCrouchingParam)) animator.SetBool(IsCrouchingParam, _isCrouching);
        if (HasParam(MoveSpeedMultiplierParam)) animator.SetFloat(MoveSpeedMultiplierParam, runMultiplier);
    }

    public PlayerMoveState CurrentState => _currentState;

    /// <summary>Llamado por WorldItemPickup.Collect() al recoger un item.</summary>
    public void PlayPickUpAnimation()
    {
        if (animator != null && HasParam(PickUpObjectTrigger)) animator.SetTrigger(PickUpObjectTrigger);
    }

    /// <summary>Llamado por PlayerLightController al soltar la cabeza.</summary>
    public void PlayDropHeadAnimation()
    {
        if (animator != null && HasParam(DropHeadTrigger)) animator.SetTrigger(DropHeadTrigger);
    }

    /// <summary>Llamado por PlayerLightController al recoger la cabeza.</summary>
    public void PlayAttachHeadAnimation()
    {
        if (animator != null && HasParam(AttachHeadTrigger)) animator.SetTrigger(AttachHeadTrigger);
    }
}
