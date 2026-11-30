using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Night shop, played by NightScreen after the piggy bank has tallied up.
// The summary slides down off the screen, three upgrade cards drop in from the top,
// the player buys any they can afford, and Continue starts the next morning.
// Goes on the NightScreen object (Systems prefab), next to NightScreen.
public sealed class NightShop : MonoBehaviour
{
    [System.Serializable]
    public class Item
    {
        public UpgradeId upgrade;
        public string displayName;
        [TextArea(1, 3)] public string description;
        [Tooltip("Leave empty for a colored placeholder square.")]
        public Sprite icon;
        public Color placeholderColor = Color.white;
        [Min(0), Tooltip("Price of the first purchase.")] public int basePrice = 50;
        [Min(0), Tooltip("Added to the price for every level already owned.")] public int priceIncrease = 0;

        public int PriceAt(int level) => basePrice + priceIncrease * level;
    }

    [Header("Night screen parts that slide away")]
    [Tooltip("Day counter, summary texts, piggy balance... everything that should slide down when the shop opens.")]
    [SerializeField] RectTransform[] slideOut = System.Array.Empty<RectTransform>();

    [Header("Shop UI (children of the night screen Panel)")]
    [Tooltip("Holds the whole shop. Hidden until the shop opens.")]
    [SerializeField] RectTransform shopRoot;
    [Tooltip("A card inside Shop Root. It's hidden and copied once per offer, side by side around its own position.")]
    [SerializeField] ShopCard cardTemplate;
    [SerializeField, Min(0f)] float cardSpacing = 60f;
    [Tooltip("Optional. Shows the piggy bank while shopping.")]
    [SerializeField] TMP_Text balanceText;
    [SerializeField] Button continueButton;

    [Header("Timing (seconds)")]
    [SerializeField, Min(0.01f)] float slideSeconds = 0.5f;
    [SerializeField, Min(0f)] float cardStagger = 0.12f;

    [Header("Stock")]
    [SerializeField, Min(1)] int offersPerNight = 3;
    [Tooltip("Any upgrade missing from this list is added at runtime with its default name and price.")]
    [SerializeField] Item[] items = DefaultItems();

    static Item[] DefaultItems() => new Item[]
    {
        new() { upgrade = UpgradeId.Minimap,    displayName = "Map",          description = "A map of the forest. Press M to enlarge.",
                placeholderColor = new Color(0.85f, 0.75f, 0.5f), basePrice = 50 },
        new() { upgrade = UpgradeId.ExtraHeart, displayName = "Extra Heart",  description = "+1 heart in the forest.",
                placeholderColor = new Color(0.9f, 0.25f, 0.3f),  basePrice = 75, priceIncrease = 25 },
        new() { upgrade = UpgradeId.Reload,     displayName = "Quick Reload", description = "Reload faster.",
                placeholderColor = new Color(0.55f, 0.55f, 0.6f), basePrice = 50, priceIncrease = 25 },
        new() { upgrade = UpgradeId.Lime,       displayName = "Lime",         description = "Ready stew lasts 25% longer before burning.",
                placeholderColor = new Color(0.55f, 0.85f, 0.3f), basePrice = 30, priceIncrease = 10 },
        new() { upgrade = UpgradeId.Spices,     displayName = "Spices",       description = "Stew sells for 20% more.",
                placeholderColor = new Color(0.85f, 0.45f, 0.15f), basePrice = 60, priceIncrease = 30 },
        new() { upgrade = UpgradeId.Coals,      displayName = "Coals",        description = "Stew cooks 10% faster.",
                placeholderColor = new Color(0.25f, 0.2f, 0.2f),  basePrice = 40, priceIncrease = 20 },
        new() { upgrade = UpgradeId.Sprint,     displayName = "Running Boots", description = "Hold Shift to sprint.",
                placeholderColor = new Color(0.55f, 0.35f, 0.2f), basePrice = 60 },
        new() { upgrade = UpgradeId.SprintSpeed, displayName = "Swift Laces", description = "Sprint 10% faster.",
                placeholderColor = new Color(0.95f, 0.85f, 0.3f), basePrice = 40, priceIncrease = 15 },
        new() { upgrade = UpgradeId.Stamina,    displayName = "Second Wind",  description = "Sprint 25% longer.",
                placeholderColor = new Color(0.35f, 0.75f, 0.9f), basePrice = 40, priceIncrease = 15 },
        new() { upgrade = UpgradeId.Bounties,   displayName = "Higher Bounties", description = "+15% chance each species pays double today.",
                placeholderColor = new Color(1f, 0.83f, 0.3f),   basePrice = 70, priceIncrease = 30 },
    };

    readonly List<ShopCard> cards = new();
    readonly List<Item> offers = new();
    readonly List<bool> sold = new();
    Vector2[] slideHomes;
    Vector2 shopHome;
    bool continued;

    void Awake()
    {
        // Upgrades added after this component was set up still get sold.
        var stock = new List<Item>(items);
        foreach (var item in DefaultItems())
            if (!stock.Exists(i => i != null && i.upgrade == item.upgrade)) stock.Add(item);
        items = stock.ToArray();
        slideHomes = new Vector2[slideOut.Length];
        for (int i = 0; i < slideOut.Length; i++)
            if (slideOut[i]) slideHomes[i] = slideOut[i].anchoredPosition;
        if (shopRoot) shopHome = shopRoot.anchoredPosition;
        if (cardTemplate) cardTemplate.gameObject.SetActive(false);
        if (continueButton) continueButton.onClick.AddListener(() =>
        {
            AudioManager.Instance?.PlaySFX("pickup");
            continued = true;
        });
        ResetView();
    }

