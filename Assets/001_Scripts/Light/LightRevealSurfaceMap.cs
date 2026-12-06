using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// "Memoria" de luz para una PARED (o cualquier superficie plana que NO sea el suelo): hace que el shader LightRevealGround
/// reaccione GRADUALMENTE sobre ella y se oscurezca sola unos segundos después, igual que el suelo.
///
/// POR QUÉ EXISTE: el mapa del LightRevealDriver está visto DESDE ARRIBA, a la altura del suelo. Un objeto vertical solo "veía" la luz si
/// el haz tocaba el suelo justo debajo de él. Este componente crea un mapa propio, orientado sobre la pared (plano con ejes arbitrarios).
///
/// CÓMO USARLO (una pared o grupo de objetos en el mismo plano):
///   1. Material de la pared: shader Investigator/LightRevealGround con "Origen de la luz" = "Mapa propio".
///   2. Un objeto vacío (hijo de la pared) con este componente, colocado en el CENTRO de la zona que quieres que reaccione.
///      Sus ejes son el plano: X local = a lo largo de la pared, Y local = hacia arriba. Gira el objeto hasta que el rectángulo del
///      Gizmo (cian) coincida con la pared (la flecha de Z apunta hacia donde se mira la pared).
///   3. 'Size' = ancho × alto del rectángulo en metros. 'Targets' = los renderers de la pared / objetos que usan ese material.
///   4. Tiene que haber un LightRevealDriver en la escena (es el que reparte las luces a los shaders).
///
/// Si NO quieres memoria (reacción instantánea), no hace falta este componente: con "Origen de la luz" = "Directo 3D" ya funciona en cualquier ángulo.
/// </summary>
[DefaultExecutionOrder(10)] // después del LightRevealDriver (que reparte las luces en su LateUpdate)
public class LightRevealSurfaceMap : MonoBehaviour
{
    private static readonly int SurfMapId = Shader.PropertyToID("_SurfMap");
    private static readonly int SurfOriginId = Shader.PropertyToID("_SurfOrigin");
    private static readonly int SurfRightId = Shader.PropertyToID("_SurfRight");
    private static readonly int SurfUpId = Shader.PropertyToID("_SurfUp");
    private static readonly int SurfEnabledId = Shader.PropertyToID("_SurfMapEnabled");

    [Header("Superficie")]
    [Tooltip("Ancho y alto (metros) del rectángulo que cubre el mapa, centrado en este objeto. X local = a lo largo de la pared, Y local = arriba.")]
    [SerializeField] private Vector2 size = new Vector2(4f, 3f);
    [Tooltip("Los renderers que usan el mapa (la pared y/o los objetos pegados a ella). Sus materiales deben usar el shader LightRevealGround con 'Origen de la luz' = Mapa propio.")]
    [SerializeField] private List<Renderer> targets = new List<Renderer>();
    [SerializeField] private LightRevealDriver.MapResolution resolution = LightRevealDriver.MapResolution.R512;

    [Header("Tiempos de la zona iluminada (segundos)")]
    [SerializeField, Min(0.01f)] private float fadeInSeconds = 0.35f;
    [Tooltip("Cuánto se queda iluminada después de que la luz se va, antes de empezar a apagarse.")]
    [SerializeField, Min(0f)] private float holdSeconds = 3f;
    [SerializeField, Min(0.01f)] private float fadeOutSeconds = 2f;

    [Header("Forma del haz sobre la pared")]
    [SerializeField, Range(0.01f, 1f)] private float edgeFeather = 0.35f;
    [SerializeField, Min(0f)] private float nearGlowRadius = 0f;
    [SerializeField, Min(0.01f)] private float noiseScale = 3f;
    [SerializeField, Range(0f, 1f)] private float noiseStrength = 0.35f;

    [Header("Optimización")]
    [Tooltip("Solo se procesa el mapa si hay una linterna a menos de (su alcance + esta distancia) del centro de la pared, o mientras queda algo por apagarse.")]
    [SerializeField, Min(0f)] private float extraActivationDistance = 2f;

    [Header("Shader del acumulador")]
    [Tooltip("Arrastra Hidden/Investigator/LightRevealAccumulate (necesario en builds; en el Editor se encuentra solo).")]
    [SerializeField] private Shader accumulateShader;

    [Header("Gizmos")]
    [SerializeField] private bool drawGizmos = true;

    private RenderTexture _read;
    private RenderTexture _write;
    private Material _accMaterial;
    private MaterialPropertyBlock _mpb;
    private float _idleTimer = 999f;
    private bool _needsRebuild = true;
    private bool _bindingsDirty = true;
    private bool _warnedNoDriver;

    private void OnEnable()
    {
        _needsRebuild = true;
        _bindingsDirty = true;
    }

    private void OnValidate()
    {
        _needsRebuild = true;
        _bindingsDirty = true;
    }

    private void OnDisable()
    {
        ClearBindings();
        ReleaseMap();
    }

