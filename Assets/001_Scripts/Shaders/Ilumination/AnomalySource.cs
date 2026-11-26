using UnityEngine;

// Ponlo en el personaje interdimensional.
// Envia su posicion a todos los materiales GroundedWorld para que el entorno reaccione.
[ExecuteAlways]
public class AnomalySource : MonoBehaviour
{
    [Tooltip("Radio en metros donde el mundo se drena")]
    public float radius = 4f;

    [Tooltip("Punto de origen (por ejemplo el pecho). Si esta vacio, usa este transform.")]
    public Transform center;

    static readonly int PosId = Shader.PropertyToID("_AnomalyPos");
    static readonly int RadiusId = Shader.PropertyToID("_AnomalyRadius");

    void LateUpdate()
    {
        Vector3 p = (center != null ? center : transform).position;
        Shader.SetGlobalVector(PosId, new Vector4(p.x, p.y, p.z, 1f));
        Shader.SetGlobalFloat(RadiusId, radius);
    }

    void OnDisable()
    {
        Shader.SetGlobalVector(PosId, Vector4.zero); // w = 0 apaga la reaccion
    }
}
