using System.Collections.Generic;
using UnityEngine;


// Puente C# -> shaders. Una vez por escena. Cada frame:
//   1) recoge los LightEmitter encendidos y los empuja como variables GLOBALES (posición, rango, ángulo, color, tipo)
//      para LightRevealGround (suelo) y LightDissolve (objetos);
//   2) mantiene el MAPA DE MEMORIA del suelo: una textura vista desde arriba donde cada zona SUBE gradualmente
//      mientras el haz la toca, se mantiene unos segundos al irse la luz y luego BAJA hasta volver a su estado original.

// Por qué un mapa: así el coste es fijo (un pase por frame) sin importar cuánto se mueva la linterna ni cuántas zonas
// hayan quedado iluminadas, y el suelo "recuerda" lo que iluminaste sin guardar historial.

// AJUSTA: 'Map Center' + 'Map Size' para que el cuadrado (ver Gizmo) cubra el suelo que se va a iluminar; fuera
// del cuadrado el suelo se queda oscuro. Asume un suelo a una sola altura (Map Height).

public class LightRevealDriver : MonoBehaviour
{
    // Debe coincidir con MAX_LIGHTS en LightRevealCommon.hlsl
    private const int MaxLights = 16;

    private static readonly int PosId = Shader.PropertyToID("_LRG_Pos");// posición y rango de cada emisor activo (x,y,z = posición, w = rango)
    private static readonly int DirId = Shader.PropertyToID("_LRG_Dir");// dirección de cada emisor activo
    private static readonly int ColorId = Shader.PropertyToID("_LRG_Color");// color de cada emisor activo
    private static readonly int ModeColorsId = Shader.PropertyToID("_LRG_ModeColors");// color por tipo de luz
    private static readonly int CountId = Shader.PropertyToID("_LRG_Count");// número de emisores activos
    private static readonly int MapId = Shader.PropertyToID("_LRG_Map");// mapa de memoria del suelo
    private static readonly int MapRectId = Shader.PropertyToID("_LRG_MapRect");// rectángulo del mapa
    private static readonly int MapYId = Shader.PropertyToID("_LRG_MapY");// altura Y del mapa
    private static readonly int MapEnabledId = Shader.PropertyToID("_LRG_MapEnabled");// indica si el mapa está habilitado

    public enum MapResolution { R256 = 256, R512 = 512, R1024 = 1024, R2048 = 2048 } // resolución del mapa de memoria (cuadrado, en píxeles)

    [Header("Memoria del suelo")]
    [Tooltip("Apagado: el suelo reacciona al instante y no recuerda nada (más barato). Encendido: sube gradualmente y vuelve a su estado original.")]
    [SerializeField] private bool useGroundMemory = true;
    [Tooltip("Centro del mapa. Si lo dejas vacío usa la posición de este objeto.")]
    [SerializeField] private Transform mapCenter;
    [Tooltip("Lado del cuadrado que cubre el mapa (metros). Debe abarcar todo el suelo que se pueda iluminar.")]
    [SerializeField, Min(5f)] private float mapSize = 60f;
    [Tooltip("Altura Y del suelo (las distancias al haz se miden a esta altura). Si vale 0 y hay Map Center, usa la Y del centro.")]
    [SerializeField] private float mapHeight = 0f;
    [Tooltip("Más resolución = bordes más finos pero más memoria. 512 sobre 60 m son ~12 cm por píxel.")]
    [SerializeField] private MapResolution resolution = MapResolution.R512;

    [Header("Tiempos de la zona iluminada (segundos)")]
    [Tooltip("Lo que tarda una zona en llegar al máximo mientras la toca el haz.")]
    [SerializeField, Min(0.01f)] private float fadeInSeconds = 0.35f;
    [Tooltip("Cuánto se queda iluminada después de que la luz se va, antes de empezar a apagarse.")]
    [SerializeField, Min(0f)] private float holdSeconds = 3f;
    [Tooltip("Lo que tarda en volver a oscurecerse del todo.")]
    [SerializeField, Min(0.01f)] private float fadeOutSeconds = 2f;

