using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Teclado numérico en pantalla para los CodePuzzle. Libera el cursor y bloquea al personaje mientras
/// está abierto (GameplayInput). NO detiene el tiempo (a diferencia de la rueda): el mundo y las luces
/// siguen vivos, así puedes dejar la cabeza iluminando la pista y mirar a la vez.
///
/// SETUP: Canvas -> panel (inactivo al inicio, se activa solo) con 10 botones de dígito (arrástralos en
/// orden 0..9 a 'digitButtons'), un TMP_Text 'display', y botones Borrar / Aceptar / Cerrar.
/// También funciona con el teclado físico: 0-9, Backspace, Enter, Escape.
/// </summary>
public class CodeKeypadUI : SceneSingleton<CodeKeypadUI>
{
    [Header("Referencias")]
    [SerializeField] private GameObject panel;
    [SerializeField] private TMP_Text display;
    [SerializeField] private TMP_Text feedbackText;
    [Tooltip("Botones de dígito EN ORDEN: posición 0 = botón '0', ... posición 9 = botón '9'.")]
    [SerializeField] private Button[] digitButtons = new Button[10];
    [SerializeField] private Button clearButton;
    [SerializeField] private Button submitButton;
    [SerializeField] private Button closeButton;

    [Header("Aspecto")]
    [SerializeField] private char emptyChar = '_';
    [SerializeField] private Color neutralColor = Color.white;
    [SerializeField] private Color successColor = new Color(0.3f, 1f, 0.4f);
    [SerializeField] private Color errorColor = new Color(1f, 0.3f, 0.3f);
    [SerializeField] private string successText = "Código correcto";
    [SerializeField] private string errorText = "Código incorrecto";
    [SerializeField] private float closeDelayAfterSuccess = 0.7f;

    [SerializeField] private CodePuzzle _puzzle;
    private string _input = "";
    private bool _locked; // mientras se muestra el resultado, no se puede teclear

    public bool IsOpen { get; private set; }

    protected override void Awake()
    {
        base.Awake();

        for (int i = 0; i < digitButtons.Length; i++)
        {
            if (digitButtons[i] == null) continue;
            int digit = i; // captura correcta para el lambda
            digitButtons[i].onClick.AddListener(() => PressDigit(digit));
        }

        if (clearButton != null) clearButton.onClick.AddListener(Clear);
        if (submitButton != null) submitButton.onClick.AddListener(Submit);
        if (closeButton != null) closeButton.onClick.AddListener(Close);

        if (panel != null) panel.SetActive(false);
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        if (IsOpen) GameplayInput.Pop();
    }

    public void Open(CodePuzzle puzzle)
    {
        if (IsOpen || puzzle == null || puzzle.IsSolved) return;

        _puzzle = puzzle;
        _input = "";
        _locked = false;
        IsOpen = true;

        GameplayInput.Push();
        if (panel != null) panel.SetActive(true);
        SetFeedback("", neutralColor);
        Refresh();
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _puzzle = null;

        if (panel != null) panel.SetActive(false);
        GameplayInput.Pop();
    }

    private void Update()
    {
        if (!IsOpen || _locked) return;

        for (int d = 0; d <= 9; d++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha0 + d) || Input.GetKeyDown(KeyCode.Keypad0 + d))
                PressDigit(d);
        }

        if (Input.GetKeyDown(KeyCode.Backspace)) Backspace();
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Submit();
        if (Input.GetKeyDown(KeyCode.Escape)) Close();
    }

    public void PressDigit(int digit)
    {
        if (!IsOpen || _locked || _puzzle == null) return;
        if (_input.Length >= _puzzle.Length) return;

        _input += digit.ToString();
        SetFeedback("", neutralColor);
        Refresh();
    }

    public void Backspace()
    {
        if (!IsOpen || _locked || _input.Length == 0) return;
        _input = _input.Substring(0, _input.Length - 1);
        Refresh();
    }

    public void Clear()
    {
        if (!IsOpen || _locked) return;
        _input = "";
        SetFeedback("", neutralColor);
        Refresh();
    }

    public void Submit()
    {
        if (!IsOpen || _locked || _puzzle == null) return;
        if (_input.Length < _puzzle.Length) return; // código incompleto: no se evalúa

        if (_puzzle.TrySubmit(_input))
        {
            StartCoroutine(SuccessRoutine());
        }
        else
        {
            SetFeedback(errorText, errorColor);
            _input = "";
            Refresh();
        }
    }

    private IEnumerator SuccessRoutine()
    {
        _locked = true;
        SetFeedback(successText, successColor);
        yield return new WaitForSecondsRealtime(closeDelayAfterSuccess);
        Close();
    }

    private void Refresh()
    {
        if (display == null || _puzzle == null) return;

        var chars = new char[_puzzle.Length];
        for (int i = 0; i < chars.Length; i++)
            chars[i] = i < _input.Length ? _input[i] : emptyChar;

        // Un espacio entre dígitos para que se lea mejor: "4 7 _ _"
        display.text = string.Join(" ", System.Array.ConvertAll(chars, c => c.ToString()));
    }

    private void SetFeedback(string text, Color color)
    {
        if (feedbackText == null) return;
        feedbackText.text = text;
        feedbackText.color = color;
    }
}
