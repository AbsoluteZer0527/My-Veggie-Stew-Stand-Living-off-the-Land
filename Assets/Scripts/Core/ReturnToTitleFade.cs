using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// Its own persistent overlay so the black cover survives destruction of the kitchen and run systems.
public sealed class ReturnToTitleFade : MonoBehaviour
{
    public static void Play(GameManager game, float blackFadeSeconds, float titleRevealSeconds)
    {
        var root = new GameObject("Ending fade", typeof(Canvas), typeof(GraphicRaycaster), typeof(ReturnToTitleFade));
        DontDestroyOnLoad(root);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32767;
        var cover = new GameObject("Black", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        cover.rectTransform.SetParent(root.transform, false);
        cover.rectTransform.anchorMin = Vector2.zero;
        cover.rectTransform.anchorMax = Vector2.one;
        cover.rectTransform.offsetMin = cover.rectTransform.offsetMax = Vector2.zero;
        cover.color = Color.clear;
        root.GetComponent<ReturnToTitleFade>().StartCoroutine(Fade(cover, game, blackFadeSeconds, titleRevealSeconds));
    }

    static IEnumerator Fade(Image cover, GameManager game, float blackFadeSeconds, float titleRevealSeconds)
    {
        for (float elapsed = 0f; elapsed < blackFadeSeconds; elapsed += Time.unscaledDeltaTime)
        {
            float alpha = Mathf.SmoothStep(0f, 1f, elapsed / blackFadeSeconds);
            cover.color = new Color(0f, 0f, 0f, alpha);
            yield return null;
        }
        cover.color = Color.black;
        game.Restart();
        yield return null;
        for (float elapsed = 0f; elapsed < titleRevealSeconds; elapsed += Time.unscaledDeltaTime)
        {
            float alpha = 1f - Mathf.SmoothStep(0f, 1f, elapsed / titleRevealSeconds);
            cover.color = new Color(0f, 0f, 0f, alpha);
            yield return null;
        }
        Destroy(cover.canvas.gameObject);
    }
}