    [Header("Forma del haz sobre el suelo")]
    [Tooltip("Suavizado del borde del cono (0 = duro, 1 = muy difuso).")]
    [SerializeField, Range(0.01f, 1f)] private float edgeFeather = 0.35f;
    [Tooltip("Radio (metros) del halo siempre iluminado alrededor de la fuente (se ve la cabeza dejada en el suelo). 0 = sin halo.")]
    [SerializeField, Min(0f)] private float nearGlowRadius = 1.5f;
    [SerializeField, Min(0.01f)] private float noiseScale = 3f;
    [Tooltip("Irregularidad del borde (0 = limpio).")]
    [SerializeField, Range(0f, 1f)] private float noiseStrength = 0.35f;

    [Header("Colores por tipo de luz")]
    [Tooltip("Todos tus LightModeSO. Hace falta para que el suelo recuerde el color de una luz aunque ya esté apagada. (Id de shader entre 0 y 15.)")]
    [SerializeField] private List<LightModeSO> knownModes = new List<LightModeSO>();

    [Header("Shader del acumulador")]
    [SerializeField] private Shader accumulateShader;

    [Header("Gizmos")]
    [SerializeField] private bool drawGizmos = true;

    private readonly Vector4[] _pos = new Vector4[MaxLights];// posición y rango de cada emisor activo (x,y,z = posición, w = rango)
    private readonly Vector4[] _dir = new Vector4[MaxLights];// dirección de cada emisor activo
    private readonly Vector4[] _color = new Vector4[MaxLights];// color de cada emisor activo
    private readonly Vector4[] _modeColors = new Vector4[MaxLights];// color por tipo de luz

    private RenderTexture _read;// textura de lectura del acumulador
    private RenderTexture _write;// textura de escritura del acumulador
    private Material _accMaterial;// material del shader del acumulador
    private bool _needsRebuild;// indica si el mapa de memoria necesita ser reconstruido
    private float _idleTimer = 999f;// temporizador de inactividad
    private bool _warnedOverflow;// indica si se ha advertido sobre el desbordamiento de emisores

    private void Awake()
    {
        for (int i = 0; i < MaxLights; i++) _modeColors[i] = Vector4.one;// por defecto, todos los tipos de luz revelan el suelo en blanco
        foreach (var m in knownModes) RegisterMode(m);// registra los colores de los tipos de luz conocidos
    }

    private void OnEnable() => _needsRebuild = true;// reconstruye el mapa de memoria al activar el objeto (ej: al cargar la escena o al reiniciar un intento)

    private void OnValidate() => _needsRebuild = true;// reconstruye el mapa de memoria al cambiar algo en el inspector (ej: tamaño, resolución, shader)

    private void OnDisable()// destruye el mapa de memoria al desactivar el objeto (ej: al salir de la escena)
    {
        ReleaseMap();
        Shader.SetGlobalFloat(CountId, 0f);
        Shader.SetGlobalFloat(MapEnabledId, 0f);
    }

    private void RegisterMode(LightModeSO m)
    {
        if (m == null) return; // no hace nada si el modo es nulo
        int id = Mathf.Clamp(m.shaderId, 0, MaxLights - 1);// limita el id al rango permitido
        _modeColors[id] = new Vector4(m.color.r, m.color.g, m.color.b, 1f);// guarda el color del modo en el array de colores por tipo de luz
    }

