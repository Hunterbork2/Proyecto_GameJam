using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Qué enfoque tiene el haz de la cabeza mientras está suelta (para los objetos que exigen haz concentrado).</summary>
public enum DroppedHeadFocus
{
    /// <summary>Conserva lo que tenía al soltarla: concentrado si lo estabas concentrando (ojo: soltar desde la rueda NO cuenta, porque ya no mantienes el botón).</summary>
    KeepAtDrop,
    /// <summary>La cabeza suelta SIEMPRE tiene el haz concentrado: cumple 'Requires Focused Beam'. (Por defecto.)</summary>
    AlwaysFocused,
    /// <summary>La cabeza suelta SIEMPRE tiene el haz normal: nunca cumple 'Requires Focused Beam'.</summary>
    NeverFocused,
}

/// <summary>Hacia dónde mira la cabeza cuando la sueltas en el suelo.</summary>
public enum DropAimMode
{
    /// <summary>Mira al MISMO PUNTO DEL MUNDO al que apuntabas (aunque ahora esté más abajo, el haz sigue yendo a ese punto).</summary>
    KeepAimPoint,
    /// <summary>Mira al ÚLTIMO objeto que iluminó con la luz actual (el que "responde" a ella); si no hubo ninguno reciente, usa KeepAimPoint.</summary>
    SnapToLastIlluminated,
    /// <summary>Mira al objeto más CERCANO de los que responden a la luz actual (dentro del alcance); si no hay ninguno, usa KeepAimPoint.</summary>
    SnapToNearestIlluminable,
}

/// <summary>
/// El investigador con CABEZA LINTERNA. Va en el jugador (junto a PlayerController) y maneja:
///   - Apuntar la cabeza hacia donde mira la cámara (la mira del hombro).
///   - Encender/apagar el haz, y cambiar de TIPO de luz (normal / UV / infrarroja...).
///   - SOLTAR la cabeza en el suelo (sigue iluminando sola) y RECOGERLA al volver.
///
/// ESTRUCTURA DE ESCENA que espera:
///   Player
///    └─ HeadSocket        (vacío en el cuello: donde se acopla la cabeza)
///        └─ Head          (modelo de la cabeza + LightEmitter [+ Light Spot opcional])
///   'headObject' = Head, 'headSocket' = HeadSocket. La cabeza se desemparenta al soltarla y se
///   vuelve a emparentar al recogerla, así que NO hace falta un prefab aparte: es el mismo objeto.
///
/// CONTROLES (todos cambiables en el Inspector):
///   L        enciende/apaga la linterna      G   suelta / recoge la cabeza
///   Rueda del mouse   cambia de luz          Q   abre la rueda de luces (lo lee UIManager)
///
/// Corre DESPUÉS de la cámara ([DefaultExecutionOrder]) para apuntar con la orientación ya actualizada.
/// </summary>
[DefaultExecutionOrder(100)]
public class PlayerLightController : MonoBehaviour
{
    [Header("Referencias")]
    [SerializeField] private Transform headSocket;
    [SerializeField] private Transform headObject;
    [SerializeField] private LightEmitter emitter;
    [SerializeField] private Camera aimCamera;
    [SerializeField] private PlayerController playerController;
    [Tooltip("El recurso de cargas del haz concentrado. Si lo dejas vacío se busca en este mismo objeto; si no existe, el enfoque es ilimitado.")]
    [SerializeField] private FocusCharge focusCharge;
    [Tooltip("La cámara de dos vistas. Si lo dejas vacío se busca en la Aim Camera. Sin ella la cabeza siempre apunta a la cruz del centro.")]
    [SerializeField] private ShoulderCameraController cameraController;

    [Header("Tipos de luz")]
    [Tooltip("TODOS los tipos que existen en el juego, en el orden en que aparecen en la rueda.")]
    [SerializeField] private List<LightModeSO> allModes = new List<LightModeSO>();
    [Tooltip("Con cuál arranca. Si lo dejas vacío usa el primero desbloqueado.")]
    [SerializeField] private LightModeSO startMode;

    [Header("Input")]
    [SerializeField] private KeyCode toggleLightKey = KeyCode.L;
    [SerializeField] private KeyCode dropOrPickUpHeadKey = KeyCode.G;
    [Tooltip("Cambiar de luz con la rueda del mouse (rápido, sin abrir el menú). En vista isométrica la rueda sube/baja la cámara, así que no cambia de luz.")]
    [SerializeField] private bool scrollToCycleModes = true;

