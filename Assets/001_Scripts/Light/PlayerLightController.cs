using System.Collections;
using System.Collections.Generic;
using UnityEngine;

//Qué enfoque tiene el haz de la cabeza mientras está suelta (para los objetos que exigen haz concentrado)                                
public enum DroppedHeadFocus
{
    //Conserva lo que tenía al soltarla: concentrado si lo estabas concentrando (ojo: soltar desde la rueda NO cuenta, porque ya no mantienes el botón)
    KeepAtDrop,
    //La cabeza suelta SIEMPRE tiene el haz concentrado: cumple 'Requires Focused Beam'. (Por defecto.)
    AlwaysFocused,
    //La cabeza suelta SIEMPRE tiene el haz normal: nunca cumple 'Requires Focused Beam'.
    NeverFocused,
}

//Hacia dónde mira la cabeza cuando la sueltas en el suelo.
public enum DropAimMode
{
    //Mira al MISMO PUNTO DEL MUNDO al que apuntabas (aunque ahora esté más abajo, el haz sigue yendo a ese punto).
    KeepAimPoint,
    //Mira al ÚLTIMO objeto que iluminó con la luz actual (el que "responde" a ella); si no hubo ninguno reciente, usa KeepAimPoint.
    SnapToLastIlluminated,
    //Mira al objeto más CERCANO de los que responden a la luz actual (dentro del alcance); si no hay ninguno, usa KeepAimPoint
    SnapToNearestIlluminable,
}


// El investigador con CABEZA LINTERNA. Va en el jugador (junto a PlayerController) y maneja:
//   - Apuntar la cabeza hacia donde mira la cámara (la mira del hombro).
//   - Encender/apagar el haz, y cambiar de TIPO de luz (normal / UV / infrarroja...).
//   - SOLTAR la cabeza en el suelo (sigue iluminando sola) y RECOGERLA al volver.

// ESTRUCTURA DE ESCENA que espera:
//   Player
//    └─ HeadSocket        (vacío en el cuello: donde se acopla la cabeza)
//        └─ Head          (modelo de la cabeza + LightEmitter [+ Light Spot opcional])
//   'headObject' = Head, 'headSocket' = HeadSocket. La cabeza se desemparenta al soltarla y se
//   vuelve a emparentar al recogerla, así que NO hace falta un prefab aparte: es el mismo objeto.

// CONTROLES (todos cambiables en el Inspector):
//   L        enciende/apaga la linterna      G   suelta / recoge la cabeza
//   Rueda del mouse   cambia de luz          Q   abre la rueda de luces (lo lee UIManager)

