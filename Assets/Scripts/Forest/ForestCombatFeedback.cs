using UnityEngine;
using UnityEngine.UI;

// A rough red border on damage, kept below the HUD and transition curtain.
public sealed class ForestCombatFeedback : MonoBehaviour
{
    PlayerController player;
    Canvas canvas;
    RawImage border;
    Texture2D borderTexture;
    float damageTime;

    public void Initialize(PlayerController controller)
    {
        if (canvas) return;
        player = controller;
        var root = new GameObject("Combat feedback", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.transform.SetParent(transform, false);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 8; // Below HUD, letters and the transition curtain.
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        borderTexture = MakeTexture();
        border = MakeRaw("Damage edges", borderTexture);
        border.rectTransform.anchorMin = Vector2.zero;
        border.rectTransform.anchorMax = Vector2.one;
        border.rectTransform.offsetMin = border.rectTransform.offsetMax = Vector2.zero;
    }

    RawImage MakeRaw(string label, Texture2D texture)
    {
        var image = new GameObject(label, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        image.transform.SetParent(canvas.transform, false);
        image.texture = texture;
        image.raycastTarget = false;
        image.enabled = false;
        return image;
    }

    public void ShowDamage()
    {
        damageTime = 0.3f;
        if (player) player.AddCameraKick(new Vector3(2f, 0f, 1.8f));
    }

    void LateUpdate()
    {
        if (!canvas) return;
        bool visible = player && player.CanAct && !PauseMenu.IsOpen;
        canvas.enabled = visible;
        if (!visible) { damageTime = 0f; return; }
        damageTime = Mathf.Max(0f, damageTime - Time.deltaTime);
        border.enabled = damageTime > 0f;
        border.color = new Color(0.8f, 0.06f, 0.035f, damageTime / 0.3f * 0.75f);
    }

    static Texture2D MakeTexture()
    {
        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 p = new Vector2(x + 0.5f, y + 0.5f) / size * 2f - Vector2.one;
            float angle = Mathf.Atan2(p.y, p.x);
            float distance = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y));
            float roughness = 0.025f * Mathf.Sin(angle * 37f) + 0.018f * Mathf.Sin(angle * 61f);
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f + roughness, 1f, distance));
            pixels[y * size + x] = new Color(1f, 1f, 1f, a);
        }
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }

    void OnDisable()
    {
        if (canvas) canvas.enabled = false;
        damageTime = 0f;
    }

    void OnDestroy()
    {
        if (borderTexture) Destroy(borderTexture);
    }
}
