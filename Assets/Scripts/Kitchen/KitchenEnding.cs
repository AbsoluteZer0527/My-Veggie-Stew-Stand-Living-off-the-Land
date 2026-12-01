using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class KitchenEnding : MonoBehaviour
{
    const int EndingSortOrder = 32760;
    [SerializeField] GameObject endingRoot;
    [SerializeField] RectTransform npcBubble, playerBubble;
    [SerializeField] TMP_Text npcText, playerText;
    [SerializeField] Sprite choiceBackground;
    [Header("Ending reveal")]
    [SerializeField, Min(0f), Tooltip("Seconds for the white screen to fade away and reveal the ending image.")]
    float whiteRevealSeconds = 6f;
    [SerializeField, Min(0f), Tooltip("Hold the revealed image this long before the first dialogue line.")]
    float imageRevealSeconds = 3f;
    [Header("Return to title")]
    [SerializeField, Min(0f), Tooltip("Seconds to fade the ending image to black after the dialogue.")]
    float blackFadeSeconds = 3f;
    [SerializeField, Min(0f), Tooltip("Seconds to fade from black into the start screen.")]
    float titleRevealSeconds = 3f;
    [SerializeField] KitchenDialogueEffects effects = new();

    GameObject choices;
    readonly List<FMODUnity.FMODRuntimeManagerOnGUIHelper> hiddenDebugOverlays = new();
    Button followButton, stayButton, npcButton, playerButton;
    bool advance, playing;

    void Awake()
    {
        endingRoot.SetActive(false);
        npcButton = BindBubble(npcBubble);
        playerButton = BindBubble(playerBubble);
    }

    Button BindBubble(RectTransform bubble)
    {
        if (!bubble.TryGetComponent<Button>(out var button)) button = bubble.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() =>
        {
            if (!playing || PauseMenu.IsOpen || CurtainTransition.IsPlaying) return;
            if (!effects.FinishTyping()) advance = true;
        });
        return button;
    }

    public void ShowChoices(string followText, string stayText, Action<bool> choose)
    {
        if (!choices)
        {
            choices = new GameObject("Goat decision", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(Image));
            var rect = (RectTransform)choices.transform;
            rect.SetParent(endingRoot.transform.parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            choices.GetComponent<Image>().color = Color.clear;
            var canvas = choices.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 30000;
            followButton = CreateChoice("Follow her", -280f);
            stayButton = CreateChoice("Stay", 280f);
        }
        SetChoice(followButton, followText, true, choose);
        SetChoice(stayButton, stayText, false, choose);
        choices.SetActive(true);
    }

    Button CreateChoice(string name, float x)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = (RectTransform)obj.transform;
        rect.SetParent(choices.transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.28f);
        rect.anchoredPosition = new Vector2(x, 0f);
        rect.sizeDelta = new Vector2(520f, 190f);
        var image = obj.GetComponent<Image>();
        image.sprite = choiceBackground;
        image.color = choiceBackground ? Color.white : new Color(1f, 0.96f, 0.84f);
        var label = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.rectTransform.SetParent(rect, false);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = new Vector2(40f, 30f);
        label.rectTransform.offsetMax = new Vector2(-40f, -30f);
        label.font = playerText.font;
        label.fontSize = 36f;
        label.enableAutoSizing = true;
        label.fontSizeMin = 24f;
        label.fontSizeMax = 36f;
        label.alignment = TextAlignmentOptions.Center;
        label.color = playerText.color;
        label.raycastTarget = false;
        var button = obj.GetComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
        return button;
    }

    void SetChoice(Button button, string text, bool follow, Action<bool> choose)
    {
        button.GetComponentInChildren<TMP_Text>().text = text;
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() =>
        {
            if (PauseMenu.IsOpen || CurtainTransition.IsPlaying) return;
            choices.SetActive(false);
            AudioManager.Instance?.PlaySFX("pickup");
            choose(follow);
        });
    }

    public void PlayEnding(DialogueLine[] lines)
    {
        if (!playing) StartCoroutine(EndingSteps(lines));
    }

    IEnumerator EndingSteps(DialogueLine[] lines)
    {
        playing = true;
        PrepareEndingLayer();
        var cover = CreateWhiteCover();
        endingRoot.SetActive(true);
        npcBubble.gameObject.SetActive(false);
        playerBubble.gameObject.SetActive(false);
        GameManager.I.DiscardSoup();
        for (float elapsed = 0f; elapsed < whiteRevealSeconds; elapsed += Time.unscaledDeltaTime)
        {
            float alpha = 1f - Mathf.SmoothStep(0f, 1f, elapsed / whiteRevealSeconds);
            cover.color = new Color(1f, 1f, 1f, alpha);
            yield return null;
        }
        var coverRoot = cover.canvas.gameObject;
        coverRoot.SetActive(false);
        Destroy(coverRoot);
        yield return new WaitForSecondsRealtime(imageRevealSeconds);
        foreach (var line in lines ?? Array.Empty<DialogueLine>())
        {
            if (string.IsNullOrWhiteSpace(line?.text)) continue;
            npcBubble.gameObject.SetActive(!line.playerSpeaks);
            playerBubble.gameObject.SetActive(line.playerSpeaks);
            advance = false;
            effects.Show(line.playerSpeaks ? playerButton : npcButton,
                line.playerSpeaks ? playerText : npcText, line.text, true, false, null);
            while (!advance) yield return null;
        }
        effects.Stop();
        npcBubble.gameObject.SetActive(false);
        playerBubble.gameObject.SetActive(false);
        ReturnToTitleFade.Play(GameManager.I, blackFadeSeconds, titleRevealSeconds);
    }

    void PrepareEndingLayer()
    {
        var originalScaler = endingRoot.GetComponentInParent<CanvasScaler>();
        var root = new GameObject("Ending overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = EndingSortOrder;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = originalScaler ? originalScaler.referenceResolution : new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = originalScaler ? originalScaler.matchWidthOrHeight : 0.5f;

        // Cover the viewport even when the artwork leaves margins on a different aspect ratio.
        var background = new GameObject("Backdrop", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        background.rectTransform.SetParent(root.transform, false);
        background.rectTransform.anchorMin = Vector2.zero;
        background.rectTransform.anchorMax = Vector2.one;
        background.rectTransform.offsetMin = background.rectTransform.offsetMax = Vector2.zero;
        background.color = Color.black;
        endingRoot.transform.SetParent(root.transform, false);

        // The ending owns input until returning to Start, where the run's HUD is destroyed.
        foreach (var gameplayCanvas in FindObjectsByType<Canvas>())
            if (gameplayCanvas.rootCanvas != canvas) gameplayCanvas.enabled = false;
        HideDebugOverlays();
    }

    void HideDebugOverlays()
    {
        // FMOD's playtest overlay uses OnGUI and otherwise draws above every Canvas.
        // Its runtime object uses DontSave, so the ordinary scene-object search omits it.
        foreach (var debugOverlay in Resources.FindObjectsOfTypeAll<FMODUnity.FMODRuntimeManagerOnGUIHelper>())
        {
            if (!debugOverlay.gameObject.scene.IsValid() || !debugOverlay.enabled) continue;
            hiddenDebugOverlays.Add(debugOverlay);
            debugOverlay.enabled = false;
        }
    }

    Image CreateWhiteCover()
    {
        // A screen-space canvas covers the entire viewport, including margins outside the ending artwork.
        var root = new GameObject("Ending white reveal", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = EndingSortOrder + 1;
        var cover = new GameObject("White", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        cover.rectTransform.SetParent(root.transform, false);
        cover.rectTransform.anchorMin = Vector2.zero;
        cover.rectTransform.anchorMax = Vector2.one;
        cover.rectTransform.offsetMin = cover.rectTransform.offsetMax = Vector2.zero;
        cover.color = Color.white;
        cover.raycastTarget = true;
        return cover;
    }

    void Update()
    {
        effects.Tick(Time.deltaTime);
        if (playing && hiddenDebugOverlays.Count == 0) HideDebugOverlays();
    }
    void OnDisable() => effects.Stop();
    void OnDestroy()
    {
        foreach (var debugOverlay in hiddenDebugOverlays)
            if (debugOverlay) debugOverlay.enabled = true;
    }
}
