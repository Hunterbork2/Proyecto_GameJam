using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Puente C# -> shaders. Una vez por escena. Cada frame:
///   1) recoge los LightEmitter encendidos y los empuja como variables GLOBALES (posición, rango, ángulo, color, tipo)
///      para LightRevealGround (suelo) y LightDissolve (objetos);
///   2) mantiene el MAPA DE MEMORIA del suelo: una textura vista desde arriba donde cada zona SUBE gradualmente
///      mientras el haz la toca, se mantiene unos segundos al irse la luz y luego BAJA hasta volver a su estado original.
///
/// Por qué un mapa: así el coste es fijo (un pase por frame) sin importar cuánto se mueva la linterna ni cuántas zonas
/// hayan quedado iluminadas, y el suelo "recuerda" lo que iluminaste sin guardar historial.
///
/// AJUSTA: 'Map Center' + 'Map Size' para que el cuadrado (ver Gizmo) cubra el suelo que se va a iluminar; fuera
/// del cuadrado el suelo se queda oscuro. Asume un suelo a una sola altura (Map Height).
/// </summary>
public class LightRevealDriver : MonoBehaviour
{
    // Debe coincidir con MAX_LIGHTS en LightRevealCommon.hlsl
    private const int MaxLights = 16;

    private static readonly int PosId = Shader.PropertyToID("_LRG_Pos");
    private static readonly int DirId = Shader.PropertyToID("_LRG_Dir");
    private static readonly int ColorId = Shader.PropertyToID("_LRG_Color");
    private static readonly int ModeColorsId = Shader.PropertyToID("_LRG_ModeColors");
    private static readonly int CountId = Shader.PropertyToID("_LRG_Count");
    private static readonly int MapId = Shader.PropertyToID("_LRG_Map");
    private static readonly int MapRectId = Shader.PropertyToID("_LRG_MapRect");
    private static readonly int MapYId = Shader.PropertyToID("_LRG_MapY");
    private static readonly int MapEnabledId = Shader.PropertyToID("_LRG_MapEnabled");

    public enum MapResolution { R256 = 256, R512 = 512, R1024 = 1024, R2048 = 2048 }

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
    [Tooltip("Asígnalo a mano para que entre en las builds. Si lo dejas vacío se busca por nombre (solo funciona en el Editor).")]
    [SerializeField] private Shader accumulateShader;

    [Header("Gizmos")]
    [SerializeField] private bool drawGizmos = true;

    private readonly Vector4[] _pos = new Vector4[MaxLights];
    private readonly Vector4[] _dir = new Vector4[MaxLights];
    private readonly Vector4[] _color = new Vector4[MaxLights];
    private readonly Vector4[] _modeColors = new Vector4[MaxLights];

    private RenderTexture _read;
    private RenderTexture _write;
    private Material _accMaterial;
    private bool _needsRebuild;
    private float _idleTimer = 999f;
    private bool _warnedOverflow;

    private void Awake()
    {
        for (int i = 0; i < MaxLights; i++) _modeColors[i] = Vector4.one;
        foreach (var m in knownModes) RegisterMode(m);
    }

    private void OnEnable() => _needsRebuild = true;

    private void OnValidate() => _needsRebuild = true;

    private void OnDisable()
    {
        ReleaseMap();
        Shader.SetGlobalFloat(CountId, 0f);
        Shader.SetGlobalFloat(MapEnabledId, 0f);
    }

    private void RegisterMode(LightModeSO m)
    {
        if (m == null) return;
        int id = Mathf.Clamp(m.shaderId, 0, MaxLights - 1);
        _modeColors[id] = new Vector4(m.color.r, m.color.g, m.color.b, 1f);
    }

