using UnityEngine;

// Anima el personaje "en doses" (12 fps) como en Spider-Verse, mientras el juego corre a 60.
// Ponlo en el mismo GameObject que el Animator.
[RequireComponent(typeof(Animator))]
public class SteppedAnimator : MonoBehaviour
{
    [Tooltip("Cuadros por segundo de la pose. 12 = en doses, 8 = en treses")]
    [Range(1f, 30f)] public float fps = 12f;

    [Tooltip("Opcional: hijo que contiene el mesh. Si lo asignas, tambien el desplazamiento " +
             "por el mundo se ve a saltos, aunque la logica (colisiones, input) siga fluida.")]
    public Transform visualRoot;

    Animator anim;
    float accumulator;
    Vector3 heldPos;
    Quaternion heldRot;

    void Awake()
    {
        anim = GetComponent<Animator>();
        anim.enabled = false;          // lo actualizamos a mano
        heldPos = transform.position;
        heldRot = transform.rotation;
    }

    void Update()
    {
        float step = 1f / Mathf.Max(fps, 0.01f);
        accumulator += Time.deltaTime;

        if (accumulator >= step)
        {
            float advance = step * Mathf.Floor(accumulator / step);
            accumulator -= advance;
            anim.Update(advance);      // avanza la pose de golpe

            heldPos = transform.position;
            heldRot = transform.rotation;
        }
    }

    void LateUpdate()
    {
        if (visualRoot == null) return;
        visualRoot.SetPositionAndRotation(heldPos, heldRot);
    }

    void OnDisable()
    {
        if (anim != null) anim.enabled = true;
        if (visualRoot != null) visualRoot.localPosition = Vector3.zero;
    }
}
