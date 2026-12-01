using System.Collections;
using UnityEngine;
using UnityEngine.AI;

public sealed class GoatAI : CreatureAI
{
    [Header("Story goat")]
    [SerializeField, Min(0.1f)] float noticeRadius = 8f;
    [SerializeField, Min(0.1f), Tooltip("Matches the deer's normal fleeing speed.")] float fleeSpeed = 4.5f;
    [SerializeField, Min(1f)] float escapeDistance = 22f;
    [SerializeField, Min(1f)] float minimumFleeSeconds = 5f;
    [SerializeField, Min(1f), Tooltip("Escape even if the player keeps chasing; prevents a stuck encounter.")] float maximumFleeSeconds = 15f;
    [Header("First sighting")]
    [SerializeField, Min(0f)] float bumpBackDistance = 0.65f;
    [SerializeField, Min(0.01f)] float bumpBackSeconds = 0.28f;
    Vector3 bumpDirection;
    float bumpElapsed, bumpMoved;
    bool bumpingBack;
    float repathAt;
    bool escaping;
    GameManager GM => GameManager.I;

    protected override void Tick()
    {
        if (!GM || escaping || !GM.GoatStory.SpecialForest) return;
        if (CurtainTransition.IsPlaying || PauseMenu.IsOpen) { agent.isStopped = true; return; }
        var story = GM.GoatStory;
        if (story.Stage == GoatStoryStage.Waiting && Vector3.Distance(player.position, transform.position) <= noticeRadius)
        {
            story.NoticePlayer();
            BeginBumpBack();
        }
        story.Tick(Time.deltaTime, GM.CustomersArrived);
        if (story.Stage != GoatStoryStage.Fleeing)
        {
            agent.isStopped = true;
            if (bumpingBack) BumpBack();
            GM.RememberGoatPosition(transform.position);
            return;
        }
        bumpingBack = false;
        GM.RememberGoatPosition(transform.position);

        agent.isStopped = false;
        agent.speed = fleeSpeed;
        agent.acceleration = 12f;
        if (Time.time >= repathAt || (!agent.pathPending && agent.remainingDistance < 0.5f))
        {
            repathAt = Time.time + 0.8f;
            PickEscapeRoute();
        }
        float distance = Vector3.Distance(player.position, transform.position);
        if (story.FleeSeconds >= maximumFleeSeconds ||
            (story.FleeSeconds >= minimumFleeSeconds && distance >= escapeDistance && !CanSeePlayer(escapeDistance + 5f)))
            StartCoroutine(Escape());
    }

    void BeginBumpBack()
    {
        // Waiting -> Watching happens once per encounter, even when the forest is reloaded.
        bumpDirection = transform.position - player.position;
        bumpDirection.y = 0f;
        bumpDirection = bumpDirection.sqrMagnitude > 0.01f ? bumpDirection.normalized : transform.forward;
        bumpElapsed = bumpMoved = 0f;
        bumpingBack = bumpBackDistance > 0f;
        agent.ResetPath();
    }

    void BumpBack()
    {
        float duration = Mathf.Max(0.01f, bumpBackSeconds);
        bumpElapsed = Mathf.Min(duration, bumpElapsed + Time.deltaTime);
        float t = bumpElapsed / duration;
        float distance = bumpBackDistance * (1f - (1f - t) * (1f - t));
        // NavMesh movement keeps the recoil out of walls; Creature supplies the movement-driven hop.
        agent.Move(bumpDirection * (distance - bumpMoved));
        bumpMoved = distance;
        bumpingBack = bumpElapsed < duration;
    }

    void PickEscapeRoute()
    {
        Vector3 away = transform.position - player.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
        away.Normalize();
        float best = float.NegativeInfinity;
        Vector3 destination = transform.position;
        var path = new NavMeshPath();
        for (int i = 0; i < 8; i++)
        {
            Vector3 direction = Quaternion.Euler(0f, i * 45f, 0f) * away;
            Vector3 target = transform.position + direction * 12f;
            if (!NavMesh.SamplePosition(target, out var hit, 4f, NavMesh.AllAreas) ||
                !agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            Vector3 delta = hit.position - transform.position;
            if (delta.sqrMagnitude < 1f) continue;
            float score = Vector3.Dot(delta, away) + delta.magnitude * 0.25f;
            if (score <= best) continue;
            best = score;
            destination = hit.position;
        }
        if (best > float.NegativeInfinity) agent.SetDestination(destination);
    }

    public override void OnDamaged(int remainingHealth)
    {
        if (!GM) return;
        bumpingBack = false; // A shot interrupts the reaction and starts fleeing immediately.
        GM.RecordGoatDamage(remainingHealth, transform.position);
        repathAt = 0f;
    }

    IEnumerator Escape()
    {
        escaping = true;
        foreach (var hitbox in GetComponentsInChildren<Collider>()) hitbox.enabled = false;
        GM.GoatStory.Escape();
        Color color = creature.Visual.color;
        for (float elapsed = 0f; elapsed < 0.4f; elapsed += Time.deltaTime)
        {
            creature.Visual.color = new Color(color.r, color.g, color.b, 1f - elapsed / 0.4f);
            yield return null;
        }
        Destroy(gameObject);
    }
}
