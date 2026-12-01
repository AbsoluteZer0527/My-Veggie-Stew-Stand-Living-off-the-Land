using System.Collections;
using UnityEngine;

[RequireComponent(typeof(ForestGenerator))]
public sealed class ForestBirdFlyby : MonoBehaviour
{
    [SerializeField] BirdFlight birdPrefab;
    [SerializeField, Min(0.1f)] float flightSeconds = 5f;
    [SerializeField, Min(1f)] float distance = 28f;
    [SerializeField, Min(0.01f)] float birdScale = 0.6f;
    [SerializeField] Vector2 startViewport = new(0.92f, 0.8f);
    [SerializeField] Vector2 endViewport = new(-0.2f, 1.05f);

    IEnumerator Start()
    {
        var gm = GameManager.I;
        if (!gm || !gm.BirdDeparted || gm.ForestBirdSeen || !birdPrefab) yield break;
        var forest = GetComponent<ForestGenerator>();
        while (!forest.IsReady || CurtainTransition.IsPlaying || PauseMenu.IsOpen)
        {
            if (gm.DayOver) yield break; // don't consume the sighting behind an audit transition
            yield return null;
        }

        var view = Camera.main;
        if (!view || !gm.TryTakeForestBirdFlyby()) yield break;
        // Fix the route in world space at entry: the player can look around and follow it in the sky.
        Vector3 start = view.ViewportToWorldPoint(new Vector3(startViewport.x, startViewport.y, distance));
        Vector3 end = view.ViewportToWorldPoint(new Vector3(endViewport.x, endViewport.y, distance));
        var bird = Instantiate(birdPrefab, start, view.transform.rotation, transform);
        bird.transform.localScale = Vector3.one * birdScale;
        yield return bird.Fly(view, start, end, flightSeconds, 0.8f);
        Destroy(bird.gameObject);
    }
}
