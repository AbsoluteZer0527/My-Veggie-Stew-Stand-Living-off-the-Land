using System.Collections;
using UnityEngine;

// Shared by the kitchen transformation and the forest sky flyby. SpriteLoop supplies the wing animation.
[RequireComponent(typeof(SpriteRenderer), typeof(SpriteLoop))]
public sealed class BirdFlight : MonoBehaviour
{
    public IEnumerator Fly(Camera view, Vector3 start, Vector3 end, float seconds, float endScale = 1f)
    {
        Vector3 initialScale = transform.localScale;
        seconds = Mathf.Max(0.1f, seconds);
        for (float elapsed = 0f; elapsed < seconds; elapsed += Time.deltaTime)
        {
            float t = elapsed / seconds;
            transform.position = Vector3.Lerp(start, end, t);
            transform.localScale = initialScale * Mathf.Lerp(1f, endScale, t);
            if (view) transform.rotation = view.transform.rotation;
            yield return null;
        }
        transform.position = end;
        transform.localScale = initialScale * endScale;
    }
}
