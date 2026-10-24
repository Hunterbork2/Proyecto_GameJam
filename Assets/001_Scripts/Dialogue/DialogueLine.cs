using UnityEngine;

/// <summary>
/// Una sola línea de diálogo: quién habla, con qué retrato, de qué lado de la
/// pantalla, y el texto. Se edita directo en el inspector dentro de una lista
/// de DialogueSequenceSO — no hace falta tocar código para armar una conversación.
/// </summary>
[System.Serializable]
public class DialogueLine
{
    public enum Side { Left, Right }

    [Tooltip("De qué lado de la pantalla aparece el retrato de quien habla esta línea.")]
    public Side side = Side.Left;

    [Tooltip("Nombre que se muestra en el panel. Podés repetirlo en varias líneas seguidas del mismo personaje.")]
    public string speakerName;

    [Tooltip("Retrato de quien habla ESTA línea. Se muestra del lado indicado arriba. " +
             "Si lo dejás vacío, se mantiene el retrato que ya estaba puesto de ese lado " +
             "(útil si el mismo personaje habla varias líneas seguidas, no hace falta repetirlo).")]
    public Sprite portrait;

    [TextArea(2, 5)]
    public string text;

    [Tooltip("Opcional: un 'blip' de voz corto que se reproduce mientras se tipea el texto (no una voz completa grabada).")]
    public AudioClip voiceBlip;
}
