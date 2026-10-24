using TMPro;
using UnityEngine;

/// <summary>
/// Una pista que muestra UN dígito del código de un CodePuzzle (ej: un "7" escrito con tinta UV en la pared).
/// Ponlo en el objeto que lleva el texto (TextMeshPro 3D o UI) y elige el puzzle y la posición del dígito.
/// Para que solo se vea con la luz correcta, mete este objeto en la lista 'objectsToToggle' de un
/// LightRevealedObject (con acceptedModes = Ultravioleta, y un clueId si quieres que cuente como pista).
/// </summary>
public class CodeDigitClue : MonoBehaviour
{
    [SerializeField] private CodePuzzle puzzle;
    [Tooltip("Qué dígito muestra: 0 = el primero del código, 1 = el segundo...")]
    [SerializeField] private int digitIndex = 0;
    [SerializeField] private TMP_Text label;
    [Tooltip("Texto alrededor del dígito. {0} = el dígito. Ej: 'N.º {0}' o simplemente '{0}'.")]
    [SerializeField] private string format = "{0}";

    private void Awake()
    {
        if (label == null) label = GetComponentInChildren<TMP_Text>(true);
        Refresh();
    }

    /// <summary>Por si cambias el código en runtime.</summary>
    public void Refresh()
    {
        if (label == null || puzzle == null) return;
        label.text = string.Format(format, puzzle.GetDigit(digitIndex));
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (label == null) label = GetComponentInChildren<TMP_Text>(true);
        Refresh();
    }
#endif
}