    [Header("Enfoque (concentrar el haz)")]
    [Tooltip("Botón para concentrar la luz. Puede ser cualquier tecla o botón del mouse (Mouse0 = click izquierdo, Mouse1 = derecho...).")]
    [SerializeField] private KeyCode focusKey = KeyCode.Mouse0;
    [Tooltip("Tildado: un click enfoca y otro desenfoca. Destildado: enfoca solo mientras lo mantienes.")]
    [SerializeField] private bool focusIsToggle = false;
    [Tooltip("Solo se puede enfocar en la vista al hombro (en isométrica el click queda libre para otras cosas).")]
    [SerializeField] private bool focusOnlyInShoulderView = true;
    [Tooltip("Qué tan rápido se concentra / relaja el haz (más alto = más brusco). Los porcentajes de cambio se ajustan en cada LightModeSO.")]
    [SerializeField, Min(0.1f)] private float focusSmoothing = 8f;

    [Header("Apuntado")]
    [Tooltip("Qué colliders cuentan para saber a qué punto 'apunta' la mira (para que la luz converja con la cruz). Excluye al Player.")]
    [SerializeField] private LayerMask aimMask = ~0;
    [Tooltip("SOLO vista isométrica: a qué altura sobre los pies del jugador está el plano al que apunta el cursor. 1 = a la altura del torso (el haz queda casi horizontal).")]
    [SerializeField] private float isoAimHeight = 1f;
    [SerializeField] private float aimSmoothing = 18f;
    [Tooltip("Límite de giro lateral de la cabeza respecto al cuerpo. SOLO se aplica si el cuerpo mira siempre a la cámara (BodyFacing.CameraDirection); " +
             "si el cuerpo gira hacia donde camina, la cabeza apunta libremente a la mira (180 = sin límite) para no pelearse con ese giro.")]
    [SerializeField] private float maxHeadYaw = 110f;
    [SerializeField] private float maxHeadPitch = 70f;

    [Header("Dirección al soltar la cabeza")]
    [Tooltip("KeepAimPoint: mira al mismo punto del mundo que apuntabas. SnapToLastIlluminated: al último objeto que iluminaste (recomendado). SnapToNearestIlluminable: al más cercano que responda a tu luz actual.")]
    [SerializeField] private DropAimMode dropAimMode = DropAimMode.SnapToLastIlluminated;
    [Tooltip("SnapToLastIlluminated: cuántos segundos atrás cuenta un objeto como 'el último iluminado'. Más tiempo = se acuerda de objetos que dejaste de iluminar hace rato.")]
    [SerializeField, Min(0.5f)] private float snapMemorySeconds = 6f;
    [Tooltip("Enfoque del haz mientras la cabeza está suelta. AlwaysFocused hace que la cabeza dejada en el suelo cumpla 'Requires Focused Beam' sin que tengas que estar concentrando al soltarla.")]
    [SerializeField] private DroppedHeadFocus droppedHeadFocus = DroppedHeadFocus.AlwaysFocused;

    [Header("Seguro de la cabeza")]
    [Tooltip("Solo se puede soltar la cabeza si hay suelo (o una superficie) donde apoyarla. Si no, no se suelta y sale un aviso. Evita dejarla flotando sobre un vacío.")]
    [SerializeField] private bool requireGroundToDrop = true;
    [Tooltip("Hasta dónde (metros) busca el suelo hacia abajo desde el punto de suelta.")]
    [SerializeField, Min(1f)] private float dropProbeDistance = 5f;
    [Tooltip("Inclinación máxima de la superficie donde se puede apoyar (grados). 0 = solo suelo plano.")]
    [SerializeField, Range(0f, 89f)] private float maxDropSlope = 50f;
    [Tooltip("Si la cabeza suelta se pierde (cae al vacío, se queda sin suelo, o se aleja demasiado), VUELVE sola al cuello.")]
    [SerializeField] private bool autoRecallLostHead = true;
    [Tooltip("Distancia máxima (metros) a la que puede estar la cabeza suelta del jugador. Se ve como un círculo rojo en el Gizmo.")]
    [SerializeField, Min(5f)] private float maxHeadDistance = 60f;
    [Tooltip("Si la cabeza queda por debajo de los pies del jugador más de estos metros, vuelve (cayó al vacío).")]
    [SerializeField, Min(1f)] private float voidDepth = 8f;
    [Tooltip("Cuánto debajo de la cabeza se busca suelo para saber que sigue apoyada (si el suelo desaparece, ej: una plataforma que se mueve).")]
    [SerializeField, Min(0.2f)] private float headGroundCheckDistance = 1.5f;
    [Tooltip("Segundos sin suelo bajo la cabeza antes de que vuelva sola.")]
    [SerializeField, Min(0.1f)] private float lostGroundSeconds = 1.5f;
    [SerializeField] private string noGroundMessage = "No hay dónde apoyar la cabeza aquí";
    [SerializeField] private string recalledMessage = "La cabeza volvió a ti";

