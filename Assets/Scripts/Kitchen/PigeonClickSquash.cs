using UnityEngine;
using UnityEngine.EventSystems;

[DisallowMultipleComponent]
public sealed class PigeonClickSquash : MonoBehaviour, IPointerClickHandler
{
    Vector3 restScale;
    float elapsed;
    bool playing;

    public void Play()
    {
        var game = GameManager.I;
        if (!game || game.DeliveryStage != PigeonDeliveryStage.Complete ||
            game.DayOver || CurtainTransition.IsPlaying) return;
        if (!playing) restScale = transform.localScale;
        elapsed = 0f;
        playing = true;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left) Play();
    }

    void Update()
    {
        if (!playing) return;
        elapsed += Time.unscaledDeltaTime;
        float compression = KitchenDialogueEffects.SpeakerSquash(elapsed);
        transform.localScale = Vector3.Scale(restScale, new Vector3(1f + compression, 1f - compression, 1f));
        if (elapsed >= KitchenDialogueEffects.SpeakerSquashSeconds) Restore();
    }

    void OnDisable() => Restore();

    void Restore()
    {
        if (playing) transform.localScale = restScale;
        playing = false;
    }
}
