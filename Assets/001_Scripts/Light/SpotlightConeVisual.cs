
using UnityEngine;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SpotlightConeVisual : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private LightEmitter emitter;

    [Header("Appearance")]
    [Tooltip("Tildado: el cono toma el color del tipo de luz que tiene el emisor en ese momento (LightModeSO.color) y cambia solo al cambiar de luz. " +
             "Destildado: usa siempre 'Beam Color'.")]
    [SerializeField] private bool useLightModeColor = true;
    [Tooltip("Color manual. Se usa si 'Use Light Mode Color' está apagado, o mientras el emisor todavía no tiene un tipo de luz.")]
    [SerializeField] private Color beamColor = new Color(1f, 0.9f, 0.65f, 1f);
    [Tooltip("Multiplica el brillo del color. El shader suma la luz (aditivo), así que los colores oscuros (violeta, rojo) se ven más tenues: súbelo para igualarlos.")]
    [SerializeField, Min(0f)] private float colorBrightness = 1f;
    [SerializeField, Range(0f, 1f)] private float beamAlpha = 0.18f;

    [Header("Parpadeo (LowChargeFlicker)")]
    [Tooltip("Cuánto sigue el cono al parpadeo de poca carga. 1 = baja lo mismo que la luz (si la luz pierde el 70 %, el cono también); " +
             "0 = el cono ignora el parpadeo y se ve siempre estable. Valores intermedios lo suavizan.")]
    [SerializeField, Range(0f, 1f)] private float flickerInfluence = 1f;

    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock properties;

    // Último valor enviado al material: solo se vuelve a escribir cuando cambia (el color del tipo de luz, o el alpha editado en el Inspector).
    private Color appliedColor;
    private float appliedAlpha;
    private bool hasApplied;

    private static readonly int BeamColorID =
        Shader.PropertyToID("_BeamColor");

    private static readonly int BeamAlphaID =
        Shader.PropertyToID("_BeamAlpha");

    private void Awake()
    {
        meshFilter = GetComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();

        properties = new MaterialPropertyBlock();

        meshFilter.sharedMesh = CreateUnitCone();

        ApplyAppearance(true);
    }

    private void LateUpdate()
    {
        if (emitter == null)
        {
            meshRenderer.enabled = false;
            return;
        }

        if (!emitter.IsOn)
        {
            meshRenderer.enabled = false;
            return;
        }

        // Con la luz "apagada" por el parpadeo (100 % de reducción) el cono desaparece del todo, igual que el Light de Unity.
        if (FlickerFactor() <= 0.001f)
        {
            meshRenderer.enabled = false;
            return;
        }

        meshRenderer.enabled = true;

        // El color sigue al tipo de luz actual del emisor, y el brillo al parpadeo.
        ApplyAppearance(false);

        // Posición y orientación actuales de la fuente de luz.
        transform.SetPositionAndRotation(
            emitter.Origin,
            Quaternion.LookRotation(
                emitter.Forward,
                emitter.transform.up
            )
        );

        // Dimensiones actuales del cono.
        float range = emitter.Range;
        float angle = emitter.SpotAngle;

        float radius = range *
            Mathf.Tan(angle * 0.5f * Mathf.Deg2Rad);

        // El cono original mide 1 unidad de largo y 1 de radio.
        transform.localScale = new Vector3(
            radius,
            radius,
            range
        );
    }

    // 1 = brillo normal; baja cuando LowChargeFlicker atenúa la luz (según 'Flicker Influence').
    private float FlickerFactor()
    {
        if (emitter == null) return 1f;
        return 1f - emitter.FlickerDim * flickerInfluence;
    }

    // Color final del cono: el del tipo de luz (si está activado y existe), o el manual. El shader ignora el alpha del color: el alpha es 'Beam Alpha'.
    private void ApplyAppearance(bool force)
    {
        Color source = beamColor;
        if (useLightModeColor && emitter != null && emitter.Mode != null)
            source = emitter.Mode.color;

        Color target = new Color(
            source.r * colorBrightness,
            source.g * colorBrightness,
            source.b * colorBrightness,
            1f
        );

        // El alpha efectivo = el alpha del Inspector x el parpadeo. Solo se reescribe el material cuando algo cambia.
        float alpha = beamAlpha * FlickerFactor();

        if (!force && hasApplied && target == appliedColor && Mathf.Approximately(alpha, appliedAlpha))
            return;

        properties.SetColor(BeamColorID, target);
        properties.SetFloat(BeamAlphaID, alpha);
        meshRenderer.SetPropertyBlock(properties);

        appliedColor = target;
        appliedAlpha = alpha;
        hasApplied = true;
    }

    private Mesh CreateUnitCone()
    {
        const int segments = 48;

        Vector3[] vertices = new Vector3[segments + 1];
        Vector2[] uvs = new Vector2[segments + 1];
        int[] triangles = new int[segments * 3];

        // Punta del cono.
        vertices[0] = Vector3.zero;
        uvs[0] = new Vector2(0.5f, 0f);

        // Circunferencia de la base.
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;

            vertices[i + 1] = new Vector3(
                Mathf.Cos(angle),
                Mathf.Sin(angle),
                1f
            );

            uvs[i + 1] = new Vector2(
                (float)i / segments,
                1f
            );
        }

        // Triángulos que forman la superficie.
        for (int i = 0; i < segments; i++)
        {
            int current = i + 1;
            int next = (i + 1) % segments + 1;

            int index = i * 3;

            triangles[index] = 0;
            triangles[index + 1] = current;
            triangles[index + 2] = next;
        }

        Mesh mesh = new Mesh();
        mesh.name = "Spotlight Unit Cone";

        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = triangles;

        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        return mesh;
    }
}