    private void LateUpdate()
    {
        if (_needsRebuild || _read == null) BuildMap();
        if (_read == null) return;

        // El mapa es un rectángulo con los ejes de este objeto (origen = esquina inferior izquierda).
        Vector3 right = transform.right * size.x;
        Vector3 up = transform.up * size.y;
        Vector3 origin = transform.position - right * 0.5f - up * 0.5f;

        // ¿Hay alguna linterna lo bastante cerca como para que valga la pena procesar?
        bool lightNear = false;
        var emitters = LightEmitter.Active;
        float reach = size.magnitude * 0.5f + extraActivationDistance;
        for (int i = 0; i < emitters.Count; i++)
        {
            if (Vector3.Distance(emitters[i].Origin, transform.position) <= emitters[i].Range + reach)
            {
                lightNear = true;
                break;
            }
        }

        if (lightNear) _idleTimer = 0f;
        else _idleTimer += Time.deltaTime;

        float dt = Time.deltaTime;
        bool needsWork = lightNear || _idleTimer < holdSeconds + fadeOutSeconds + 0.5f;

        if (needsWork && dt > 0f)
        {
            _accMaterial.SetVector("_AccOrigin", origin);
            _accMaterial.SetVector("_AccRight", right);
            _accMaterial.SetVector("_AccUp", up);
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
            _bindingsDirty = true; // la textura "actual" cambió de objeto
        }

        // Los renderers solo necesitan reasignar la textura cuando se procesó un frame (o al empezar).
        if (_bindingsDirty || transform.hasChanged)
        {
            Bind(origin, right, up);
            _bindingsDirty = false;
            transform.hasChanged = false;
        }
    }

    private void Bind(Vector3 origin, Vector3 right, Vector3 up)
    {
        if (_mpb == null) _mpb = new MaterialPropertyBlock();

        foreach (var r in targets)
        {
            if (r == null) continue;
            r.GetPropertyBlock(_mpb);
            _mpb.SetTexture(SurfMapId, _read);
            _mpb.SetVector(SurfOriginId, origin);
            _mpb.SetVector(SurfRightId, right);
            _mpb.SetVector(SurfUpId, up);
            _mpb.SetFloat(SurfEnabledId, 1f);
            r.SetPropertyBlock(_mpb);
        }
    }

    // Al desactivarse, las superficies vuelven al modo directo (sin mapa) en vez de quedarse con una textura liberada.
    private void ClearBindings()
    {
        if (_mpb == null) return;

        foreach (var r in targets)
        {
            if (r == null) continue;
            r.GetPropertyBlock(_mpb);
            _mpb.SetFloat(SurfEnabledId, 0f);
            r.SetPropertyBlock(_mpb);
        }
    }

    private void BuildMap()
    {
        _needsRebuild = false;
        ReleaseMap();

        if (FindFirstObjectByType<LightRevealDriver>() == null && !_warnedNoDriver)
        {
            _warnedNoDriver = true;
            Debug.LogWarning("[LightRevealSurfaceMap] No hay un LightRevealDriver en la escena: es el que reparte las luces a los shaders. Sin él la pared no reaccionará.", this);
        }

        if (accumulateShader == null) accumulateShader = Shader.Find("Hidden/Investigator/LightRevealAccumulate");
        if (accumulateShader == null)
        {
            Debug.LogError("[LightRevealSurfaceMap] No se encontró el shader 'Hidden/Investigator/LightRevealAccumulate'. Arrástralo al campo 'Accumulate Shader'.", this);
            enabled = false;
            return;
        }

        _accMaterial = new Material(accumulateShader) { hideFlags = HideFlags.HideAndDontSave };

        int px = (int)resolution;
        _read = CreateTexture(px);
        _write = CreateTexture(px);
        _bindingsDirty = true;
    }

    private static RenderTexture CreateTexture(int px)
    {
        var rt = new RenderTexture(px, px, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
            name = "LightRevealSurfaceMap"
        };
        rt.Create();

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

    private void OnDrawGizmos()
    {
        if (!drawGizmos) return;

        Vector3 c = transform.position;
        Vector3 r = transform.right * (size.x * 0.5f);
        Vector3 u = transform.up * (size.y * 0.5f);

        Vector3 a = c - r - u, b = c + r - u, d = c + r + u, e = c - r + u;
        Color col = new Color(0.4f, 0.9f, 1f, 0.9f);

        Gizmos.color = new Color(col.r, col.g, col.b, 0.08f);
        Gizmos.DrawLine(a, d);
        Gizmos.DrawLine(b, e);

        Gizmos.color = col;
        Gizmos.DrawLine(a, b); Gizmos.DrawLine(b, d); Gizmos.DrawLine(d, e); Gizmos.DrawLine(e, a);

        // Flecha: hacia dónde mira la pared (Z local). Si apunta hacia dentro de la pared, gira el objeto 180° sobre Y.
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(c, c + transform.forward * 0.8f);
        Gizmos.DrawWireSphere(c + transform.forward * 0.8f, 0.06f);

        float cm = Mathf.Max(size.x, size.y) / (int)resolution * 100f;
        GizmoDraw.Label(e + Vector3.up * 0.2f,
            $"Mapa de pared: {size.x:0.#}×{size.y:0.#} m · {(int)resolution} px ({cm:0.#} cm/px) · mantiene {holdSeconds:0.#}s + apaga {fadeOutSeconds:0.#}s", col);
    }
}