    private void LateUpdate()
    {
        var emitters = LightEmitter.Active;// obtiene la lista de emisores activos (encendidos) en la escena
        int count = Mathf.Min(emitters.Count, MaxLights);// limita el número de emisores a procesar al máximo permitido por el shader

        if (emitters.Count > MaxLights && !_warnedOverflow)// avisa si hay más emisores activos que los que el shader puede manejar
        {
            _warnedOverflow = true;
            Debug.LogWarning($"[LightRevealDriver] Hay {emitters.Count} emisores activos y el shader solo admite {MaxLights}. Los demás no revelan el suelo (la lógica de Illuminable sigue funcionando igual).", this);
        }

        for (int i = 0; i < count; i++)
        {
            LightEmitter e = emitters[i];// obtiene el emisor activo
            LightModeSO m = e.Mode;
            RegisterMode(m);

            Vector3 p = e.Origin;// posición de la fuente de luz
            Vector3 f = e.Forward;// dirección del haz de luz
            float cosHalf = Mathf.Cos(e.SpotAngle * 0.5f * Mathf.Deg2Rad);// coseno del ángulo de corte del cono de luz (para el shader)

            _pos[i] = new Vector4(p.x, p.y, p.z, e.Range);// posición y rango de la luz
            _dir[i] = new Vector4(f.x, f.y, f.z, cosHalf);// dirección y coseno del ángulo de corte del cono de luz
            _color[i] = new Vector4(m.color.r, m.color.g, m.color.b, Mathf.Clamp(m.shaderId, 0, MaxLights - 1));// color y id del tipo de luz
        }

        Shader.SetGlobalVectorArray(PosId, _pos);
        Shader.SetGlobalVectorArray(DirId, _dir);
        Shader.SetGlobalVectorArray(ColorId, _color);
        Shader.SetGlobalVectorArray(ModeColorsId, _modeColors);
        Shader.SetGlobalFloat(CountId, count);

        if (useGroundMemory) UpdateMap(count);
        else
        {
            if (_read != null) ReleaseMap();
            Shader.SetGlobalFloat(MapEnabledId, 0f);
        }
    }

    // Mapa de memoria

    private void UpdateMap(int lightCount)
    {
        if (_needsRebuild || _read == null) BuildMap(); // se reconstruye si cambió algo en el inspector o si no se creó antes
        if (_read == null) return; // no se pudo crear (falta el shader)

        Vector3 c = mapCenter != null ? mapCenter.position : transform.position;// centro del mapa (en XZ)
        float y = Mathf.Approximately(mapHeight, 0f) && mapCenter != null ? c.y : mapHeight;// altura del suelo (donde se mide la distancia al haz)
        float half = mapSize * 0.5f;// el shader usa un rectángulo (x,z = esquina inferior izquierda, w,h = ancho y alto) para saber qué parte del mundo corresponde a la textura
        Vector4 rect = new Vector4(c.x - half, c.z - half, mapSize, mapSize);

        float dt = Time.deltaTime;// si el juego está en pausa, dt = 0 y no se procesa nada (el shader no hace nada si _AccDt = 0)
        if (lightCount > 0) _idleTimer = 0f;// si hay luz, resetea el timer de inactividad
        else _idleTimer += dt;// si no hay luz, acumula el tiempo de inactividad

        // Si no hay luz y todo ya se apagó, no hace falta procesar nada.
        bool needsWork = lightCount > 0 || _idleTimer < holdSeconds + fadeOutSeconds + 0.5f;

        if (needsWork && dt > 0f)// si hay luz o todavía hay zonas iluminadas, procesa el mapa
        {
            _accMaterial.SetVector(MapRectId, rect);
            _accMaterial.SetFloat(MapYId, y);
            _accMaterial.SetFloat("_AccDt", dt);
            _accMaterial.SetFloat("_FadeIn", fadeInSeconds);
            _accMaterial.SetFloat("_Hold", holdSeconds);
            _accMaterial.SetFloat("_FadeOut", fadeOutSeconds);
            _accMaterial.SetFloat("_EdgeFeather", edgeFeather);
            _accMaterial.SetFloat("_NearGlowRadius", nearGlowRadius);
            _accMaterial.SetFloat("_NoiseScale", noiseScale);
            _accMaterial.SetFloat("_NoiseStrength", noiseStrength);

            Graphics.Blit(_read, _write, _accMaterial);// el shader lee de _read y escribe en _write
            (_read, _write) = (_write, _read);
        }

        Shader.SetGlobalTexture(MapId, _read);// el shader LightRevealGround lee de _LRG_Map
        Shader.SetGlobalVector(MapRectId, rect);// el shader LightRevealGround necesita saber qué parte del mundo corresponde a la textura
        Shader.SetGlobalFloat(MapYId, y);// el shader LightRevealGround necesita saber a qué altura está el suelo
        Shader.SetGlobalFloat(MapEnabledId, 1f);// activa el mapa de memoria en el shader
    }

