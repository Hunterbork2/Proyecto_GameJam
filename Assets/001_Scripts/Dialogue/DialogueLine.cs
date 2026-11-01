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

    [Tooltip("Opcional: un 'blip' de voz CORTO (un archivo de audio de unas décimas de segundo, p. ej. un 'bip' o un 'mmm') " +
             "que se repite cada pocos caracteres mientras se tipea el texto. No es una voz grabada completa. " +
             "Si lo dejas vacío se usa el 'Default Voice Blip' del DialogueUIController (y si ese también está vacío, no suena nada). " +
             "Se reproduce a través del AudioManager, así que respeta los volúmenes Master y SFX.")]
    public AudioClip voiceBlip;
}
