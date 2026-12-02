using UnityEngine;
using UnityEngine.UI;

// Forest stamina HUD: boot icon + vertical stamina artwork.
// Hidden until Sprint is bought. Upgrades extend sprint duration without stretching the artwork.
// Goes on the "Stamina" object on the forest canvas.
public sealed class StaminaBar : MonoBehaviour
{
    [SerializeField] PlayerController player;
    [Tooltip("Bar background. Keeps its configured height and uses the stamina sprite's aspect ratio.")]
    [SerializeField] RectTransform bar;
    [Tooltip("Child of Bar using the stamina sprite. Drains from the top without squeezing the artwork.")]
    [SerializeField] Image fill;
    [SerializeField] Color fillColor = Color.white;
    [SerializeField] Color exhaustedColor = new(1f, 1f, 1f, 0.35f);

    // Upgrades only change at night, so the forest HUD is set up once per visit.
    void Start()
    {
        if (!Upgrades.Has(UpgradeId.Sprint)) { gameObject.SetActive(false); return; }
        if (!player) player = FindAnyObjectByType<PlayerController>();
        if (!fill) return;
        if (bar && fill.sprite)
            bar.sizeDelta = new Vector2(bar.sizeDelta.y * fill.sprite.rect.width / fill.sprite.rect.height, bar.sizeDelta.y);
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Vertical;
        fill.fillOrigin = (int)Image.OriginVertical.Bottom;
        var rect = fill.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    void LateUpdate()
    {
        if (!player || !fill) return;
        fill.fillAmount = player.Stamina01;
        // Blinks while it's too empty to sprint; white tint preserves the PNG's painted colors.
        fill.color = player.Exhausted
            ? Color.Lerp(exhaustedColor, fillColor * 0.6f, Mathf.PingPong(Time.time * 4f, 1f))
            : fillColor;
    }
}
