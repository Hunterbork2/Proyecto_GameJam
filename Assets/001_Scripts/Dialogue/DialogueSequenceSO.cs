using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Una conversación/secuencia de diálogo completa, armable enteramente desde el
/// inspector: creás el asset, cargás las líneas, y lo arrastrás a un
/// DialogueTriggerZone (zona del mapa) o a un WorldItemPickup (al recoger un objeto).
///
/// Crear uno nuevo: click derecho en la ventana Project -> Create -> Investigator
/// -> Dialogue -> Sequence.
/// </summary>
[CreateAssetMenu(fileName = "NewDialogue", menuName = "Investigator/Dialogue/Sequence")]
public class DialogueSequenceSO : ScriptableObject
{
    [Header("Líneas (en orden)")]
    public List<DialogueLine> lines = new List<DialogueLine>();

    [Header("Comportamiento")]
    [Tooltip("Congela el juego (Time.timeScale = 0 — jugador y enemigos incluidos, ya que " +
             "todo su movimiento depende de Time.deltaTime) mientras dura el diálogo. " +
             "Desactívalo para diálogos ambientales que no deben interrumpir la jugabilidad " +
             "(ej: un NPC de fondo comentando algo mientras seguís moviéndote).")]
    public bool pauseGameplay = true;
}
