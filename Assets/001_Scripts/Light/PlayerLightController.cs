using System.Collections;
using System.Collections.Generic;
using UnityEngine;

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

    public bool IsHeadAttached { get; private set; } = true;
    public bool IsHeadInTransit { get; private set; }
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
        Vector3 targetPos = Physics.Raycast(probeStart, Vector3.down, out RaycastHit hit, 5f, groundMask, QueryTriggerInteraction.Ignore)
            ? hit.point + hit.normal * headGroundOffset
            : transform.position + transform.forward * dropDistance;

        // Se queda con la orientación actual (el jugador "apunta" y suelta) pero sin cabeceo exagerado.
        Vector3 e = headObject.rotation.eulerAngles;
        Quaternion targetRot = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0f, e.x), -35f, 35f), e.y, 0f);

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

    /// <summary>Recoge la cabeza si está a menos de headPickupRange.</summary>
    public void PickUpHead()
    {
        if (IsHeadAttached || IsHeadInTransit || headObject == null || headSocket == null) return;
        if (!CanPickUpHead) return;

        if (playerController != null) playerController.PlayAttachHeadAnimation();
        StartHeadFlight(headSocket.position, headSocket.rotation, attachAtEnd: true);
    }

    private void StartHeadFlight(Vector3 toPos, Quaternion toRot, bool attachAtEnd)
    {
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
        _flightRoutine = null;
    }

    /// <summary>Al reiniciar el intento la cabeza vuelve al cuello al instante.</summary>
    private void HandleLevelRestarted()
    {
        if (_flightRoutine != null) StopCoroutine(_flightRoutine);
        _flightRoutine = null;
        IsHeadInTransit = false;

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
        Vector3 dropPoint = Physics.Raycast(probeStart, Vector3.down, out RaycastHit hit, 5f, groundMask, QueryTriggerInteraction.Ignore)
            ? hit.point + hit.normal * headGroundOffset
            : transform.position + transform.forward * dropDistance;

        Color drop = new Color(1f, 0.55f, 0.1f, alpha);
        Gizmos.color = drop;
        Gizmos.DrawLine(transform.position + Vector3.up, probeStart);
        Gizmos.DrawLine(probeStart, dropPoint);
        Gizmos.DrawWireSphere(dropPoint, 0.12f);
        GizmoDraw.Label(dropPoint + Vector3.up * 0.25f, $"Soltar aquí ({dropDistance:0.#} m)", drop);
    }
}
