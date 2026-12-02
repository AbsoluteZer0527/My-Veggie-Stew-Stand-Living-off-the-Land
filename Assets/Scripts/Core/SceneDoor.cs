using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public class SceneDoor : MonoBehaviour, IPointerClickHandler
{
    public string sceneToLoad = "Forest";
    public Key hotkey = Key.None;

    void Update()
    {
        if (hotkey == Key.None || Keyboard.current == null) return;
        // The keyboard shortcut intentionally bypasses the tutorial's mouse-door lock.
        if (Keyboard.current[hotkey].wasPressedThisFrame) Travel();
    }

    public void OnPointerClick(PointerEventData e) => Go();

    public void Go()
    {
        if (sceneToLoad == "Forest" && (!GameManager.I || !GameManager.I.ForestUnlocked))
        {
            AudioManager.Instance?.PlaySFX("reject");
            return;
        }
        Travel();
    }

    void Travel()
    {
        if (PauseMenu.IsOpen || CurtainTransition.IsPlaying) return;
        if (GameManager.I != null && (GameManager.I.DayOver || GameManager.I.BirdDeparturePending || GameManager.I.StoryInputLocked)) return;
        AudioManager.Instance?.PlaySFX("pickup");
        CurtainTransition.TransitionTo(sceneToLoad);
    }
}
