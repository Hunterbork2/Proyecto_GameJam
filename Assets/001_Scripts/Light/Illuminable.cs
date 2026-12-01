using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;


// BASE de todo lo que reacciona a la luz. Averigua si algún LightEmitter encendido (y del tipo
// correcto) lo está alcanzando, y expone ese estado con eventos. Las clases hijas deciden QUÉ
// pasa: LightActivatedObject (NPCs, animaciones, ambiente: funcionan solo mientras se iluminan) y
// LightRevealedObject (cosas que no existen hasta iluminarlas: pistas, puentes, tinta UV).
// Si quieres algo a medida, puedes usar esta clase sola y enganchar los UnityEvents desde el Inspector.

// IsLit       -> la luz lo está tocando AHORA (puede parpadear).
// IsActivated -> estuvo iluminado 'timeToActivate' segundos seguidos, y no pasó 'graceTime' sin luz.
//                  Es el que dispara los eventos "serios" y el que usan las hijas.

public class Illuminable : MonoBehaviour
{
    public static readonly List<Illuminable> All = new List<Illuminable>();

    [Header("Qué luz lo afecta")]
    [Tooltip("Tipos de luz que lo activan (ej: solo Ultravioleta). Vacío = cualquier luz lo activa.")]
    [SerializeField] protected List<LightModeSO> acceptedModes = new List<LightModeSO>();
    [Tooltip("Radio de cada punto de iluminación (metros). El objeto cuenta como iluminado si el haz toca esta ESFERA, no solo el punto exacto: da margen al apuntar. Es el radio que dibujan las esferas del Gizmo.")]
    [SerializeField, Min(0f)] protected float litPointRadius = 0.3f;
    [Tooltip("Puntos que se comprueban contra el haz (ej: la cabeza y los pies de un NPC). Si cualquiera está iluminado, el objeto lo está. Vacío = el propio transform.")]
    [SerializeField] protected Transform[] litPoints;

    [Header("Enfoque (haz concentrado)")]
    [Tooltip("Si está tildado, SOLO reacciona cuando lo ilumina el haz CONCENTRADO (el jugador mantiene el botón de enfocar, ver PlayerLightController). Un haz normal, aunque lo toque, no lo activa. Vale para todo lo que hereda de Illuminable: LightActivatedObject, LightRevealedObject, el 'requiredIllumination' de los pickups, etc. Recuerda: al enfocar el cono se cierra, así que hay que apuntar bien.")]
    [SerializeField] protected bool requiresFocusedBeam = false;
    [Tooltip("Qué tan concentrado debe estar el haz (0..1) para contar. 1 = enfoque máximo; 0.9 deja un pequeño margen mientras se concentra.")]
    [SerializeField, Range(0.05f, 1f)] protected float focusThreshold = 0.9f;
    [Tooltip("Cuántas barras de carga cuesta ACTIVARLO con el haz concentrado (cuando FocusCharge está en PerActivation o Both). -1 = el coste por defecto de FocusCharge; 0 = gratis. Se paga al activarse (al gatillar sus eventos), no mientras lo iluminas.")]
    [SerializeField, Min(-1f)] protected float focusCostBars = -1f;

    [Header("Tiempos")]
    [Tooltip("Segundos de luz continua necesarios para activarse. 0 = instantáneo. Útil para 'mantén la linterna sobre la cerradura'.")]
    [SerializeField] protected float timeToActivate = 0f;
    [Tooltip("Segundos que sigue activado después de que la luz se va (evita parpadeos cuando el haz roza el borde).")]
    [SerializeField] protected float graceTime = 0.25f;
    [Tooltip("Cada cuántos segundos se recalcula la iluminación (más alto = más barato, menos preciso).")]
    [SerializeField] private float checkInterval = 0.08f;
    [Tooltip("Una vez activado, ya no se desactiva nunca (ej: una pista que, una vez descubierta, queda a la vista).")]
    [SerializeField] protected bool stayActivatedForever = false;

    [Header("Transición visual")]
    [Tooltip("Segundos que tarda en llegar a 'del todo activo' (Visual01 sube de 0 a 1). Lo usan las hijas para disolver, acelerar animaciones, subir el volumen...")]
    [SerializeField, Min(0.01f)] protected float fadeInSeconds = 0.5f;
    [Tooltip("Segundos que tarda en apagarse del todo cuando la luz se va (después del Grace Time).")]
    [SerializeField, Min(0.01f)] protected float fadeOutSeconds = 0.8f;

