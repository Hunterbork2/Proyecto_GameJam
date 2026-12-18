
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.SceneManagement;

public class FinalSequence : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private RectTransform textContainer;
    [SerializeField] private RectTransform narrativeRect;
    [SerializeField] private TMP_Text narrativeText;
    [SerializeField] private Image background;

    [Header("Settings")]
    [SerializeField] private float scrollSpeed = 40f;
    [SerializeField] private float fadeDuration = 3f;
    [SerializeField] private string creditsScene = "CreditsScene";

    private IEnumerator Start()
    {
        // Preparar el texto
        narrativeRect.anchorMin = new Vector2(0.5f, 0f);
        narrativeRect.anchorMax = new Vector2(0.5f, 0f);
        narrativeRect.pivot = new Vector2(0.5f, 0f);

        narrativeRect.sizeDelta = new Vector2(
            textContainer.rect.width * 0.8f,
            0f
        );

        narrativeText.ForceMeshUpdate();

        float textHeight = narrativeText.preferredHeight;

        narrativeRect.sizeDelta = new Vector2(
            narrativeRect.sizeDelta.x,
            textHeight
        );

        // Posición inicial: debajo de la pantalla
        narrativeRect.anchoredPosition = new Vector2(
            0f, -750f
        );

        // Desplazamiento hacia arriba
        float targetY = textContainer.rect.height;

        while (narrativeRect.anchoredPosition.y < targetY)
        {
            narrativeRect.anchoredPosition +=
                Vector2.up * scrollSpeed * Time.deltaTime;

            yield return null;
        }

        // Fundido a blanco
        yield return StartCoroutine(FadeToWhite());

        // Cargar créditos
        SceneManager.LoadScene(creditsScene);
    }

    private IEnumerator FadeToWhite()
    {
        float elapsed = 0f;
        Color initialColor = background.color;
        Color finalColor = Color.white;

        Color initialTextColor = narrativeText.color;

        while (elapsed < fadeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fadeDuration);

            background.color = Color.Lerp(
                initialColor, finalColor, t
            );

            narrativeText.color = Color.Lerp(
                initialTextColor, Color.white, t
            );

            yield return null;
        }

        background.color = Color.white;
    }
}
