using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Utilidades de Gizmos compartidas por todos los scripts con rangos y áreas, para que se dibujen igual en
/// todo el proyecto. Solo se usa desde OnDrawGizmos / OnDrawGizmosSelected (no cuesta nada en una build).
///
/// CÓDIGO DE COLORES del proyecto:
///   color del tipo de luz  -> cono de un LightEmitter (gris si está apagado)
///   amarillo               -> alcance para recoger la cabeza / pivote de cámara
///   cian                   -> rango de interacción (F): CodePuzzle, WorldItemPickup, hombro de cámara
///   verde                  -> zona de Checkpoint            naranja -> punto donde se suelta la cabeza
///   azul                   -> zona de salida de nivel       rosa    -> zona de diálogo
///   violeta / rojo         -> enlaces de un Illuminable a lo que revela (rojo si es Inverse)
/// </summary>
public static class GizmoDraw
{
    private const float FillAlpha = 0.07f;

    /// <summary>Círculo (solo contorno) en el plano perpendicular a 'normal'.</summary>
    public static void Circle(Vector3 center, Vector3 normal, float radius, int segments = 48)
    {
        if (radius <= 0f) return;

        Vector3 axis = normal.sqrMagnitude < 1e-6f ? Vector3.up : normal.normalized;
        Vector3 tangent = Vector3.Cross(axis, Vector3.up);
        if (tangent.sqrMagnitude < 1e-4f) tangent = Vector3.Cross(axis, Vector3.right);
        tangent.Normalize();

        Vector3 prev = center + tangent * radius;
        for (int i = 1; i <= segments; i++)
        {
            Vector3 next = center + Quaternion.AngleAxis(360f * i / segments, axis) * tangent * radius;
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }

    /// <summary>Esfera de rango: relleno suave + contorno + anillo en el plano horizontal (para ver el alcance en el suelo).</summary>
    public static void RangeSphere(Vector3 center, float radius, Color color)
    {
        if (radius <= 0f) return;
        Color prev = Gizmos.color;

        Gizmos.color = new Color(color.r, color.g, color.b, FillAlpha * color.a);
        Gizmos.DrawSphere(center, radius);

        Gizmos.color = color;
        Gizmos.DrawWireSphere(center, radius);
        Circle(center, Vector3.up, radius);

        Gizmos.color = prev;
    }

    /// <summary>Cono de luz: eje, cuatro aristas y el círculo del borde (la tapa esférica del haz).</summary>
    public static void Cone(Vector3 origin, Quaternion rotation, float range, float spotAngle, Color color)
    {
        if (range <= 0f || spotAngle <= 0f) return;
        Color prev = Gizmos.color;
        Gizmos.color = color;

        float half = Mathf.Clamp(spotAngle * 0.5f, 0.1f, 89f) * Mathf.Deg2Rad;
        Vector3 fwd = rotation * Vector3.forward;
        Vector3 endCenter = origin + fwd * (range * Mathf.Cos(half));
        float endRadius = range * Mathf.Sin(half);

        Gizmos.DrawLine(origin, origin + fwd * range);
        for (int k = 0; k < 4; k++)
        {
            Vector3 radial = rotation * (Quaternion.AngleAxis(90f * k, Vector3.forward) * Vector3.up);
            Gizmos.DrawLine(origin, endCenter + radial * endRadius);
        }
        Circle(endCenter, fwd, endRadius);

        Gizmos.color = prev;
    }

    /// <summary>Dibuja el volumen de un Collider (Box, Sphere, Capsule; cualquier otro, su caja envolvente).</summary>
    public static void Collider(Collider c, Color color)
    {
        if (c == null) return;

        Color prevColor = Gizmos.color;
        Matrix4x4 prevMatrix = Gizmos.matrix;
        Color fill = new Color(color.r, color.g, color.b, FillAlpha * 1.5f * color.a);

        if (c is BoxCollider box)
        {
            Gizmos.matrix = c.transform.localToWorldMatrix;
            Gizmos.color = fill;
            Gizmos.DrawCube(box.center, box.size);
            Gizmos.color = color;
            Gizmos.DrawWireCube(box.center, box.size);
        }
        else if (c is SphereCollider sphere)
        {
            Vector3 s = c.transform.lossyScale;
            float r = sphere.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
            Vector3 center = c.transform.TransformPoint(sphere.center);
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.color = fill;
            Gizmos.DrawSphere(center, r);
            Gizmos.color = color;
            Gizmos.DrawWireSphere(center, r);
        }
        else if (c is CapsuleCollider cap)
        {
            Gizmos.matrix = Matrix4x4.identity;
            Vector3 s = c.transform.lossyScale;
            Vector3 axisLocal = cap.direction == 0 ? Vector3.right : (cap.direction == 1 ? Vector3.up : Vector3.forward);
            Vector3 dir = c.transform.TransformDirection(axisLocal).normalized;
            float axisScale = cap.direction == 0 ? Mathf.Abs(s.x) : (cap.direction == 1 ? Mathf.Abs(s.y) : Mathf.Abs(s.z));
            float radialScale = cap.direction == 0 ? Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z))
                              : cap.direction == 1 ? Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z))
                              : Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));

            float r = cap.radius * radialScale;
            float halfSegment = Mathf.Max(0f, cap.height * axisScale * 0.5f - r);
            Vector3 center = c.transform.TransformPoint(cap.center);
            Vector3 p1 = center + dir * halfSegment;
            Vector3 p2 = center - dir * halfSegment;

            Gizmos.color = color;
            Gizmos.DrawWireSphere(p1, r);
            Gizmos.DrawWireSphere(p2, r);
            Vector3 side = Vector3.Cross(dir, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(dir, Vector3.right);
            side = side.normalized * r;
            Vector3 side2 = Vector3.Cross(dir, side).normalized * r;
            Gizmos.DrawLine(p1 + side, p2 + side);
            Gizmos.DrawLine(p1 - side, p2 - side);
            Gizmos.DrawLine(p1 + side2, p2 + side2);
            Gizmos.DrawLine(p1 - side2, p2 - side2);
        }
        else
        {
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.color = fill;
            Gizmos.DrawCube(c.bounds.center, c.bounds.size);
            Gizmos.color = color;
            Gizmos.DrawWireCube(c.bounds.center, c.bounds.size);
        }

        Gizmos.matrix = prevMatrix;
        Gizmos.color = prevColor;
    }

    /// <summary>Etiqueta de texto en la vista de Escena (solo en el Editor; en una build no hace nada).</summary>
    public static void Label(Vector3 position, string text, Color color)
    {
#if UNITY_EDITOR
        var style = new GUIStyle(EditorStyles.boldLabel);
        style.normal.textColor = new Color(color.r, color.g, color.b, 1f);
        Handles.Label(position, text, style);
#endif
    }
}
