using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One item in the night shop. NightShop copies a template card three times and fills each one.
public sealed class ShopCard : MonoBehaviour
{
    [SerializeField] Image icon;
    [SerializeField] TMP_Text nameText;
    [SerializeField] TMP_Text descriptionText;
    [Tooltip("Optional. Shows e.g. \"Lv 2 / 5\" (hidden for one-time items).")]
    [SerializeField] TMP_Text levelText;
    [SerializeField] TMP_Text priceText;
    [Tooltip("The whole card can be the button (put the Button on the card root and drag it here).")]
    [SerializeField] Button buyButton;
    [Tooltip("Optional. Shown over the card once bought.")]
    [SerializeField] GameObject soldOverlay;
    [SerializeField] Color affordablePrice = new(1f, 0.83f, 0.3f);
    [SerializeField] Color tooExpensivePrice = new(1f, 0.3f, 0.3f);

    public RectTransform Rect => (RectTransform)transform;
    public Button BuyButton => buyButton;

    public void Bind(NightShop.Item item, int currentLevel, int maxLevel, int price, bool affordable, bool sold)
    {
        if (icon)
        {
            icon.sprite = item.icon;
            icon.color = item.icon ? Color.white : item.placeholderColor;   // colored square until there's art
        }
        if (nameText) nameText.text = item.displayName;
        if (descriptionText) descriptionText.text = item.description;
        if (levelText)
        {
            levelText.gameObject.SetActive(maxLevel > 1);
            levelText.text = $"Lv {currentLevel} / {maxLevel}";
        }
        if (priceText)
        {
            priceText.text = sold ? "Sold" : $"${HUD.FormatMoney(price)}";
            priceText.color = sold || affordable ? affordablePrice : tooExpensivePrice;
        }
        if (soldOverlay) soldOverlay.SetActive(sold);
        if (buyButton) buyButton.interactable = !sold && affordable;
    }
}
