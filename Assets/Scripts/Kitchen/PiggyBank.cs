using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

// The displayed balance includes today's payouts and settled rent.
// Works on either:
//  - a 2D sprite (SpriteRenderer) + BoxCollider2D: hover comes from the camera's Physics 2D Raycaster
//    (PigeonDelivery adds one to the main camera at startup), or
//  - a UI Image with Raycast Target on.
public class PiggyBank : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Tooltip("Live piggy bank balance.")]
    [SerializeField] TMP_Text amountText;
    [Tooltip("How long the amount stays visible after money arrives or a coin finishes falling. Text uses its own Inspector color.")]
    [SerializeField, Min(0f)] float amountShowSeconds = 2.5f;
    [SerializeField] Transform bankVisual;
    [SerializeField] Sprite coinSprite;
    [SerializeField] Vector2 slotPosition = new(0f, 0.78f);
    const float DropSeconds = 0.4f;
    GameManager subscribedGame;
    SpriteRenderer coin;
    int pendingDrops;
    float dropTime;
    [SerializeField, Min(0f)] float shakeDegrees = 4f;
    [SerializeField, Min(0f)] float shakesPerSecond = 5f;

    bool hovered;
    Quaternion restRotation;
    float hoverStart;
    float amountVisibleUntil;

    void OnEnable()
    {
        if (amountText) amountText.gameObject.SetActive(false);
        Subscribe();
    }
    void Start() => Subscribe(); // GameManager.Awake may run after OnEnable.

    void Subscribe()
    {
        var game = GameManager.I;
        if (!game || subscribedGame == game) return;
        subscribedGame = game;
        game.MoneyEarned += QueueCoin;
    }

    void QueueCoin()
    {
        pendingDrops++;
        amountVisibleUntil = Time.unscaledTime + amountShowSeconds;
    }

    void OnDisable()
    {
        if (subscribedGame) subscribedGame.MoneyEarned -= QueueCoin;
        subscribedGame = null;
        pendingDrops = 0;
        dropTime = 0f;
        amountVisibleUntil = 0f;
        if (coin) coin.enabled = false;
        SetHovered(false);
        if (amountText) amountText.gameObject.SetActive(false);
    }

    //TODO: (coin jingle on hover)
    public void OnPointerEnter(PointerEventData eventData) => SetHovered(true);
    public void OnPointerExit(PointerEventData eventData) => SetHovered(false);

    void SetHovered(bool on)
    {
        if (bankVisual && on && !hovered)
        {
            restRotation = bankVisual.localRotation;
            hoverStart = Time.unscaledTime;
        }
        else if (bankVisual && !on && hovered) bankVisual.localRotation = restRotation;
        hovered = on;
    }

    void LateUpdate()
    {
        if (hovered && bankVisual)
        {
            float phase = (Time.unscaledTime - hoverStart) * shakesPerSecond * 2f * Mathf.PI;
            bankVisual.localRotation = restRotation * Quaternion.AngleAxis(Mathf.Sin(phase) * shakeDegrees, Vector3.forward);
        }
        var gm = GameManager.I;
        AnimateCoin();
        if (!amountText) return;
        bool droppingCoin = pendingDrops > 0 && coinSprite && bankVisual;
        bool show = gm != null && (hovered || droppingCoin || Time.unscaledTime < amountVisibleUntil);
        if (amountText.gameObject.activeSelf != show) amountText.gameObject.SetActive(show);
        if (!show) return;
        long s = gm.Savings;
        amountText.text = (s < 0 ? "-$" : "$") + HUD.FormatMoney(System.Math.Abs(s));
    }

    void AnimateCoin()
    {
        if (pendingDrops == 0 || !coinSprite || !bankVisual) return;
        if (!coin)
        {
            var bank = bankVisual.GetComponent<SpriteRenderer>();
            coin = new GameObject("Falling coin").AddComponent<SpriteRenderer>();
            coin.transform.SetParent(bankVisual, false);
            coin.gameObject.layer = bank.gameObject.layer;
            coin.sprite = coinSprite;
            coin.sortingLayerID = bank.sortingLayerID;
            coin.sortingOrder = bank.sortingOrder + 1;
        }
        dropTime += Time.deltaTime;
        float t = Mathf.Clamp01(dropTime / DropSeconds);
        coin.transform.localPosition = (Vector3)(slotPosition + Vector2.up * (1f - t * t) * 1.5f);
        coin.transform.localScale = Vector3.one * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1f, t)));
        coin.enabled = t < 1f;
        if (t >= 1f)
        {
            pendingDrops--;
            dropTime = 0f;
            amountVisibleUntil = Time.unscaledTime + amountShowSeconds;
        }
    }
}
