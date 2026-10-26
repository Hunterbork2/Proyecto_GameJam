using System;
using UnityEngine;

/// <summary>
/// Cortina de sombra circular. El centro (normalmente la salida del nivel) queda
/// SEGURO; el radio "seguro" alrededor de ese centro se va achicando con el tiempo
/// a 'closingSpeed' unidades por segundo. Todo lo que quede FUERA del radio actual
/// se considera cubierto por la sombra: si el jugador queda ahí, dispara OnPlayerCaught.
///
/// Este script no dibuja nada por sí solo — expone CurrentRadius y el evento
/// OnRadiusChanged para que lo conectes a tu propio efecto visual (ej: un shader de
/// máscara circular vía MaterialPropertyBlock, un Decal Projector, un VFX Graph, o
/// simplemente escalar un mesh de anillo). Si tu shader lee el radio como un float,
/// podés asignar 'shadowVisual' + el nombre de la property y listo, se lo empuja solo.
/// </summary>
public class ShadowWall : MonoBehaviour
{
    [Header("Centro y forma")]
    [Tooltip("El punto que queda seguro y hacia el que se cierra la sombra — normalmente la salida del nivel.")]
    [SerializeField] private Transform exitCenter;
    [Tooltip("Radio inicial, en unidades de mundo. Tiene que cubrir cómodamente todo el nivel al arrancar (nada debería quedar 'atrapado' de entrada).")]
    [SerializeField] private float initialRadius = 60f;
    [Tooltip("Radio mínimo al que se detiene el cierre — deja un margen de seguridad justo alrededor de la salida en vez de cerrarse a 0.")]
    [SerializeField] private float minRadius = 2f;

    [Header("Cierre")]
    [Tooltip("Unidades de radio que se cierran por segundo. Es el dial principal para ajustar la presión de tiempo de la mecánica.")]
    [SerializeField] private float closingSpeed = 1.5f;

    [Header("Jugador")]
    [Tooltip("Se autocompleta buscando el tag 'Player' si lo dejás vacío.")]
    [SerializeField] private Transform playerRef;

    [Header("Visual (opcional)")]
    [Tooltip("Camino MÁS SIMPLE y fácil de debuggear: arrastrá acá DIRECTO el asset de Material que le pusiste al plano (no el GameObject ni el Renderer). Si lo asignás, se usa este en vez del de abajo. Ventaja: durante Play mode podés abrir este mismo material en el Inspector y ver '_Radius'/'_Center' cambiando en vivo, cuadro a cuadro — si no cambian ahí, el problema está en que Activate() nunca se llamó o exitCenter está vacío, no en la conexión del shader.")]
    [SerializeField] private Material shadowMaterial;
    [Tooltip("Alternativa vía MaterialPropertyBlock (evita mutar el asset de Material compartido). Solo se usa si 'Shadow Material' de arriba está vacío.")]
    [SerializeField] private Renderer shadowVisual;
    [SerializeField] private string radiusShaderProperty = "_Radius";
    [SerializeField] private string centerShaderProperty = "_Center";

    [Header("Debug")]
    [Tooltip("Loguea CurrentRadius en la consola cada frame mientras está activa. Útil para confirmar si el radio realmente está bajando en el script (y el problema está en la conexión al material) o si ni siquiera está bajando acá (Update() no está corriendo, o closingSpeed/Time.timeScale están en 0).")]
    [SerializeField] private bool logRadiusToConsole = false;