// Corre DESPUÉS de la cámara ([DefaultExecutionOrder]) para apuntar con la orientación ya actualizada.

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
    //El LightEmitter de la cabeza (lo usa LowChargeFlicker).
    public LightEmitter Emitter => emitter;// el LightEmitter de la cabeza (lo usa LowChargeFlicker)
    public LightModeSO CurrentMode => emitter != null ? emitter.Mode : null;// el tipo de luz actual (null si no hay cabeza o no tiene LightEmitter)
    public bool IsLightOn => emitter != null && emitter.IsOn;// la luz está encendida (solo si hay cabeza y LightEmitter)
    public IReadOnlyList<LightModeSO> AllModes => allModes;// todos los tipos de luz que existen en el juego (aunque no estén desbloqueados)
    public Transform HeadTransform => headObject;// la cabeza (null si no hay)

    //Solo se puede cambiar de luz con la cabeza puesta (la luz es de la cabeza)
    public bool CanChangeMode => IsHeadAttached && !IsHeadInTransit;

    public bool CanPickUpHead => 
        !IsHeadAttached && !IsHeadInTransit &&
        Vector3.Distance(transform.position, headObject.position) <= headPickupRange;// la cabeza está suelta, no en vuelo, y a menos de 'headPickupRange' del jugador


    private void Awake()
    {
        if (aimCamera == null) aimCamera = Camera.main;// si no hay cámara asignada, usa la principal
        if (cameraController == null && aimCamera != null) cameraController = aimCamera.GetComponent<ShoulderCameraController>();// si no hay cámara de hombro asignada, busca en la cámara de apuntado
        if (playerController == null) playerController = GetComponent<PlayerController>();// si no hay PlayerController asignado, busca en el mismo objeto
        if (focusCharge == null) focusCharge = GetComponent<FocusCharge>();// si no hay FocusCharge asignado, busca en el mismo objeto
        if (focusCharge == null) focusCharge = GetComponentInChildren<FocusCharge>();// si no hay FocusCharge en el mismo objeto, busca en los hijos
        if (focusCharge == null)// si no hay FocusCharge en los hijos, busca en toda la escena
        {
            // Estaba en otro objeto: se encuentra igual, pero se avisa (así no pasa desapercibido que el enfoque era ilimitado).
            focusCharge = FindFirstObjectByType<FocusCharge>();
            if (focusCharge != null)
                Debug.LogWarning($"[PlayerLightController] El FocusCharge está en '{focusCharge.name}', no en el jugador. Se usa igualmente; para evitar confusiones arrástralo al campo 'Focus Charge'.", this);
        }
        if (emitter == null && headObject != null) emitter = headObject.GetComponentInChildren<LightEmitter>();// si no hay LightEmitter asignado, busca en la cabeza
        if (emitter != null) emitter.SetExtraIgnoreRoot(transform); // el cuerpo no tapa la luz de la cabeza suelta

        foreach (var m in allModes)// desbloquea los que vienen por defecto (los demás se desbloquean con items o la rueda)
            if (m != null && m.unlockedByDefault) _unlocked.Add(m); // los que vienen desbloqueados por defecto

        SetHeadlessVisuals(false);// al arrancar, la cabeza está puesta, así que desactiva los objetos que solo se ven sin cabeza
    }

    private void OnEnable() => EventBus.OnLevelRestarted += HandleLevelRestarted;// al reiniciar el nivel, la cabeza vuelve al cuello y se apaga el haz

    private void OnDisable()// al desactivar el script (o destruir el objeto), se quita el listener del reinicio de nivel
    {
        EventBus.OnLevelRestarted -= HandleLevelRestarted;// al reiniciar el nivel, la cabeza vuelve al cuello y se apaga el haz
        HideHint();// si se desactiva el script, se oculta la ayuda de la cabeza suelta
    }

    private void Start()
    {
        LightModeSO first = startMode;
        if (first == null || !IsUnlocked(first))// si no hay modo de inicio o no está desbloqueado, busca el primero desbloqueado
        {
            foreach (var m in allModes)// recorre todos los modos de luz
            {
                if (m != null && IsUnlocked(m)) { first = m; break; }// si encuentra uno desbloqueado, lo usa y sale del bucle
            }
        }

        if (first != null) ApplyMode(first);// aplica el modo de luz inicial (si hay alguno desbloqueado)
        EventBus.RaiseLightToggled(IsLightOn);// avisa al resto del juego si la luz está encendida o apagada al inicio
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
        if (IsHeadAttached && !IsHeadInTransit) AimHead();// si la cabeza está puesta y no en vuelo, apunta hacia donde mira la cámara
    }

    //Input

    private void HandleInput()
    {
        if (GameplayInput.IsBlocked) return;// si la entrada está bloqueada, no hace nada

        if (Input.GetKeyDown(dropOrPickUpHeadKey))// si se presiona la tecla de soltar/recoger la cabeza
        {
            if (IsHeadAttached) DropHead();// si la cabeza está puesta, se suelta
            else PickUpHead();// si la cabeza no está puesta, se recoge
        }

        if (!CanChangeMode) return;// si no se puede cambiar de modo (cabeza suelta o en vuelo), no hace nada

        if (Input.GetKeyDown(toggleLightKey)) ToggleLight();// si se presiona la tecla de encender/apagar la luz, se cambia el estado

        bool cameraUsesScroll = cameraController != null && cameraController.UsesScrollWheel;// verifica si la cámara usa la rueda del ratón
        if (scrollToCycleModes && !cameraUsesScroll)// si se permite cambiar de modo con la rueda del ratón y la cámara no la usa, se cambia de modo con la rueda
        {
            float scroll = Input.mouseScrollDelta.y;// obtiene el valor de la rueda del ratón
            if (scroll > 0.1f) CycleMode(-1);// si se mueve la rueda hacia arriba, se cambia al modo anterior
            else if (scroll < -0.1f) CycleMode(1);// si se mueve la rueda hacia abajo, se cambia al modo siguiente
        }
    }

    //Enfoque
    // si se permite enfocar (cabeza puesta, no en vuelo, luz encendida, entrada no bloqueada y, si se requiere, cámara al hombro)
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
                if (!focusCharge.Consume(Time.deltaTime))// si no hay carga suficiente, se relaja el haz
                {
                    _focus = Mathf.MoveTowards(_focus, 0f, focusSmoothing * Time.deltaTime);// relaja el haz suavemente
                    if (emitter != null) emitter.SetFocus(_focus);// actualiza el enfoque del LightEmitter de la cabeza suelta
                }
            }
            return;
        }

        bool wants = false;// si se quiere enfocar (el jugador mantiene presionada la tecla de enfoque o la ha activado con toggle)

        if (FocusAllowed)// si se permite enfocar
        {
            if (focusIsToggle)// si el enfoque es con toggle (un click enfoca y otro desenfoca)
            {
                if (Input.GetKeyDown(focusKey)) _focusToggled = !_focusToggled;// si se presiona la tecla de enfoque, se cambia el estado del toggle
                wants = _focusToggled;// el jugador quiere enfocar si el toggle está activado
            }
            else
            {
                wants = Input.GetKey(focusKey);// el jugador quiere enfocar mientras mantiene presionada la tecla
            }
        }
        else
        {
            _focusToggled = false; // al soltar la cabeza, cambiar de vista, abrir un menú... el toggle se resetea
        }

        // Recurso: concentrar cuesta carga. Sin carga no se puede empezar y, si se vacía a medias, el haz se relaja.
        if (wants && focusCharge != null)
        {
            if (_focus < 0.05f && !focusCharge.CanStartFocus)// si no hay carga suficiente para empezar a enfocar, se cancela el enfoque
            {
                wants = false;
                _focusToggled = false;// se resetea el toggle
                if (Input.GetKeyDown(focusKey)) EventBus.RaiseFocusDenied(); // parpadeo de la UI y sonido
            }
            else if (!focusCharge.Consume(Time.deltaTime))// si se vacía la carga mientras se enfoca, se cancela el enfoque
            {
                wants = false;// se relaja el haz
                _focusToggled = false;// se resetea el toggle
            }
        }

        _focus = Mathf.MoveTowards(_focus, wants ? 1f : 0f, focusSmoothing * Time.deltaTime);// suaviza el cambio de enfoque
        if (emitter != null) emitter.SetFocus(_focus);// actualiza el enfoque del LightEmitter
    }

    // Luz

    public void ToggleLight()
    {
        if (emitter == null || !IsHeadAttached) return;
        emitter.SetOn(!emitter.IsOn);
        EventBus.RaiseLightToggled(emitter.IsOn);// avisa al resto del juego si la luz está encendida o apagada
    }

    public bool IsUnlocked(LightModeSO mode) => mode != null && _unlocked.Contains(mode);// si el modo de luz está desbloqueado (true) o no (false)

    public void UnlockMode(LightModeSO mode)
    // desbloquea un modo de luz (lo agrega a la lista de desbloqueados y a la lista de todos los modos si no estaba)
    {
        if (mode == null) return;
        _unlocked.Add(mode);// agrega el modo a la lista de desbloqueados
        if (!allModes.Contains(mode)) allModes.Add(mode);// agrega el modo a la lista de todos los modos si no estaba
    }

    //Cambia el tipo de luz (rueda, scroll o un item que lo desbloquea). Devuelve false si no se pudo
    public bool SetMode(LightModeSO mode)
    {
        if (!CanChangeMode || mode == null || !IsUnlocked(mode)) return false;// si no se puede cambiar de modo,
                                                                              // el modo es nulo o no está desbloqueado, devuelve false
        ApplyMode(mode);
        return true;
    }

    private void ApplyMode(LightModeSO mode)// cambia el tipo de luz (sin comprobar si está desbloqueado, eso lo hace SetMode) y avisa al resto del juego
    {
        if (emitter == null) return;// si no hay emisor, no se puede aplicar el modo
        emitter.SetMode(mode);
        EventBus.RaiseLightModeChanged(mode);// avisa al resto del juego que se cambió el modo de luz
    }

    private void CycleMode(int direction)
    // cambia al siguiente o anterior modo de luz (según la dirección: 1 = siguiente, -1 = anterior) y salta los que no están desbloqueados
    {
        if (allModes.Count == 0) return;// si no hay modos de luz, no hace nada

        int current = allModes.IndexOf(CurrentMode);// obtiene el índice del modo de luz actual en la lista de todos los modos
        for (int step = 1; step <= allModes.Count; step++)// recorre los modos de luz en la dirección indicada,
                                                          // hasta encontrar uno desbloqueado o dar una vuelta completa
        {
            int idx = ((current + direction * step) % allModes.Count + allModes.Count) % allModes.Count;
            // calcula el índice del siguiente modo de luz en la dirección indicada, con wrap-around

            if (IsUnlocked(allModes[idx]))// si el modo de luz en ese índice está desbloqueado, lo aplica y sale del bucle
            {
                ApplyMode(allModes[idx]);// aplica el modo de luz
                return;
            }
        }
    }

    // Apuntado

    private void AimHead()// apunta la cabeza hacia donde mira la cámara (o el cursor en isométrica) y suaviza el movimiento
    {
        if (headObject == null || aimCamera == null) return;// si no hay cabeza o cámara, no hace nada

        Vector3 aimPoint;// el punto del mundo al que apunta la cabeza (donde cruza la mira o el cursor)

        if (cameraController != null && cameraController.IsAimingWithMouse)
        // si la cámara es isométrica y apunta con el mouse, cruza el rayo del cursor con un plano horizontal a la altura del torso
        {
            // ISOMÉTRICO: apunta hacia el cursor. Se cruza el rayo del mouse con un plano horizontal a la altura del
            // torso (no con el suelo), así el haz sale casi horizontal y alcanza paredes, NPCs y objetos, no solo el piso.
            if (GameplayInput.IsBlocked) return; // con un menú abierto la cabeza no sigue al cursor
            Ray mouseRay = aimCamera.ScreenPointToRay(Input.mousePosition);
            var plane = new Plane(Vector3.up, new Vector3(0f, transform.position.y + isoAimHeight, 0f));
            if (!plane.Raycast(mouseRay, out float enter)) return; // el cursor mira por encima del horizonte: se conserva la última dirección
            aimPoint = mouseRay.GetPoint(enter);// obtiene el punto del mundo donde el rayo del mouse cruza el plano horizontal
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
                ? hit.point// si el rayo choca con algo, apunta al punto de colisión
                : ray.GetPoint(60f);// si no choca con nada, apunta a un punto lejano (60 metros) en la dirección del rayo
        }

        _lastAimPoint = aimPoint; // lo usa DropHead para que la cabeza siga mirando a este punto desde el suelo
        _hasAimPoint = true;// indica que hay un punto de mira válido

        Vector3 dir = aimPoint - headObject.position;// la dirección desde la cabeza hasta el punto de mira
        if (dir.sqrMagnitude < 0.0001f) return;// si la dirección es casi cero, no hace nada (evita errores de normalización)
        dir.Normalize();// normaliza la dirección para que tenga longitud 1

        // Yaw relativo al cuerpo. Con el cuerpo mirando a la cámara se limita (la cabeza no gira 180° sobre el cuello);
        // con el cuerpo girando hacia donde camina NO se limita, porque ese giro y un límite se pelearían entre sí.
        float bodyYaw = transform.eulerAngles.y;
        float aimYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;// el ángulo de la dirección de mira en el plano horizontal (yaw) en grados
        float yawDelta = Mathf.DeltaAngle(bodyYaw, aimYaw);// la diferencia entre el yaw del cuerpo y el yaw de la mira (puede ser negativo o positivo, entre -180° y 180°)

        bool limitYaw = playerController != null && playerController.FacesCamera;// si el cuerpo mira a la cámara, se limita el giro de la cabeza; si el cuerpo gira hacia donde camina, no se limita
        float clampedYaw = limitYaw
            ? bodyYaw + Mathf.Clamp(yawDelta, -maxHeadYaw, maxHeadYaw)
            : aimYaw;// si no se limita, la cabeza apunta libremente a la mira (180° = sin límite)

        float pitch = -Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;// el ángulo de la dirección de mira en el plano vertical (pitch) en grados
        pitch = Mathf.Clamp(pitch, -maxHeadPitch, maxHeadPitch);// limita el pitch de la cabeza para que no se doble demasiado hacia arriba o hacia abajo

        Quaternion target = Quaternion.Euler(pitch, clampedYaw, 0f);// la rotación objetivo de la cabeza (pitch, yaw, roll = 0)
        headObject.rotation = Quaternion.Slerp(headObject.rotation, target, 1f - Mathf.Exp(-aimSmoothing * Time.deltaTime));
        // suaviza la rotación de la cabeza hacia la rotación objetivo usando Slerp (interpolación esférica) con un factor de suavizado exponencial
    }

    // Soltar / recoger

    //Deja la cabeza en el suelo, delante del jugador, apuntando hacia donde apuntaba. Sigue iluminando.
    public void DropHead()
    {
        if (!IsHeadAttached || IsHeadInTransit || headObject == null) return;

        Vector3 probeStart = transform.position + transform.forward * dropDistance + Vector3.up * 1.5f;
        bool foundGround = Physics.Raycast(probeStart, Vector3.down, out RaycastHit hit, dropProbeDistance, groundMask, QueryTriggerInteraction.Ignore);

        // SEGURO: sin suelo (o en una superficie demasiado inclinada) la cabeza NO se suelta.
        if (requireGroundToDrop && (!foundGround || Vector3.Angle(hit.normal, Vector3.up) > maxDropSlope))
        {
            if (UIManager.Instance != null) UIManager.Instance.ShowMessage(noGroundMessage);// avisa al jugador que no hay dónde apoyar la cabeza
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
        if (lookDir.sqrMagnitude > 0.0001f)// si la dirección de mira es casi cero, no hace nada (evita errores de normalización)
        {
            Quaternion look = Quaternion.LookRotation(lookDir.normalized);// la rotación que apunta hacia el punto de mira
            Vector3 le = look.eulerAngles;// los ángulos de Euler de la rotación de mira (pitch, yaw, roll)
            targetRot = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0f, le.x), -maxHeadPitch, maxHeadPitch), le.y, 0f);
            // limita el pitch de la cabeza para que no se doble demasiado hacia arriba o hacia abajo, y mantiene el yaw y roll = 0
        }
        else
        {
            targetRot = headObject.rotation;// si la dirección de mira es casi cero, mantiene la rotación actual de la cabeza
        }

        if (emitter != null)// si hay un LightEmitter, ajusta el enfoque según la configuración de 'Dropped Head Focus'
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
        _lostGroundTimer = 0f;// resetea el temporizador de suelo perdido (la cabeza acaba de tocar el suelo)

        headObject.SetParent(null, true);// la cabeza se suelta del cuello (sin cambiar su posición ni rotación)
        IsHeadAttached = false;// la cabeza ya no está puesta

        if (forceLightOnWhenDropped && emitter != null && !emitter.IsOn)// si se fuerza a encender la luz al soltar la cabeza y el emisor existe y está apagado
        {
            emitter.SetOn(true);// enciende la luz de la cabeza suelta
            EventBus.RaiseLightToggled(true);// avisa al resto del juego que la luz está encendida
        }

        SetHeadlessVisuals(true);// activa los objetos que solo se ven sin cabeza 
        if (playerController != null) playerController.PlayDropHeadAnimation();// reproduce la animación de soltar la cabeza
        EventBus.RaiseHeadDetached(true);// avisa al resto del juego que la cabeza se ha soltado

        StartHeadFlight(targetPos, targetRot, attachAtEnd: false);// inicia el vuelo de la cabeza hacia el suelo, apuntando al punto de mira
    }

    
    // A qué punto del mundo debe mirar la cabeza al quedar en 'headPos'. Devuelve también el Illuminable elegido (o null).
    
    private void ComputeDropAim(Vector3 headPos, out Vector3 point, out Illuminable target)
    // calcula el punto del mundo al que debe mirar la cabeza al quedar en 'headPos', según el modo de apuntado al soltar la cabeza
    {
        target = null;// el Illuminable elegido (si hay alguno) o null
        point = _hasAimPoint ? _lastAimPoint : headPos + transform.forward * 5f;// el punto de mira por defecto (si no hay un punto de mira válido, apunta 5 metros delante del jugador)

        if (dropAimMode == DropAimMode.KeepAimPoint || CurrentMode == null) return;// si el modo de apuntado es KeepAimPoint o no hay un modo de luz actual, no hace nada más

        float maxDist = emitter != null ? emitter.Range : 20f;// la distancia máxima a la que puede apuntar la cabeza suelta (la misma que el rango del LightEmitter, o 20 metros si no hay emisor)
        Illuminable best = null;// el Illuminable más cercano o el último iluminado, según el modo de apuntado

        if (dropAimMode == DropAimMode.SnapToLastIlluminated)// si el modo de apuntado es SnapToLastIlluminated, busca el último Illuminable iluminado por el emisor
        {
            foreach (var ill in Illuminable.All)// recorre todos los Illuminable existentes
            {
                if (ill == null || !ill.Accepts(CurrentMode) || ill.LastLitBy != emitter) continue;// si el Illuminable es nulo, no acepta el modo de luz actual o no fue iluminado por el emisor actual, lo ignora
                if (Time.time - ill.LastLitTime > snapMemorySeconds) continue;// si ha pasado demasiado tiempo desde que fue iluminado, lo ignora
                if (Vector3.Distance(ill.LitCenter, headPos) > maxDist) continue; // desde el suelo no lo alcanzaría
                if (best == null || ill.LastLitTime > best.LastLitTime) best = ill;// si es el primero o el más reciente, lo guarda como el mejor
            }
        }
        else // SnapToNearestIlluminable
        {
            float bestDist = maxDist;// la distancia al Illuminable más cercano (inicialmente el máximo permitido)
            foreach (var ill in Illuminable.All)// recorre todos los Illuminable existentes
            {
                if (ill == null || !ill.Accepts(CurrentMode)) continue;// si el Illuminable es nulo o no acepta el modo de luz actual, lo ignora
                float d = Vector3.Distance(ill.LitCenter, headPos);// calcula la distancia al Illuminable desde la posición de la cabeza
                if (d <= bestDist) { bestDist = d; best = ill; }// si está más cerca que el mejor hasta ahora, lo guarda como el mejor
            }
        }

        if (best != null)// si encontró un Illuminable válido, apunta hacia su centro iluminado
        {
            target = best;//    asigna el Illuminable elegido
            point = best.LitCenter;//    asigna el punto del mundo al que debe mirar la cabeza
        }
    }

    
    // Hace volver la cabeza al cuello SIN importar la distancia (el seguro). También sirve para llamarla desde otros scripts
    // (un botón de "recuperar cabeza", una trampa, un reinicio...)
    public void RecallHead(bool showMessage = true)
    {
        if (IsHeadAttached || _returning || headObject == null || headSocket == null) return;// si la cabeza ya está unida, está regresando o no hay objetos válidos, no hace nada

        if (showMessage && UIManager.Instance != null) UIManager.Instance.ShowMessage(recalledMessage);// avisa al jugador que la cabeza volvió al cuello
        if (playerController != null) playerController.PlayAttachHeadAnimation();// reproduce la animación de recoger la cabeza
        StartHeadFlight(headSocket.position, headSocket.rotation, attachAtEnd: true);// inicia el vuelo de la cabeza hacia el cuello, apuntando a la posición y rotación del socket
    }

    // Vigila a la cabeza suelta: si cae al vacío, se queda sin suelo o se aleja demasiado, vuelve sola.
    private void UpdateHeadSafety()
    {
        if (!autoRecallLostHead || IsHeadAttached || IsHeadInTransit || headObject == null) return;
        // si no se debe vigilar la cabeza suelta, o está puesta, en vuelo o no hay objeto válido, no hace nada

        Vector3 hp = headObject.position;// la posición de la cabeza suelta

        if (Vector3.Distance(hp, transform.position) > maxHeadDistance ||// si la cabeza suelta está demasiado lejos del jugador
            hp.y < transform.position.y - voidDepth)
        {
            RecallHead();
            return;
        }

        // Comprobación de suelo bajo la cabeza, no cada frame (barato).
        _safetyTimer += Time.deltaTime;
        if (_safetyTimer < 0.25f) return;// comprueba el suelo cada 0.25 segundos
        float dt = _safetyTimer;// guarda el tiempo transcurrido desde la última comprobación
        _safetyTimer = 0f;// resetea el temporizador de seguridad

        bool supported = Physics.Raycast(hp + Vector3.up * 0.2f, Vector3.down,
            headGroundCheckDistance + 0.2f + headGroundOffset, groundMask, QueryTriggerInteraction.Ignore);// comprueba si hay suelo bajo la cabeza suelta
                                                                                                           // (un poco por encima de ella,
                                                                                                           // para evitar que se quede colgando en el aire)

        _lostGroundTimer = supported ? 0f : _lostGroundTimer + dt;// si hay suelo, resetea el temporizador de suelo perdido
                                                                  // si no, lo incrementa con el tiempo transcurrido

        if (_lostGroundTimer >= lostGroundSeconds)// si la cabeza suelta lleva demasiado tiempo sin suelo, la devuelve al cuello
        {
            _lostGroundTimer = 0f;
            RecallHead();
        }
    }

    //Recoge la cabeza si está a menos de headPickupRange
    public void PickUpHead()
    {
        if (IsHeadAttached || IsHeadInTransit || headObject == null || headSocket == null) return;
        if (!CanPickUpHead) return;

        // Opcional: recoger la cabeza gasta carga (nunca bloquea la recogida; el seguro RecallHead() tampoco cobra).
        if (focusCharge != null) focusCharge.ChargeHeadPickup();

        if (playerController != null) playerController.PlayAttachHeadAnimation();// reproduce la animación de recoger la cabeza
        StartHeadFlight(headSocket.position, headSocket.rotation, attachAtEnd: true);
        // inicia el vuelo de la cabeza hacia el cuello, apuntando a la posición y rotación del socket
    }

    private void StartHeadFlight(Vector3 toPos, Quaternion toRot, bool attachAtEnd)
    {
        _returning = attachAtEnd;// si se va a volver al cuello, se marca como "regresando"
        if (_flightRoutine != null) StopCoroutine(_flightRoutine);// si ya hay un vuelo en curso, se detiene
        _flightRoutine = StartCoroutine(HeadFlightRoutine(toPos, toRot, attachAtEnd));
        // inicia la rutina de vuelo de la cabeza hacia la posición y rotación deseadas, y si se debe adjuntar al final
    }

    private IEnumerator HeadFlightRoutine(Vector3 toPos, Quaternion toRot, bool attachAtEnd)
    {
        IsHeadInTransit = true;

        Vector3 fromPos = headObject.position;// posición inicial de la cabeza
        Quaternion fromRot = headObject.rotation;// rotación inicial de la cabeza
        float t = 0f;// tiempo normalizado de 0 a 1 para la interpolación del vuelo
        float duration = Mathf.Max(0.01f, headFlightDuration);// duración del vuelo (no puede ser cero para evitar división por cero)

        while (t < 1f)// mientras el tiempo normalizado sea menor que 1, se actualiza la posición y rotación de la cabeza
        {
            t += Time.deltaTime / duration;// incrementa el tiempo normalizado según el tiempo transcurrido y la duración del vuelo
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));// suaviza la interpolación del vuelo con SmoothStep
                                                                 // (acelera al inicio y desacelera al final)

            // En la vuelta al cuello el destino se mueve con el jugador: se vuelve a leer cada frame.
            Vector3 endPos = attachAtEnd ? headSocket.position : toPos;
            Quaternion endRot = attachAtEnd ? headSocket.rotation : toRot;// en la vuelta al cuello el destino se mueve con el jugador:
                                                                          // se vuelve a leer cada frame.

            Vector3 p = Vector3.Lerp(fromPos, endPos, k);// interpola linealmente la posición de la cabeza entre la posición inicial y final según el tiempo normalizado
            p.y += Mathf.Sin(k * Mathf.PI) * headFlightArcHeight;// añade un arco vertical a la trayectoria de la cabeza para que suba y baje suavemente
                                                                 // (seno de 0 a π)
            headObject.SetPositionAndRotation(p, Quaternion.Slerp(fromRot, endRot, k));// interpola suavemente la rotación de la cabeza entre la rotación inicial y final
                                                                                       // según el tiempo normalizado
            yield return null;// espera al siguiente frame para continuar la rutina
        }

        if (attachAtEnd)// si se debe adjuntar la cabeza al final del vuelo (al cuello), se hace y se actualiza el estado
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
            headObject.SetPositionAndRotation(toPos, toRot);// asegura que la cabeza quede exactamente en la posición
                                                            // y rotación final si no se adjunta al cuello
        }

        IsHeadInTransit = false;
        _returning = false;
        _flightRoutine = null;
    }

    //Al reiniciar el intento la cabeza vuelve al cuello al instante
    private void HandleLevelRestarted()
    {
        if (_flightRoutine != null) StopCoroutine(_flightRoutine);// si hay un vuelo en curso, se detiene
        _flightRoutine = null;// se resetea la referencia a la rutina de vuelo
        IsHeadInTransit = false;// se indica que la cabeza ya no está en vuelo
        _returning = false;// se indica que la cabeza ya no está regresando al cuello

        if (!IsHeadAttached && headObject != null && headSocket != null)
        // si la cabeza no está puesta y hay objetos válidos, se vuelve a colocar al cuello
        {
            headObject.SetParent(headSocket, false);
            headObject.localPosition = Vector3.zero;
            headObject.localRotation = Quaternion.identity;
            IsHeadAttached = true;
            SetHeadlessVisuals(false);
            EventBus.RaiseHeadDetached(false);
        }
    }

    private void SetHeadlessVisuals(bool headless)// activa o desactiva los objetos que solo se ven sin cabeza 
    {
        if (activeWhileHeadless == null) return;// si no hay objetos asignados, no hace nada
        foreach (var go in activeWhileHeadless)
            if (go != null) go.SetActive(headless);// activa o desactiva cada objeto según el estado de headless
    }

    // Pista en pantalla

    private void UpdateHint()// actualiza la pista en pantalla según el estado de la cabeza y la entrada del jugador
    {
        bool shouldShow = CanPickUpHead && !GameplayInput.IsBlocked;// si se puede recoger la cabeza y la entrada no está bloqueada, se debe mostrar la pista
        if (shouldShow == _hintVisible) return;// si el estado de la pista no ha cambiado, no hace nada
        _hintVisible = shouldShow;

        if (UIManager.Instance == null) return;// si no hay un UIManager, no hace nada
        if (shouldShow) UIManager.Instance.ShowHint($"[{dropOrPickUpHeadKey}] Recoger cabeza");// si se debe mostrar la pista, se muestra con el texto correspondiente
        else UIManager.Instance.HideHint();// si no se debe mostrar la pista, se oculta
    }

    private void HideHint()
    {
        if (!_hintVisible) return;// si la pista ya está oculta, no hace nada
        _hintVisible = false;// se marca la pista como oculta
        if (UIManager.Instance != null) UIManager.Instance.HideHint();// si hay un UIManager, se oculta la pista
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