    [Header("Eventos (opcionales, para conectar desde el Inspector)")]
    public UnityEvent onLit;          // la luz empezó a tocarlo
    public UnityEvent onUnlit;        // la luz dejó de tocarlo
    public UnityEvent onActivated;    // se completó la activación
    public UnityEvent onDeactivated;  // se desactivó

    [Header("Gizmos")]
    [Tooltip("Dibuja siempre (no solo al seleccionar)")]
    [SerializeField] private bool alwaysShowGizmos = false;

    //La luz lo está tocando ahora mismo.
    public bool IsLit { get; private set; }
    //Activación completada (ver cabecera).
    public bool IsActivated { get; private set; }
    //0..1 de cuánto falta para activarse — para barras de progreso o efectos.
    public float Progress01 { get; private set; }
    
    // 0..1 SUAVIZADO: sube mientras se carga/ilumina y baja al irse la luz, a la velocidad de Fade In / Fade Out.
    // Es el porcentaje que se ve en los Gizmos y el que usan las hijas para la transición gradual.
    
    public float Visual01 { get; private set; }
    //true si lo toca un haz del tipo correcto pero NO está lo bastante concentrado (requiere enfoque). Útil para pistas de UI
    public bool NeedsFocus { get; private set; }
    public bool RequiresFocusedBeam => requiresFocusedBeam;
    public float FocusCostBars => focusCostBars;
    //>true si el haz está concentrado pero NO hay cargas para pagar su coste (solo en PerActivation / Both)
    public bool LacksFocusCharge { get; private set; }
    //Última linterna que lo iluminó (aunque ya no lo haga) y cuándo (Time.time). Lo usa la cabeza al soltarse para mirar al "último iluminado"
    public LightEmitter LastLitBy { get; private set; }
    public float LastLitTime { get; private set; } = float.NegativeInfinity;
    //Centro de sus puntos de iluminación (a dónde apunta la cabeza al auto-mirarlo)
    public Vector3 LitCenter
    {
        get
        {
            if (litPoints == null || litPoints.Length == 0) return transform.position;
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var p in litPoints) { if (p == null) continue; sum += p.position; n++; }
            return n > 0 ? sum / n : transform.position;
        }
    }
    //Tipo de luz que lo está iluminando (null si ninguna)
    public LightModeSO CurrentMode { get; private set; }
    //True si ya se activó al menos una vez desde que empezó el nivel
    public bool HasEverActivated { get; private set; }

    private float _litTimer;
    private float _unlitTimer;
    private float _nextCheck;
    private LightEmitter _litBy;


    protected virtual void Awake() //Funcion protejida(solo a clases derivadas de esta) Virtual para que las hijas puedan añadir cosas a Awake() sin olvidarse de llamar a base.Awake()
    {
        All.Add(this);//Añadir la instancia de la clase a la lista de todas las instancias de Illuminable
        if (litPoints == null || litPoints.Length == 0) litPoints = new[] { transform };//Si no hay puntos de iluminación, usar el propio transform como punto de iluminación
        _nextCheck = Random.value * checkInterval; // desfasa los objetos para no comprobarlos todos el mismo frame
    }

    protected virtual void OnDestroy()
    {
        All.Remove(this);//Quitar la instancia de la clase de la lista de todas las instancias de Illuminable
    }

    private void Update()
    {
        if (Time.time >= _nextCheck)//Si ha pasado el tiempo de checkInterval desde la última comprobación, evaluar si está iluminado
        {
            _nextCheck = Time.time + checkInterval;//Actualizar el tiempo de la próxima comprobación
            Evaluate();
        }

        Tick(Time.deltaTime);
    }

    public bool Accepts(LightModeSO mode)//Devuelve true si el modo de luz pasado es aceptado por este objeto iluminable
    {
        if (mode == null) return false;
        return acceptedModes.Count == 0 || acceptedModes.Contains(mode);//Si no hay modos aceptados, acepta cualquier modo. Si hay modos aceptados, devuelve true si el modo pasado está en la lista de modos aceptados
    }

    private void Evaluate()
    {
        bool litNow = false;
        LightModeSO modeNow = null;
        LightEmitter litByNow = null;
        bool needsFocusNow = false;
        bool lacksChargeNow = false;

        var emitters = LightEmitter.Active;//Lista de todos los emisores de luz activos en la escena
        for (int e = 0; e < emitters.Count && !litNow; e++)//Recorrer todos los emisores de luz activos hasta que se encuentre uno que ilumine este objeto
        {
            LightEmitter emitter = emitters[e];//Obtener el emisor de luz actual
            if (!Accepts(emitter.Mode)) continue;//Si el emisor de luz no es aceptado por este objeto, pasar al siguiente

            for (int p = 0; p < litPoints.Length; p++)//Recorrer todos los puntos de iluminación de este objeto
            {
                if (litPoints[p] == null) continue;//Si el punto de iluminación es nulo, pasar al siguiente
                if (emitter.Illuminates(litPoints[p].position, transform, out _, litPointRadius))//Si el emisor de luz ilumina el punto de iluminación actual, marcar este objeto como iluminado
                {
                    // Lo alcanza el haz, pero este objeto exige que esté concentrado y todavía no lo está.
                    if (requiresFocusedBeam && emitter.Focus < focusThreshold)
                    {
                        needsFocusNow = true;
                        break;
                    }

                    // Con coste por activación, para ACTIVARSE hay que poder pagarlo (una vez activo ya no se vuelve a comprobar).
                    if (requiresFocusedBeam && !IsActivated && !CanPayFocusCost())
                    {
                        needsFocusNow = true;
                        lacksChargeNow = true;
                        break;
                    }

                    litNow = true;
                    modeNow = emitter.Mode;
                    litByNow = emitter;
                    break;
                }
            }
        }

        CurrentMode = modeNow;//El modo de luz actual es el modo del emisor de luz que ilumina este objeto
        _litBy = litNow ? litByNow : null;//Si el objeto está iluminado, el emisor de luz que lo ilumina es el emisor de luz actual. Si no está iluminado, no hay emisor de luz que lo ilumine
        NeedsFocus = !litNow && needsFocusNow;//Si el objeto no está iluminado y necesita enfoque, NeedsFocus es true. Si el objeto está iluminado o no necesita enfoque, NeedsFocus es false
        LacksFocusCharge = !litNow && lacksChargeNow;
        if (litNow)//Si el objeto está iluminado, actualizar la última vez que fue iluminado y el emisor de luz que lo iluminó
        {
            LastLitBy = litByNow;//Actualizar el emisor de luz que lo iluminó
            LastLitTime = Time.time;//Actualizar la última vez que fue iluminado
        }

        if (litNow == IsLit) return;//Si el estado de iluminación actual es igual al estado de iluminación anterior, no hacer nada
        IsLit = litNow;

        if (IsLit) { OnLitStarted(); onLit.Invoke(); }//Si el objeto está iluminado, llamar al método OnLitStarted y disparar el evento onLit
        else       { OnLitEnded();   onUnlit.Invoke(); }//Si el objeto no está iluminado, llamar al método OnLitEnded y disparar el evento onUnlit
    }

    private void Tick(float dt)//Actualizar el estado de activación y la transición visual del objeto iluminable
    {
        if (IsLit)
        {
            _unlitTimer = 0f;
            _litTimer += dt;

            if (!IsActivated && _litTimer >= timeToActivate) SetActivated(true);
        }
        else
        {
            _unlitTimer += dt;

            // Durante el 'Grace Time' el progreso se CONGELA (no baja): un temblor del pulso o rozar el borde del haz
            // un instante ya no te obliga a empezar de cero.
            if (_unlitTimer > graceTime) _litTimer = Mathf.Max(0f, _litTimer - dt);

            if (IsActivated && !stayActivatedForever && _unlitTimer >= graceTime)
            {
                _litTimer = 0f;
                SetActivated(false);
            }
        }

        Progress01 = IsActivated ? 1f : (timeToActivate <= 0f ? 0f : Mathf.Clamp01(_litTimer / timeToActivate));//0..1 de cuánto falta para activarse (para barras de progreso o efectos)

        float goal = Progress01;
        float duration = goal > Visual01 ? fadeInSeconds : fadeOutSeconds;
        float newVisual = Mathf.MoveTowards(Visual01, goal, dt / Mathf.Max(0.01f, duration));//0..1 SUAVIZADO: sube mientras se carga/ilumina y baja al irse la luz, a la velocidad de Fade In / Fade Out
        if (!Mathf.Approximately(newVisual, Visual01))//Si el valor de Visual01 ha cambiado, actualizarlo y llamar al método OnVisualChanged
        {
            Visual01 = newVisual;
            OnVisualChanged(Visual01);//Llamar al método OnVisualChanged para que las clases hijas puedan reaccionar al cambio de Visual01
        }
    }

    private void SetActivated(bool value)//Actualizar el estado de activación del objeto iluminable y disparar los eventos correspondientes
    {
        if (IsActivated == value) return;//Si el estado de activación actual es igual al estado de activación anterior, no hacer nada
        IsActivated = value;//Actualizar el estado de activación del objeto iluminable

        if (value)
        {
            bool first = !HasEverActivated;//Si es la primera vez que se activa, first es true. Si ya se ha activado antes, first es false
            HasEverActivated = true;//Actualizar el estado de HasEverActivated a true
            OnActivated(first);//Llamar al método OnActivated para que las clases hijas puedan reaccionar a la activación
            onActivated.Invoke();//Disparar el evento onActivated para que otros objetos puedan reaccionar a la activación
            EventBus.RaiseIlluminated(this, CurrentMode);//Disparar el evento OnIlluminated del EventBus para notificar a otros objetos que este objeto ha sido activado
        }
        else
        {
            OnDeactivated();//Llamar al método OnDeactivated para que las clases hijas puedan reaccionar a la desactivación
            onDeactivated.Invoke();//Disparar el evento onDeactivated para que otros objetos puedan reaccionar a la desactivación
            EventBus.RaiseUnilluminated(this);//Disparar el evento OnUnilluminated del EventBus para notificar a otros objetos que este objeto ha sido desactivado
        }
    }

    //Fuerza la activación sin luz (ej: un puzzle resuelto que 'enciende' algo)
    public void ForceActivate() => SetActivated(true);

    // --- Ganchos para las clases hijas ---
    private bool CanPayFocusCost()
    {
        var fc = FocusCharge.Active;
        if (fc == null || !fc.ChargesPerActivation) return true;
        return fc.CanAfford(fc.CostFor(this));
    }

    //Se llama cada vez que cambia Visual01 (solo mientras está en transición)
    protected virtual void OnVisualChanged(float visual01) { }
    protected virtual void OnLitStarted() { }
    protected virtual void OnLitEnded() { }
    
    protected virtual void OnActivated(bool firstTime) { }
    protected virtual void OnDeactivated() { }

    private void OnDrawGizmos()
    {
        if (alwaysShowGizmos) DrawGizmoContent();
    }

    private void OnDrawGizmosSelected()
    {
        DrawGizmoContent();
    }

    //Verde = activado, amarillo = iluminado pero aún cargando, gris = a oscuras. Las hijas añaden sus enlaces
    protected virtual void DrawGizmoContent()
    {
        // Naranja = lo toca un haz normal pero necesita el haz concentrado.
        Color c = IsActivated ? Color.green : (IsLit ? Color.yellow : (NeedsFocus ? new Color(1f, 0.55f, 0.1f) : Color.gray));
        Gizmos.color = c;

        if (litPoints == null || litPoints.Length == 0)
        {
            Gizmos.DrawWireSphere(transform.position, Mathf.Max(0.05f, litPointRadius));
        }
        else
        {
            foreach (var p in litPoints)
                if (p != null) Gizmos.DrawWireSphere(p.position, Mathf.Max(0.05f, litPointRadius));
        }

        // En Play: línea hasta la linterna que lo está iluminando.
        if (_litBy != null)
        {
            Gizmos.color = _litBy.Mode != null ? _litBy.Mode.color : Color.white;
            Gizmos.DrawLine(transform.position, _litBy.Origin);
        }

        if (requiresFocusedBeam)
            GizmoDraw.Label(transform.position + Vector3.up * 0.7f,
                LacksFocusCharge ? "¡sin cargas suficientes!" : (NeedsFocus ? "¡necesita haz concentrado!" : "requiere haz concentrado"), c);

        // Porcentaje de la transición (carga y desvanecimiento).
        if (Application.isPlaying && Visual01 > 0f && Visual01 < 1f)
            GizmoDraw.Label(transform.position + Vector3.up * 0.4f, $"{Visual01:P0}", c);
    }

    //Línea + punto hasta algo que este objeto muestra, oculta o activa
    protected void DrawLink(Vector3 to, Color color)
    {
        Gizmos.color = color;
        Gizmos.DrawLine(transform.position, to);
        Gizmos.DrawWireSphere(to, 0.1f);
    }
}