    /// <summary>Radio "seguro" actual — todo lo que esté más lejos del centro que esto está cubierto por la sombra.</summary>
    public float CurrentRadius { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>Se dispara cada frame que la sombra está activa, con el nuevo CurrentRadius — conectalo a tu visual.</summary>
    public event Action<float> OnRadiusChanged;
    /// <summary>Se dispara UNA vez cuando el jugador queda fuera del radio seguro.</summary>
    public event Action OnPlayerCaught;

    private MaterialPropertyBlock _mpb;

    private void Awake()
    {
        if (playerRef == null)
        {
            var go = GameObject.FindGameObjectWithTag("Player");
            if (go != null) playerRef = go.transform;
        }
        CurrentRadius = initialRadius;
    }

    /// <summary>Arranca (o reinicia) el cierre desde initialRadius. Llamado por ShadowEncounterManager.</summary>
    public void Activate()
    {
        CurrentRadius = initialRadius;
        IsActive = true;
        PushRadiusToVisual();
    }

    /// <summary>Detiene el cierre y vuelve al radio inicial (oculto/inofensivo). Llamado al revertir la secuencia.</summary>
    public void Deactivate()
    {
        IsActive = false;
        CurrentRadius = initialRadius;
        PushRadiusToVisual();
    }

    private void Update()
    {
        if (!IsActive || exitCenter == null) return;

        CurrentRadius = Mathf.Max(minRadius, CurrentRadius - closingSpeed * Time.deltaTime);
        PushRadiusToVisual();
        OnRadiusChanged?.Invoke(CurrentRadius);

        if (logRadiusToConsole)
            Debug.Log($"[ShadowWall] CurrentRadius = {CurrentRadius:F2} (closingSpeed={closingSpeed}, deltaTime={Time.deltaTime:F4}, timeScale={Time.timeScale})", this);

        if (playerRef == null) return;

        float distFromCenter = Vector3.Distance(FlattenY(playerRef.position), FlattenY(exitCenter.position));
        if (distFromCenter > CurrentRadius)
        {
            // Se desactiva antes de invocar el evento para no disparar OnPlayerCaught
            // varias veces mientras ShadowEncounterManager resuelve la reversión.
            IsActive = false;
            OnPlayerCaught?.Invoke();
        }
    }

    // Ignora diferencias de altura: la sombra es un círculo sobre el plano del nivel,
    // no una esfera — si tu nivel tiene desniveles marcados, ajustá esto si hace falta.
    private static Vector3 FlattenY(Vector3 v) => new Vector3(v.x, 0f, v.z);

    private void PushRadiusToVisual()
    {
        if (shadowMaterial != null)
        {
            // Camino directo: muta el asset de Material en runtime (no persiste al
            // salir de Play mode, comportamiento normal de Unity). Si tenés el
            // material abierto en el Inspector mientras jugás, vas a ver estos
            // valores cambiar en vivo — la forma más rápida de confirmar que
            // ShadowWall SÍ está corriendo y llegando hasta acá.
            shadowMaterial.SetFloat(radiusShaderProperty, CurrentRadius);
            if (exitCenter != null)
                shadowMaterial.SetVector(centerShaderProperty, exitCenter.position);
            return;
        }

        if (shadowVisual == null) return;

        // Se crea acá (perezosamente) la primera vez que hace falta, en vez de en
        // Awake o en la declaración del campo: Unity NO permite instanciar un
        // MaterialPropertyBlock desde el constructor/inicializador de un
        // MonoBehaviour (es justo el error "CreateImpl is not allowed..." que
        // tiraba antes) — solo está permitido dentro de un método normal.
        if (_mpb == null) _mpb = new MaterialPropertyBlock();

        shadowVisual.GetPropertyBlock(_mpb);
        _mpb.SetFloat(radiusShaderProperty, CurrentRadius);
        if (exitCenter != null)
            _mpb.SetVector(centerShaderProperty, exitCenter.position);
        shadowVisual.SetPropertyBlock(_mpb);
    }

    // Mismo patrón que EnemyBase.OnDrawGizmosSelected: solo se dibuja con el
    // objeto seleccionado en la Hierarchy, para no ensuciar la escena.
    private void OnDrawGizmosSelected()
    {
        if (exitCenter == null) return;

        // Radio actual: en Play mode es el que se está cerrando en vivo; fuera de
        // Play mode se muestra el inicial, para poder ubicarlo/ajustarlo en el editor.
        float radiusToShow = Application.isPlaying ? CurrentRadius : initialRadius;
        Gizmos.color = new Color(1f, 0.6f, 0f, 1f); // naranja
        DrawFlatCircle(exitCenter.position, radiusToShow, 64);

        // Radio mínimo: el límite al que se detiene el cierre.
        Gizmos.color = Color.red;
        DrawFlatCircle(exitCenter.position, minRadius, 64);

        // Fuera de Play mode, además mostrar el radio inicial como referencia
        // (para chequear que cubre TODO el nivel antes de probarlo).
        if (!Application.isPlaying)
        {
            Gizmos.color = new Color(0f, 1f, 1f, 0.6f); // cian
            DrawFlatCircle(exitCenter.position, initialRadius, 64);
        }
    }

    // Dibuja un círculo plano en el plano XZ (ignora la altura), consistente con
    // que la sombra misma se calcula ignorando Y (ver FlattenY más arriba).
    private static void DrawFlatCircle(Vector3 center, float radius, int segments)
    {
        if (radius <= 0f) return;

        Vector3 prevPoint = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float angle = (i / (float)segments) * Mathf.PI * 2f;
            Vector3 nextPoint = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            Gizmos.DrawLine(prevPoint, nextPoint);
            prevPoint = nextPoint;
        }
    }
}
