using UnityEngine;
using UnityEngine.UI;

// Forest stamina HUD: boot icon + bar.
// Hidden until Sprint is bought. The bar gets longer with each Stamina upgrade.
// Goes on the "Stamina" object on the forest canvas.
public sealed class StaminaBar : MonoBehaviour
{
    [SerializeField] PlayerController player;
    [Tooltip("Bar background. Its width grows +25% per Stamina upgrade, so set its pivot to the left (x = 0).")]
    [SerializeField] RectTransform bar;
    [Tooltip("Child of Bar. Its right edge is moved to show the stamina left, so any plain Image works (no sprite needed).")]
    [SerializeField] Image fill;
    [SerializeField] Color fillColor = new(0.45f, 0.85f, 0.35f);
    [SerializeField] Color exhaustedColor = new(0.9f, 0.3f, 0.25f);
    float baseWidth;

    void Awake()
    {
        if (bar) baseWidth = bar.sizeDelta.x;
    }

    // Upgrades only change at night, so the forest HUD is set up once per visit.
    void Start()
    {
        if (!Upgrades.Has(UpgradeId.Sprint)) { gameObject.SetActive(false); return; }
        if (!player) player = FindAnyObjectByType<PlayerController>();
        if (bar) bar.sizeDelta = new Vector2(baseWidth * Upgrades.StaminaMultiplier, bar.sizeDelta.y);
    }

    void LateUpdate()
    {
        if (!player || !fill) return;
        var rect = fill.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = new Vector2(player.Stamina01, 1f);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        // Blinks red while it's too empty to sprint.
        fill.color = player.Exhausted
            ? Color.Lerp(exhaustedColor, fillColor * 0.6f, Mathf.PingPong(Time.time * 4f, 1f))
            : fillColor;
    }
}