    [Header("Soltar / recoger la cabeza")]
    [Tooltip("Qué layers cuentan como suelo para colocar la cabeza.")]
    [SerializeField] private LayerMask groundMask = ~0;
    [SerializeField] private float dropDistance = 1.2f;
    [Tooltip("Cuánto sube la cabeza sobre el suelo al apoyarse (la mitad de su altura, aprox).")]
    [SerializeField] private float headGroundOffset = 0.2f;
    [SerializeField] private float headPickupRange = 2.2f;
    [SerializeField] private float headFlightDuration = 0.3f;
    [SerializeField] private float headFlightArcHeight = 0.5f;
    [Tooltip("Soltar la cabeza la enciende si estaba apagada (para que sirva de algo ahí tirada).")]
    [SerializeField] private bool forceLightOnWhenDropped = true;
    [Tooltip("Objetos que solo se ven con el cuello vacío (ej: un muñón de cuello en el cuerpo).")]
    [SerializeField] private GameObject[] activeWhileHeadless;

    [Header("Gizmos")]
    [Tooltip("Dibuja siempre el alcance de recogida y el punto de suelta (no solo al seleccionar).")]
    [SerializeField] private bool alwaysShowGizmos = true;

    private readonly HashSet<LightModeSO> _unlocked = new HashSet<LightModeSO>();
    private Coroutine _flightRoutine;
    private bool _hintVisible;
    private float _focus;
    private bool _focusToggled;
    private Vector3 _lastAimPoint;
    private bool _hasAimPoint;
    private bool _returning;
    private float _lostGroundTimer;
    private float _safetyTimer;

    public bool IsHeadAttached { get; private set; } = true;
    public bool IsHeadInTransit { get; private set; }
    /// <summary>El LightEmitter de la cabeza (lo usa LowChargeFlicker).</summary>
    public LightEmitter Emitter => emitter;
    public LightModeSO CurrentMode => emitter != null ? emitter.Mode : null;
    public bool IsLightOn => emitter != null && emitter.IsOn;
    public IReadOnlyList<LightModeSO> AllModes => allModes;
    public Transform HeadTransform => headObject;

    /// <summary>Solo se puede cambiar de luz con la cabeza puesta (la luz es de la cabeza).</summary>
    public bool CanChangeMode => IsHeadAttached && !IsHeadInTransit;

    public bool CanPickUpHead =>
        !IsHeadAttached && !IsHeadInTransit &&
        Vector3.Distance(transform.position, headObject.position) <= headPickupRange;

    private void Awake()
    {
        if (aimCamera == null) aimCamera = Camera.main;
        if (cameraController == null && aimCamera != null) cameraController = aimCamera.GetComponent<ShoulderCameraController>();
        if (playerController == null) playerController = GetComponent<PlayerController>();
        if (focusCharge == null) focusCharge = GetComponent<FocusCharge>();
        if (focusCharge == null) focusCharge = GetComponentInChildren<FocusCharge>();
        if (focusCharge == null)
        {
            // Estaba en otro objeto: se encuentra igual, pero se avisa (así no pasa desapercibido que el enfoque era ilimitado).
            focusCharge = FindFirstObjectByType<FocusCharge>();
            if (focusCharge != null)
                Debug.LogWarning($"[PlayerLightController] El FocusCharge está en '{focusCharge.name}', no en el jugador. Se usa igualmente; para evitar confusiones arrástralo al campo 'Focus Charge'.", this);
        }
        if (emitter == null && headObject != null) emitter = headObject.GetComponentInChildren<LightEmitter>();
        if (emitter != null) emitter.SetExtraIgnoreRoot(transform); // el cuerpo no tapa la luz de la cabeza suelta

        foreach (var m in allModes)
            if (m != null && m.unlockedByDefault) _unlocked.Add(m);

        SetHeadlessVisuals(false);
    }

    private void OnEnable() => EventBus.OnLevelRestarted += HandleLevelRestarted;

    private void OnDisable()
    {
        EventBus.OnLevelRestarted -= HandleLevelRestarted;
        HideHint();
    }