    private void LateUpdate()
    {
        var emitters = LightEmitter.Active;
        int count = Mathf.Min(emitters.Count, MaxLights);

        if (emitters.Count > MaxLights && !_warnedOverflow)
        {
            _warnedOverflow = true;
            Debug.LogWarning($"[LightRevealDriver] Hay {emitters.Count} emisores activos y el shader solo admite {MaxLights}. Los demás no revelan el suelo (la lógica de Illuminable sigue funcionando igual).", this);
        }

        for (int i = 0; i < count; i++)
        {
            LightEmitter e = emitters[i];
            LightModeSO m = e.Mode;
            RegisterMode(m);

            Vector3 p = e.Origin;
            Vector3 f = e.Forward;
            float cosHalf = Mathf.Cos(e.SpotAngle * 0.5f * Mathf.Deg2Rad);

            _pos[i] = new Vector4(p.x, p.y, p.z, e.Range);
            _dir[i] = new Vector4(f.x, f.y, f.z, cosHalf);
            _color[i] = new Vector4(m.color.r, m.color.g, m.color.b, Mathf.Clamp(m.shaderId, 0, MaxLights - 1));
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

    // ------------------------------------------------------------------ Mapa de memoria

    private void UpdateMap(int lightCount)
    {
        if (_needsRebuild || _read == null) BuildMap();
        if (_read == null) return; // no se pudo crear (falta el shader)

        Vector3 c = mapCenter != null ? mapCenter.position : transform.position;
        float y = Mathf.Approximately(mapHeight, 0f) && mapCenter != null ? c.y : mapHeight;
        float half = mapSize * 0.5f;
        Vector4 rect = new Vector4(c.x - half, c.z - half, mapSize, mapSize);

        float dt = Time.deltaTime;
        if (lightCount > 0) _idleTimer = 0f;
        else _idleTimer += dt;

        // Si no hay luz y todo ya se apagó, no hace falta procesar nada.
        bool needsWork = lightCount > 0 || _idleTimer < holdSeconds + fadeOutSeconds + 0.5f;

        if (needsWork && dt > 0f)
        {
            // El suelo es el caso particular de un rectángulo horizontal en el plano XZ.
            _accMaterial.SetVector("_AccOrigin", new Vector4(rect.x, y, rect.y, 0f));
            _accMaterial.SetVector("_AccRight", new Vector4(mapSize, 0f, 0f, 0f));
            _accMaterial.SetVector("_AccUp", new Vector4(0f, 0f, mapSize, 0f));
            _accMaterial.SetFloat("_AccDt", dt);
            _accMaterial.SetFloat("_FadeIn", fadeInSeconds);
            _accMaterial.SetFloat("_Hold", holdSeconds);
            _accMaterial.SetFloat("_FadeOut", fadeOutSeconds);
            _accMaterial.SetFloat("_EdgeFeather", edgeFeather);
            _accMaterial.SetFloat("_NearGlowRadius", nearGlowRadius);
            _accMaterial.SetFloat("_NoiseScale", noiseScale);
            _accMaterial.SetFloat("_NoiseStrength", noiseStrength);

            Graphics.Blit(_read, _write, _accMaterial);
            (_read, _write) = (_write, _read);
        }

        Shader.SetGlobalTexture(MapId, _read);
        Shader.SetGlobalVector(MapRectId, rect);
        Shader.SetGlobalFloat(MapYId, y);
        Shader.SetGlobalFloat(MapEnabledId, 1f);
    }

    private void BuildMap()
    {
        _needsRebuild = false;
        ReleaseMap();

        if (accumulateShader == null) accumulateShader = Shader.Find("Hidden/Investigator/LightRevealAccumulate");
        if (accumulateShader == null)
        {
            Debug.LogError("[LightRevealDriver] No se encontró el shader 'Hidden/Investigator/LightRevealAccumulate'. Arrástralo al campo 'Accumulate Shader'.", this);
            useGroundMemory = false;
            return;
        }

        _accMaterial = new Material(accumulateShader) { hideFlags = HideFlags.HideAndDontSave };

        int size = (int)resolution;
        _read = CreateTexture(size);
        _write = CreateTexture(size);
    }

    private static RenderTexture CreateTexture(int size)
    {
        var rt = new RenderTexture(size, size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
            name = "LightRevealMap"
        };
        rt.Create();

        // Empieza todo a oscuras (estado en cero).
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;
        GL.Clear(false, true, Color.clear);
        RenderTexture.active = prev;
        return rt;
    }

    private void ReleaseMap()
    {
        if (_read != null) { _read.Release(); Destroy(_read); _read = null; }
        if (_write != null) { _write.Release(); Destroy(_write); _write = null; }
        if (_accMaterial != null) { Destroy(_accMaterial); _accMaterial = null; }
    }

    /// <summary>Apaga de golpe todo lo iluminado (ej: al reiniciar el intento).</summary>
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