    private void BuildMap()// crea el mapa de memoria y el material del shader de acumulación
    {
        _needsRebuild = false;// resetea la bandera de reconstrucción
        ReleaseMap();// destruye el mapa viejo si existía

        if (accumulateShader == null) accumulateShader = Shader.Find("Hidden/Investigator/LightRevealAccumulate");// busca el shader si no se asignó en el inspector
        if (accumulateShader == null)// si no se encuentra, desactiva la memoria del suelo y avisa
        {
            Debug.LogError("[LightRevealDriver] No se encontró el shader 'Hidden/Investigator/LightRevealAccumulate'. Arrástralo al campo 'Accumulate Shader'.", this);
            useGroundMemory = false;// desactiva la memoria del suelo para no seguir intentando usar el shader que falta
            return;
        }

        _accMaterial = new Material(accumulateShader) { hideFlags = HideFlags.HideAndDontSave };// crea el material del shader de acumulación

        int size = (int)resolution;// crea las texturas de memoria del tamaño indicado en el inspector
        _read = CreateTexture(size);// la textura que lee el shader LightRevealGround
        _write = CreateTexture(size);// la textura que escribe el shader de acumulación
    }

    private static RenderTexture CreateTexture(int size)// crea una textura de memoria del tamaño indicado, con formato ARGBHalf (16 bits por canal) y sin mipmaps
    {
        var rt = new RenderTexture(size, size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)// formato de 16 bits por canal, sin mipmaps, lineal
        {
            filterMode = FilterMode.Bilinear,// suavizado bilineal para que los bordes del haz se vean suaves
            wrapMode = TextureWrapMode.Clamp,// no repetir la textura fuera del área del mapa
            hideFlags = HideFlags.HideAndDontSave,// no aparece en el inspector y no se guarda en la escena
            name = "LightRevealMap"
        };
        rt.Create();// crea la textura en GPU

        // Empieza todo a oscuras (estado en cero).
        RenderTexture prev = RenderTexture.active;// guarda la textura activa actual
        RenderTexture.active = rt;// hace que la textura recién creada sea la activa
        GL.Clear(false, true, Color.clear);//   limpia la textura a negro (0,0,0,0)
        RenderTexture.active = prev;
        return rt;
    }

    private void ReleaseMap()// destruye las texturas de memoria y el material del shader de acumulación
    {
        if (_read != null) { _read.Release(); Destroy(_read); _read = null; }
        if (_write != null) { _write.Release(); Destroy(_write); _write = null; }
        if (_accMaterial != null) { Destroy(_accMaterial); _accMaterial = null; }
    }

    //Apaga de golpe todo lo iluminado (ej: al reiniciar el intento)
    public void ClearMemory() => _needsRebuild = true;

    private void OnDrawGizmos()
    {
        if (!drawGizmos || !useGroundMemory) return;

        Vector3 c = mapCenter != null ? mapCenter.position : transform.position;
        float y = Mathf.Approximately(mapHeight, 0f) && mapCenter != null ? c.y : mapHeight;
        Vector3 center = new Vector3(c.x, y, c.z);

        Color col = new Color(0.4f, 0.9f, 1f, 0.9f);
        Gizmos.color = new Color(col.r, col.g, col.b, 0.05f);
        Gizmos.DrawCube(center, new Vector3(mapSize, 0.02f, mapSize));
        Gizmos.color = col;
        Gizmos.DrawWireCube(center, new Vector3(mapSize, 0.02f, mapSize));

        float cm = mapSize / (int)resolution * 100f;
        GizmoDraw.Label(center + new Vector3(-mapSize * 0.5f, 0.3f, -mapSize * 0.5f),
            $"Mapa de luz: {mapSize:0.#} m · {(int)resolution} px ({cm:0.#} cm/px) · mantiene {holdSeconds:0.#}s + apaga {fadeOutSeconds:0.#}s", col);
    }
}