    private void Start()
    {
        LightModeSO first = startMode;
        if (first == null || !IsUnlocked(first))
        {
            foreach (var m in allModes)
            {
                if (m != null && IsUnlocked(m)) { first = m; break; }
            }
        }

        if (first != null) ApplyMode(first);
        EventBus.RaiseLightToggled(IsLightOn);
    }

    private void Update()
    {
        HandleInput();
        UpdateFocus();
        UpdateHeadSafety();
        UpdateHint();
    }

    private void LateUpdate()
    {
        if (IsHeadAttached && !IsHeadInTransit) AimHead();
    }

    // ---------------------------------------------------------------- Input

    private void HandleInput()
    {
        if (GameplayInput.IsBlocked) return;

        if (Input.GetKeyDown(dropOrPickUpHeadKey))
        {
            if (IsHeadAttached) DropHead();
            else PickUpHead();
        }

        if (!CanChangeMode) return;

        if (Input.GetKeyDown(toggleLightKey)) ToggleLight();

        bool cameraUsesScroll = cameraController != null && cameraController.UsesScrollWheel;
        if (scrollToCycleModes && !cameraUsesScroll)
        {
            float scroll = Input.mouseScrollDelta.y;
            if (scroll > 0.1f) CycleMode(-1);
            else if (scroll < -0.1f) CycleMode(1);
        }
    }

    // ---------------------------------------------------------------- Enfoque

    private bool FocusAllowed =>
        IsHeadAttached && !IsHeadInTransit && IsLightOn && !GameplayInput.IsBlocked &&
        (!focusOnlyInShoulderView || cameraController == null || cameraController.Mode == CameraViewMode.Shoulder);

    private void UpdateFocus()
    {
        // Cabeza suelta: el enfoque que tenía al soltarla queda congelado (la cabeza no recibe órdenes a distancia).
        if (!IsHeadAttached)
        {
            _focusToggled = false;

            // Opcional: la cabeza suelta y concentrada también gasta carga; al vaciarse deja de estar concentrada.
            if (focusCharge != null && focusCharge.DroppedHeadDrainsCharge && _focus > 0f && !IsHeadInTransit)
            {
                if (!focusCharge.Consume(Time.deltaTime))
                {
                    _focus = Mathf.MoveTowards(_focus, 0f, focusSmoothing * Time.deltaTime);
                    if (emitter != null) emitter.SetFocus(_focus);
                }
            }
            return;
        }

        bool wants = false;

        if (FocusAllowed)
        {
            if (focusIsToggle)
            {
                if (Input.GetKeyDown(focusKey)) _focusToggled = !_focusToggled;
                wants = _focusToggled;
            }
            else
            {
                wants = Input.GetKey(focusKey);
            }
        }
        else
        {
            _focusToggled = false; // al soltar la cabeza, cambiar de vista, abrir un menú... el toggle se resetea
        }

        // Recurso: concentrar cuesta carga. Sin carga no se puede empezar y, si se vacía a medias, el haz se relaja.
        if (wants && focusCharge != null)
        {
            if (_focus < 0.05f && !focusCharge.CanStartFocus)
            {
                wants = false;
                _focusToggled = false;
                if (Input.GetKeyDown(focusKey)) EventBus.RaiseFocusDenied(); // parpadeo de la UI y sonido
            }
            else if (!focusCharge.Consume(Time.deltaTime))
            {
                wants = false;
                _focusToggled = false;
            }
        }

        _focus = Mathf.MoveTowards(_focus, wants ? 1f : 0f, focusSmoothing * Time.deltaTime);
        if (emitter != null) emitter.SetFocus(_focus);
    }

    // ---------------------------------------------------------------- Luz

    public void ToggleLight()
    {
        if (emitter == null || !IsHeadAttached) return;
        emitter.SetOn(!emitter.IsOn);
        EventBus.RaiseLightToggled(emitter.IsOn);
    }

    public bool IsUnlocked(LightModeSO mode) => mode != null && _unlocked.Contains(mode);

    public void UnlockMode(LightModeSO mode)
    {
        if (mode == null) return;
        _unlocked.Add(mode);
        if (!allModes.Contains(mode)) allModes.Add(mode);
    }

    /// <summary>Cambia el tipo de luz (rueda, scroll o un item que lo desbloquea). Devuelve false si no se pudo.</summary>
    public bool SetMode(LightModeSO mode)
    {
        if (!CanChangeMode || mode == null || !IsUnlocked(mode)) return false;
        ApplyMode(mode);
        return true;
    }