    // Night screen starts over: summary back in place, shop hidden.
    public void ResetView()
    {
        for (int i = 0; i < slideOut.Length; i++)
            if (slideOut[i])
            {
                slideOut[i].anchoredPosition = slideHomes[i];
                slideOut[i].gameObject.SetActive(true);
            }
        if (shopRoot)
        {
            shopRoot.anchoredPosition = shopHome;
            shopRoot.gameObject.SetActive(false);
        }
        foreach (var card in cards) if (card) Destroy(card.gameObject);
        cards.Clear();
    }

    float ScreenHeight => shopRoot && shopRoot.parent is RectTransform parent ? parent.rect.height : 1080f;

    public IEnumerator Run()
    {
        var gm = GameManager.I;
        if (!gm || !shopRoot || !cardTemplate) yield break;
        continued = false;

        // 1. Summary slides down and out.
        float drop = ScreenHeight;
        for (float t = 0f; t < slideSeconds; t += Time.deltaTime)
        {
            float e = EaseIn(t / slideSeconds);
            for (int i = 0; i < slideOut.Length; i++)
                if (slideOut[i]) slideOut[i].anchoredPosition = slideHomes[i] + Vector2.down * (drop * e);
            yield return null;
        }
        // Gone for good while shopping: just the curtain backdrop and the cards.
        for (int i = 0; i < slideOut.Length; i++)
            if (slideOut[i]) slideOut[i].gameObject.SetActive(false);

        // 2. Roll tonight's stock and build the cards above the screen.
        RollOffers();
        shopRoot.gameObject.SetActive(true);
        if (continueButton) continueButton.gameObject.SetActive(false);
        var home = cardTemplate.Rect.anchoredPosition;
        float width = cardTemplate.Rect.rect.width + cardSpacing;
        var cardHomes = new Vector2[offers.Count];
        for (int i = 0; i < offers.Count; i++)
        {
            var card = Instantiate(cardTemplate, cardTemplate.transform.parent);
            card.name = "Card " + offers[i].displayName;
            card.gameObject.SetActive(true);
            cardHomes[i] = home + Vector2.right * (width * (i - (offers.Count - 1) * 0.5f));
            card.Rect.anchoredPosition = cardHomes[i] + Vector2.up * drop;
            int index = i;
            if (card.BuyButton) card.BuyButton.onClick.AddListener(() => Buy(index));
            cards.Add(card);
        }
        Refresh();

        // 3. Cards drop in one after another.
        float total = slideSeconds + cardStagger * Mathf.Max(0, offers.Count - 1);
        for (float t = 0f; t < total; t += Time.deltaTime)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                float e = EaseOutBack(Mathf.Clamp01((t - cardStagger * i) / slideSeconds));
                cards[i].Rect.anchoredPosition = cardHomes[i] + Vector2.up * (drop * (1f - e));
            }
            yield return null;
        }
        for (int i = 0; i < cards.Count; i++) cards[i].Rect.anchoredPosition = cardHomes[i];

        // 4. Shop until Continue.
        if (continueButton) continueButton.gameObject.SetActive(true);
        else continued = true;
        while (!continued) yield return null;
        if (continueButton) continueButton.gameObject.SetActive(false);
    }

    void RollOffers()
    {
        offers.Clear();
        sold.Clear();
        var pool = new List<Item>();
        foreach (var item in items)
            if (item != null && Upgrades.CanOffer(item.upgrade) && !pool.Exists(p => p.upgrade == item.upgrade))
                pool.Add(item);

        // Guaranteed items (e.g. the map) every night until bought, then random picks for the rest.
        foreach (var item in pool.FindAll(p => Upgrades.IsGuaranteed(p.upgrade)))
            if (offers.Count < offersPerNight) offers.Add(item);
        pool.RemoveAll(offers.Contains);
        while (offers.Count < offersPerNight && pool.Count > 0)
        {
            int pick = Random.Range(0, pool.Count);
            offers.Add(pool[pick]);
            pool.RemoveAt(pick);
        }
        foreach (var _ in offers) sold.Add(false);
    }

    void Buy(int index)
    {
        var gm = GameManager.I;
        if (!gm || index >= offers.Count || sold[index] || continued) return;
        var item = offers[index];
        if (!gm.BuyUpgrade(item.upgrade, item.PriceAt(gm.UpgradeLevel(item.upgrade))))
        {
            AudioManager.Instance?.PlaySFX("reject");
            return;
        }
        AudioManager.Instance?.PlaySFX("money");
        sold[index] = true;
        StartCoroutine(Punch(cards[index].Rect));
        Refresh();
    }

    // Prices, levels and affordability for every card (buying one can make the others too expensive).
    void Refresh()
    {
        var gm = GameManager.I;
        if (!gm) return;
        for (int i = 0; i < cards.Count; i++)
        {
            var item = offers[i];
            int level = gm.UpgradeLevel(item.upgrade);
            int price = item.PriceAt(level);
            cards[i].Bind(item, level, Upgrades.MaxLevel(item.upgrade), price, gm.Savings >= price, sold[i]);
        }
        if (balanceText)
            balanceText.text = (gm.Savings < 0 ? "-$" : "$") + HUD.FormatMoney(System.Math.Abs(gm.Savings));
    }

    static IEnumerator Punch(RectTransform rect)
    {
        for (float t = 0f; t < 0.2f; t += Time.deltaTime)
        {
            rect.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(t / 0.2f * Mathf.PI));
            yield return null;
        }
        rect.localScale = Vector3.one;
    }

    static float EaseIn(float t) => t * t;

    static float EaseOutBack(float t)
    {
        const float c1 = 1.4f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
    }
}