    private void ApplyMode(LightModeSO mode)
    {
        if (emitter == null) return;
        emitter.SetMode(mode);
        EventBus.RaiseLightModeChanged(mode);
    }

    private void CycleMode(int direction)
    {
        if (allModes.Count == 0) return;

        int current = allModes.IndexOf(CurrentMode);
        for (int step = 1; step <= allModes.Count; step++)
        {
            int idx = ((current + direction * step) % allModes.Count + allModes.Count) % allModes.Count;
            if (IsUnlocked(allModes[idx]))
            {
                ApplyMode(allModes[idx]);
                return;
            }
        }
    }

    // ---------------------------------------------------------------- Apuntado

    private void AimHead()
    {
        if (headObject == null || aimCamera == null) return;

        Vector3 aimPoint;

        if (cameraController != null && cameraController.IsAimingWithMouse)
        {
            // ISOMÉTRICO: apunta hacia el cursor. Se cruza el rayo del mouse con un plano horizontal a la altura del
            // torso (no con el suelo), así el haz sale casi horizontal y alcanza paredes, NPCs y objetos, no solo el piso.
            if (GameplayInput.IsBlocked) return; // con un menú abierto la cabeza no sigue al cursor
            Ray mouseRay = aimCamera.ScreenPointToRay(Input.mousePosition);
            var plane = new Plane(Vector3.up, new Vector3(0f, transform.position.y + isoAimHeight, 0f));
            if (!plane.Raycast(mouseRay, out float enter)) return; // el cursor mira por encima del horizonte: se conserva la última dirección
            aimPoint = mouseRay.GetPoint(enter);
        }
        else
        {
            // AL HOMBRO: apunta a la cruz del centro de la pantalla.
            Ray ray = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

            // El rayo empieza DELANTE del jugador (pasada su distancia a la cámara): si no, en cuanto la cámara
            // queda cerca, el rayo choca con el collider del propio cuerpo y la cabeza se apuntaría a sí misma.
            float skip = Vector3.Distance(aimCamera.transform.position, transform.position) + 0.5f;
            Vector3 rayStart = ray.GetPoint(skip);
            aimPoint = Physics.Raycast(rayStart, ray.direction, out RaycastHit hit, 100f, aimMask, QueryTriggerInteraction.Ignore)
                ? hit.point
                : ray.GetPoint(60f);
        }

        _lastAimPoint = aimPoint; // lo usa DropHead para que la cabeza siga mirando a este punto desde el suelo
        _hasAimPoint = true;

        Vector3 dir = aimPoint - headObject.position;
        if (dir.sqrMagnitude < 0.0001f) return;
        dir.Normalize();

        // Yaw relativo al cuerpo. Con el cuerpo mirando a la cámara se limita (la cabeza no gira 180° sobre el cuello);
        // con el cuerpo girando hacia donde camina NO se limita, porque ese giro y un límite se pelearían entre sí.
        float bodyYaw = transform.eulerAngles.y;
        float aimYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        float yawDelta = Mathf.DeltaAngle(bodyYaw, aimYaw);

        bool limitYaw = playerController != null && playerController.FacesCamera;
        float clampedYaw = limitYaw
            ? bodyYaw + Mathf.Clamp(yawDelta, -maxHeadYaw, maxHeadYaw)
            : aimYaw;

        float pitch = -Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
        pitch = Mathf.Clamp(pitch, -maxHeadPitch, maxHeadPitch);

        Quaternion target = Quaternion.Euler(pitch, clampedYaw, 0f);
        headObject.rotation = Quaternion.Slerp(headObject.rotation, target, 1f - Mathf.Exp(-aimSmoothing * Time.deltaTime));
    }

    // ---------------------------------------------------------------- Soltar / recoger

    /// <summary>Deja la cabeza en el suelo, delante del jugador, apuntando hacia donde apuntaba. Sigue iluminando.</summary>
    public void DropHead()
    {
        if (!IsHeadAttached || IsHeadInTransit || headObject == null) return;

        Vector3 probeStart = transform.position + transform.forward * dropDistance + Vector3.up * 1.5f;
        bool foundGround = Physics.Raycast(probeStart, Vector3.down, out RaycastHit hit, dropProbeDistance, groundMask, QueryTriggerInteraction.Ignore);

        // SEGURO: sin suelo (o en una superficie demasiado inclinada) la cabeza NO se suelta.
        if (requireGroundToDrop && (!foundGround || Vector3.Angle(hit.normal, Vector3.up) > maxDropSlope))
        {
            if (UIManager.Instance != null) UIManager.Instance.ShowMessage(noGroundMessage);
            return;
        }

        Vector3 targetPos = foundGround
            ? hit.point + hit.normal * headGroundOffset
            : transform.position + transform.forward * dropDistance;

        // La cabeza NO conserva el ángulo (en el suelo, ese ángulo apuntaría más arriba de lo que miraba):
        // conserva el PUNTO al que miraba — o salta al objeto iluminable, según 'Drop Aim Mode'.
        ComputeDropAim(targetPos, out Vector3 lookPoint, out _);
        Vector3 lookDir = lookPoint - targetPos;
        Quaternion targetRot;
        if (lookDir.sqrMagnitude > 0.0001f)
        {
            Quaternion look = Quaternion.LookRotation(lookDir.normalized);
            Vector3 le = look.eulerAngles;
            targetRot = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0f, le.x), -maxHeadPitch, maxHeadPitch), le.y, 0f);
        }
        else
        {
            targetRot = headObject.rotation;
        }

        if (emitter != null)
        {
            switch (droppedHeadFocus)
            {
                case DroppedHeadFocus.AlwaysFocused: _focus = 1f; break;
                case DroppedHeadFocus.NeverFocused: _focus = 0f; break;
                default: _focus = _focus >= 0.5f ? 1f : 0f; break; // KeepAtDrop: a medias no tiene sentido dejarlo fijo
            }
            // Si la cabeza suelta gasta carga y ya no queda, no puede quedar concentrada.
            if (focusCharge != null && focusCharge.DroppedHeadDrainsCharge && !focusCharge.HasCharge) _focus = 0f;
            emitter.SetFocus(_focus);
        }
        _lostGroundTimer = 0f;

        headObject.SetParent(null, true);
        IsHeadAttached = false;

        if (forceLightOnWhenDropped && emitter != null && !emitter.IsOn)
        {
            emitter.SetOn(true);
            EventBus.RaiseLightToggled(true);
        }

        SetHeadlessVisuals(true);
        if (playerController != null) playerController.PlayDropHeadAnimation();
        EventBus.RaiseHeadDetached(true);

        StartHeadFlight(targetPos, targetRot, attachAtEnd: false);
    }

    /// <summary>
    /// A qué punto del mundo debe mirar la cabeza al quedar en 'headPos'. Devuelve también el Illuminable elegido (o null).
    /// </summary>
    private void ComputeDropAim(Vector3 headPos, out Vector3 point, out Illuminable target)
    {
        target = null;
        point = _hasAimPoint ? _lastAimPoint : headPos + transform.forward * 5f;

        if (dropAimMode == DropAimMode.KeepAimPoint || CurrentMode == null) return;

        float maxDist = emitter != null ? emitter.Range : 20f;
        Illuminable best = null;

        if (dropAimMode == DropAimMode.SnapToLastIlluminated)
        {
            foreach (var ill in Illuminable.All)
            {
                if (ill == null || !ill.Accepts(CurrentMode) || ill.LastLitBy != emitter) continue;
                if (Time.time - ill.LastLitTime > snapMemorySeconds) continue;
                if (Vector3.Distance(ill.LitCenter, headPos) > maxDist) continue; // desde el suelo no lo alcanzaría
                if (best == null || ill.LastLitTime > best.LastLitTime) best = ill;
            }
        }
        else // SnapToNearestIlluminable
        {
            float bestDist = maxDist;
            foreach (var ill in Illuminable.All)
            {
                if (ill == null || !ill.Accepts(CurrentMode)) continue;
                float d = Vector3.Distance(ill.LitCenter, headPos);
                if (d <= bestDist) { bestDist = d; best = ill; }
            }
        }

        if (best != null)
        {
            target = best;
            point = best.LitCenter;
        }
    }

    /// <summary>
    /// Hace volver la cabeza al cuello SIN importar la distancia (el seguro). También sirve para llamarla desde otros scripts
    /// (un botón de "recuperar cabeza", una trampa, un reinicio...).
    /// </summary>
    public void RecallHead(bool showMessage = true)
    {
        if (IsHeadAttached || _returning || headObject == null || headSocket == null) return;

        if (showMessage && UIManager.Instance != null) UIManager.Instance.ShowMessage(recalledMessage);
        if (playerController != null) playerController.PlayAttachHeadAnimation();
        StartHeadFlight(headSocket.position, headSocket.rotation, attachAtEnd: true);
    }

    // Vigila a la cabeza suelta: si cae al vacío, se queda sin suelo o se aleja demasiado, vuelve sola.
    private void UpdateHeadSafety()
    {
        if (!autoRecallLostHead || IsHeadAttached || IsHeadInTransit || headObject == null) return;

        Vector3 hp = headObject.position;

        if (Vector3.Distance(hp, transform.position) > maxHeadDistance ||
            hp.y < transform.position.y - voidDepth)
        {
            RecallHead();
            return;
        }

        // Comprobación de suelo bajo la cabeza, no cada frame (barato).
        _safetyTimer += Time.deltaTime;
        if (_safetyTimer < 0.25f) return;
        float dt = _safetyTimer;
        _safetyTimer = 0f;

        bool supported = Physics.Raycast(hp + Vector3.up * 0.2f, Vector3.down,
            headGroundCheckDistance + 0.2f + headGroundOffset, groundMask, QueryTriggerInteraction.Ignore);

        _lostGroundTimer = supported ? 0f : _lostGroundTimer + dt;
        if (_lostGroundTimer >= lostGroundSeconds)
        {
            _lostGroundTimer = 0f;
            RecallHead();
        }
    }

    /// <summary>Recoge la cabeza si está a menos de headPickupRange.</summary>
    public void PickUpHead()
    {
        if (IsHeadAttached || IsHeadInTransit || headObject == null || headSocket == null) return;
        if (!CanPickUpHead) return;

        // Opcional: recoger la cabeza gasta carga (nunca bloquea la recogida; el seguro RecallHead() tampoco cobra).
        if (focusCharge != null) focusCharge.ChargeHeadPickup();

        if (playerController != null) playerController.PlayAttachHeadAnimation();
        StartHeadFlight(headSocket.position, headSocket.rotation, attachAtEnd: true);
    }

    private void StartHeadFlight(Vector3 toPos, Quaternion toRot, bool attachAtEnd)
    {
        _returning = attachAtEnd;
        if (_flightRoutine != null) StopCoroutine(_flightRoutine);
        _flightRoutine = StartCoroutine(HeadFlightRoutine(toPos, toRot, attachAtEnd));
    }

    private IEnumerator HeadFlightRoutine(Vector3 toPos, Quaternion toRot, bool attachAtEnd)
    {
        IsHeadInTransit = true;

        Vector3 fromPos = headObject.position;
        Quaternion fromRot = headObject.rotation;
        float t = 0f;
        float duration = Mathf.Max(0.01f, headFlightDuration);

        while (t < 1f)
        {
            t += Time.deltaTime / duration;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

            // En la vuelta al cuello el destino se mueve con el jugador: se vuelve a leer cada frame.
            Vector3 endPos = attachAtEnd ? headSocket.position : toPos;
            Quaternion endRot = attachAtEnd ? headSocket.rotation : toRot;

            Vector3 p = Vector3.Lerp(fromPos, endPos, k);
            p.y += Mathf.Sin(k * Mathf.PI) * headFlightArcHeight;
            headObject.SetPositionAndRotation(p, Quaternion.Slerp(fromRot, endRot, k));
            yield return null;
        }

        if (attachAtEnd)
        {
            headObject.SetParent(headSocket, false);
            headObject.localPosition = Vector3.zero;
            headObject.localRotation = Quaternion.identity;
            IsHeadAttached = true;
            SetHeadlessVisuals(false);
            EventBus.RaiseHeadDetached(false);
        }
        else
        {
            headObject.SetPositionAndRotation(toPos, toRot);
        }

        IsHeadInTransit = false;
        _returning = false;
        _flightRoutine = null;
    }

    /// <summary>Al reiniciar el intento la cabeza vuelve al cuello al instante.</summary>
    private void HandleLevelRestarted()
    {
        if (_flightRoutine != null) StopCoroutine(_flightRoutine);
        _flightRoutine = null;
        IsHeadInTransit = false;
        _returning = false;

        if (!IsHeadAttached && headObject != null && headSocket != null)
        {
            headObject.SetParent(headSocket, false);
            headObject.localPosition = Vector3.zero;
            headObject.localRotation = Quaternion.identity;
            IsHeadAttached = true;
            SetHeadlessVisuals(false);
            EventBus.RaiseHeadDetached(false);
        }
    }

    private void SetHeadlessVisuals(bool headless)
    {
        if (activeWhileHeadless == null) return;
        foreach (var go in activeWhileHeadless)
            if (go != null) go.SetActive(headless);
    }

    // ---------------------------------------------------------------- Pista en pantalla

    private void UpdateHint()
    {
        bool shouldShow = CanPickUpHead && !GameplayInput.IsBlocked;
        if (shouldShow == _hintVisible) return;
        _hintVisible = shouldShow;

        if (UIManager.Instance == null) return;
        if (shouldShow) UIManager.Instance.ShowHint($"[{dropOrPickUpHeadKey}] Recoger cabeza");
        else UIManager.Instance.HideHint();
    }

    private void HideHint()
    {
        if (!_hintVisible) return;
        _hintVisible = false;
        if (UIManager.Instance != null) UIManager.Instance.HideHint();
    }

    private void OnDrawGizmos()
    {
        if (alwaysShowGizmos) DrawGizmoContent(0.6f);
    }

    private void OnDrawGizmosSelected()
    {
        DrawGizmoContent(1f);
    }

    private void DrawGizmoContent(float alpha)
    {
        // Alcance para recoger: la distancia se mide entre el jugador y la cabeza suelta, así que el círculo
        // se dibuja alrededor de la CABEZA cuando está en el suelo (en Play) y alrededor del jugador si no.
        bool headOnGround = Application.isPlaying && !IsHeadAttached && headObject != null;
        Vector3 pickupCenter = headOnGround ? headObject.position : transform.position;
        Color pick = new Color(1f, 0.9f, 0.2f, alpha);
        GizmoDraw.RangeSphere(pickupCenter, headPickupRange, pick);
        GizmoDraw.Label(pickupCenter + Vector3.up * headPickupRange, $"Recoger cabeza: {headPickupRange:0.#} m", pick);

        // Plano al que apunta el cursor en vista isométrica (a la altura del torso).
        Color aimCol = new Color(0.6f, 1f, 0.6f, alpha * 0.8f);
        Vector3 aimPlaneCenter = transform.position + Vector3.up * isoAimHeight;
        Gizmos.color = aimCol;
        GizmoDraw.Circle(aimPlaneCenter, Vector3.up, 1f);
        GizmoDraw.Label(aimPlaneCenter, $"Plano de apuntado (isométrica): {isoAimHeight:0.#} m", aimCol);

        // Dónde caería la cabeza si la sueltas ahora (mismo cálculo que DropHead).
        Vector3 probeStart = transform.position + transform.forward * dropDistance + Vector3.up * 1.5f;
        bool foundGround = Physics.Raycast(probeStart, Vector3.down, out RaycastHit hit, dropProbeDistance, groundMask, QueryTriggerInteraction.Ignore);
        bool canDrop = !requireGroundToDrop || (foundGround && Vector3.Angle(hit.normal, Vector3.up) <= maxDropSlope);
        Vector3 dropPoint = foundGround
            ? hit.point + hit.normal * headGroundOffset
            : probeStart + Vector3.down * dropProbeDistance;

        // Seguro: círculo rojo = hasta dónde puede alejarse la cabeza suelta antes de volver sola.
        if (autoRecallLostHead)
        {
            Color safe = new Color(1f, 0.25f, 0.25f, alpha * 0.7f);
            Gizmos.color = safe;
            GizmoDraw.Circle(transform.position, Vector3.up, maxHeadDistance);
            GizmoDraw.Label(transform.position + Vector3.right * maxHeadDistance, $"La cabeza vuelve sola a {maxHeadDistance:0.#} m", safe);
        }

        Color drop = canDrop ? new Color(1f, 0.55f, 0.1f, alpha) : new Color(1f, 0.15f, 0.15f, alpha);
        Gizmos.color = drop;
        Gizmos.DrawLine(transform.position + Vector3.up, probeStart);
        Gizmos.DrawLine(probeStart, dropPoint);
        Gizmos.DrawWireSphere(dropPoint, 0.12f);
        GizmoDraw.Label(dropPoint + Vector3.up * 0.25f,
            canDrop ? $"Soltar aquí ({dropDistance:0.#} m)" : "SIN SUELO: no se puede soltar aquí", drop);

        // En Play: hacia dónde miraría la cabeza si la sueltas ahora (cian). Con SnapTo... se ve a qué objeto se pegaría.
        if (Application.isPlaying && IsHeadAttached)
        {
            ComputeDropAim(dropPoint, out Vector3 lookPoint, out Illuminable lookTarget);
            Color look = new Color(0.3f, 1f, 1f, alpha);
            Gizmos.color = look;
            Gizmos.DrawLine(dropPoint, lookPoint);
            Gizmos.DrawWireSphere(lookPoint, 0.18f);
            GizmoDraw.Label(lookPoint + Vector3.up * 0.3f,
                lookTarget != null ? $"Mirará a: {lookTarget.name}" : "Mirará a este punto", look);
        }
    }
}
