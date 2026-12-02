using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.UI;

[RequireComponent(typeof(KitchenDialogue), typeof(PigeonDelivery))]
public class KitchenController : MonoBehaviour
{
    [Header("Data")]
    public IngredientData[] ingredients;
    [Tooltip("Fewest DIFFERENT ingredients an order asks for. The most grows with the day (see Difficulty.cs).")]
    public int minOrderSize = 2;
    [Tooltip("Max copies of one ingredient in an order. Only used when GameManager's Ingredient Refresh is on.")]
    [Min(1)] public int maxCopiesPerIngredient = 2;

    [Header("Soup Pricing")]
    [Tooltip("Correct soup payout = Base Soup Price x ingredient count x Ingredient Price Multiplier, rounded to whole coins, plus a random tip.")]
    [FormerlySerializedAs("soupPrice")]
    [Min(0)] public int baseSoupPrice = 10;
    [Tooltip("Multiplier per ingredient in the served soup. Duplicate ingredients each count. At 0.5, two ingredients give a 1x multiplier.")]
    [Min(0f)] public float ingredientPriceMultiplier = 0.5f;
    [Tooltip("Minimum tip per ingredient. The soup's random tip ranges from Min x ingredient count to Max x ingredient count, inclusive.")]
    [Min(0)] public int minTipPerIngredient = 0;
    [Tooltip("Maximum tip per ingredient. At 1, a four-ingredient soup can receive up to 4 tip coins. Rolled once when served correctly.")]
    [Min(0)] public int maxTipPerIngredient = 1;

    // The first customers of the game always order these (one of each), matched by IngredientData display name.
    static readonly string[][] TutorialOrders =
    {
        new[] { "Potato", "Leek" },
        new[] { "Tomato", "Carrot" },
        new[] { "Tomato", "Onion" },
    };

    [Header("UI")]
    [SerializeField] bool showPlaytestButtons;
    public Button ingredientButtonPrefab;
    public Transform ingredientButtonParent;
    public Button cookButton, serveButton, discardButton;

    [Header("Customer")]
    public Transform customer;           // root object, feet on the floor
    [SerializeField] SpriteRenderer customerRenderer;
    [Min(0.01f)] public float entranceDuration = 0.9f;
    [Min(0f)] public float stepHeight = 0.09f;

    [Header("Customer roster")]
    [Tooltip("Unscheduled visits use NPC 0 and pick one of these sprites.")]
    [SerializeField] Sprite[] randomNpcSprites = System.Array.Empty<Sprite>();
    [Tooltip("Give each key character a unique positive ID, a name, and a sprite.")]
    [SerializeField] KeyNpc[] keyNpcs = System.Array.Empty<KeyNpc>();
    [Tooltip("Normal stew customers, including IRS. Visit numbers continue across days; nightly audits are separate.")]
    [SerializeField] KeyVisit[] keyVisits = System.Array.Empty<KeyVisit>();

    [Header("After-game random customer pool")]
    [SerializeField] Sprite[] afterGameRandomNpcSprites = System.Array.Empty<Sprite>();
    [SerializeField, NpcReference(false)] int[] afterGameNpcIds = { 2, 4 };

    [Header("Story ending")]
    [SerializeField] KitchenEnding ending;
    [SerializeField, Range(0.1f, 1f)] float confrontationExitSpeedFactor = 0.3f;

    [Header("Bird farewell")]
    [SerializeField] BirdFlight birdPrefab;
    [SerializeField, Min(0.1f)] float birdDepartureSeconds = 2.2f;

    [Header("Pot")]
    public GameObject soupVisual, readyVisual, overcookedVisual;
    public Transform throwFrom, potTarget;

    readonly Dictionary<IngredientData, Button> buttons = new();
    Camera cam;
    Vector3 customerStop;
    Sprite defaultCustomerSprite;
    bool customerEntering;
    Coroutine customerWalk;
    bool auditStarted, auditorTalking;
    bool debugGoatNextDay;
    KitchenDialogue dialogue;
    PigeonDelivery pigeonDelivery;
    bool CanServe => !customerEntering && GM.Phase == CustomerPhase.AtCounter && GM.CurrentCustomerLine == null && !GM.DayOver && !GM.StoryInputLocked;
    GameManager GM => GameManager.I;

    void Start()
    {
        AudioManager.Instance?.PlayMusic("kitchenMusic", resumeFromLast: true);
        cam = Camera.main;
        customerStop = customer.position;
        if (customerRenderer) defaultCustomerSprite = customerRenderer.sprite;
        dialogue = GetComponent<KitchenDialogue>();
        dialogue.Initialize(ResumeConversation);
        GM.InitializeDebugButtons(showPlaytestButtons);
        pigeonDelivery = GetComponent<PigeonDelivery>();
        pigeonDelivery.Initialize(cam, ResumeConversation);
        // Old button bar is optional: leave the prefab empty when using IngredientTable runners.
        if (ingredientButtonPrefab && ingredientButtonParent)
        foreach (var ing in ingredients)
        {
            var b = Instantiate(ingredientButtonPrefab, ingredientButtonParent);
            b.GetComponentInChildren<TMP_Text>().text = ing.displayName;
            b.onClick.AddListener(() => TryAddIngredient(ing));
            buttons[ing] = b;
        }
        cookButton.onClick.AddListener(() => { AudioManager.Instance?.PlaySFX("drop"); GM.StartCooking(); Deselect(); });
        serveButton.onClick.AddListener(Serve);
        discardButton.onClick.AddListener(Discard);

        if (GM.AuditInProgress) customer.gameObject.SetActive(false); // came back from the forest at day end: Update starts the IRS visit
        else if (GM.CustomersArrived == 0)
        {
            AudioManager.Instance?.PlaySFX("bellChime");
            NewCustomer();
        }
        else ResumeConversation();
    }

    // Fired when an ingredient goes into the pot. IngredientTable animates the runner.
    public event System.Action<IngredientData> IngredientAdded;
    public event System.Action PotDiscarded;

    // Adds the ingredient (cook time = ingredients × GameManager's Cook Seconds Per Ingredient). Returns true if it went in.
    public bool TryAddIngredient(IngredientData ing)
    {
        Deselect();
        if (GM.DayOver || GM.StoryInputLocked || !GM.AddIngredient(ing))
        {
            AudioManager.Instance?.PlaySFX("reject");
            return false;
        }

        AudioManager.Instance?.PlaySFX("pickup");
        if (IngredientAdded != null) IngredientAdded(ing);
        else StartCoroutine(ThrowVisual(ing.color)); // fallback sphere when no runners exist
        return true;
    }

    void Discard()
    {
        AudioManager.Instance?.PlaySFX("drop");
        PotDiscarded?.Invoke();
        GM.DiscardSoup();
        Deselect();
    }

    void Serve()
    {
        if (!CanServe) return;
        Deselect();
        var soup = GM.TakeSoup();
        if (soup == null) return;

        AudioManager.Instance?.PlaySFX("drop");
        // Exact match: same ingredients, same number of each. Extra or missing copies make it wrong.
        bool correct = soup.Count == GM.CurrentOrder.Count &&
                       GM.CurrentOrder.GroupBy(i => i).All(g => soup.Count(s => s == g.Key) == g.Count());
        if (correct)
        {
            GM.SellSoup(Mathf.RoundToInt(RollSoupPrice(soup.Count) * Upgrades.StewValueMultiplier)); // Spices upgrade
            GM.CurrentOrder.Clear();
            GM.MarkCustomerServed();
            dialogue.BeginFarewell();
        }
        else
        {
            //TODO: (customer unimpressed grumble when the stew is wrong)
            dialogue.BeginWrongOrder();   // keeps the same order; they wait until it's right
        }
        ResumeConversation();
    }

    int RollSoupPrice(int ingredientCount)
    {
        if (ingredientCount <= 0) return 0;
        float price = Mathf.Max(0, baseSoupPrice) * (float)ingredientCount * Mathf.Max(0f, ingredientPriceMultiplier);
        int tipLimit = (int.MaxValue - 1) / ingredientCount;
        int minTip = Mathf.Clamp(Mathf.Min(minTipPerIngredient, maxTipPerIngredient), 0, tipLimit) * ingredientCount;
        int maxTip = Mathf.Clamp(Mathf.Max(minTipPerIngredient, maxTipPerIngredient), 0, tipLimit) * ingredientCount;
        int tip = Random.Range(minTip, maxTip + 1);
        return Mathf.RoundToInt(price) + tip;
    }

    void Update()
    {
        if (GM.AuditInProgress && !auditStarted && !CurtainTransition.IsPlaying) BeginAudit();
        bool busy = GM.DayOver || GM.StoryInputLocked;
        if (CanServe && !GM.ForestUnlocked && (GM.ForestDialoguePending ||
            (GM.CustomersArrived >= 3 && GM.Soup == SoupState.Cooking)))
        {
            dialogue.BeginForestUnlockDialogue();
            ResumeConversation();
        }

        foreach (var kv in buttons)
        {
            kv.Value.interactable = !busy && GM.CanAddIngredient(kv.Key);
            kv.Value.image.color = GM.PotContents.Contains(kv.Key) ? kv.Key.color : Color.white;
        }
        cookButton.interactable    = !busy && GM.Soup == SoupState.Filling;
        serveButton.interactable   = CanServe && GM.Soup == SoupState.Ready;
        discardButton.interactable = !busy && GM.Soup != SoupState.Empty;

        if (soupVisual) soupVisual.SetActive(GM.Soup == SoupState.Cooking);
        if (readyVisual) readyVisual.SetActive(GM.Soup == SoupState.Ready);
        if (overcookedVisual) overcookedVisual.SetActive(GM.Soup == SoupState.Ruined);
    }

    void OnGUI()
    {
        if (!GM || !GM.ShowPlaytestButtons || GM.DayOver || GM.StoryInputLocked || GM.BirdDeparturePending || CurtainTransition.IsPlaying || PauseMenu.IsOpen) return;
        if (GUI.Button(new Rect(Screen.width - 174f, 8f, 166f, 30f), "End day (playtest)"))
            GM.EndDay();
        if (!GM.DayOver && GUI.Button(new Rect(Screen.width - 174f, 42f, 166f, 30f), "Skip NPC (playtest)"))
        {
            if (customerWalk != null) StopCoroutine(customerWalk);
            customerEntering = false;
            customerWalk = null;
            dialogue.Hide();
            dialogue.SkipVisitForPlaytest();
            pigeonDelivery.CloseLetterForPlaytest();
            ResumeConversation();
        }
        bool wasEnabled = GUI.enabled;
        GUI.enabled = wasEnabled && CanServe && GM.CurrentOrder.Count > 0;
        if (GUI.Button(new Rect(Screen.width - 174f, 76f, 166f, 30f), "Skip cooking (playtest)"))
            GM.SkipCookingForPlaytest();
        GUI.enabled = wasEnabled;
        if (GUI.Button(new Rect(Screen.width - 228f, 110f, 220f, 30f), "NPC1 -> Goat (playtest)")) JumpToGoatFarewell();
        if (GUI.Button(new Rect(Screen.width - 228f, 144f, 220f, 30f), "Grant stamina (playtest)"))
            GM.GrantStaminaForPlaytest();
    }

    void JumpToGoatFarewell()
    {
        var npc = keyNpcs.FirstOrDefault(k => k != null && k.npcId == 1);
        int farewellVisit = dialogue.GoatFarewellVisit;
        var targetVisit = keyVisits.Where(v => v?.npcId == 1).OrderBy(v => v.visitNumber)
            .Skip(Mathf.Max(0, farewellVisit - 1)).FirstOrDefault();
        if (npc == null || farewellVisit <= 0 || targetVisit == null) return;
        if (customerWalk != null) StopCoroutine(customerWalk);
        customerEntering = false;
        customerWalk = null;
        dialogue.Hide();
        pigeonDelivery.CloseLetterForPlaytest();
        GM.PrepareGoatFarewellForPlaytest(keyVisits, targetVisit.visitNumber);
        GM.CustomerArrives(1, npc.sprite);
        GM.MarkCustomerServed();
        customer.position = customerStop;
        customer.gameObject.SetActive(true);
        if (customerRenderer) customerRenderer.sprite = npc.sprite;
        debugGoatNextDay = true;
        dialogue.BeginFarewell();
        ResumeConversation();
    }

    void NewCustomer()
    {
        if (GM.TryResumeStoryCustomer())
        {
            if (GM.Phase == CustomerPhase.BetweenCustomers) ResumeConversation();
            else
            {
                customer.gameObject.SetActive(true);
                if (customerRenderer) customerRenderer.sprite = GM.CurrentNpcSprite;
                customerWalk = StartCoroutine(MoveCustomer(true));
            }
            return;
        }
        if (GM.GoatStory.BeginConfrontation())
        {
            var returningNpc = keyNpcs.First(k => k != null && k.npcId == 1);
            GM.CustomerArrives(1, returningNpc.sprite, confrontation: true);
            GM.CurrentOrder.Clear();
            dialogue.BeginGreeting();
            customer.gameObject.SetActive(true);
            if (customerRenderer) customerRenderer.sprite = returningNpc.sprite;
            customerWalk = StartCoroutine(MoveCustomer(true));
            return;
        }
        bool afterGame = GM.GoatStory.Stage == GoatStoryStage.AfterGame;
        var visit = keyVisits.FirstOrDefault(v => v?.visitNumber == GM.CustomersArrived + 1);
        var npc = keyNpcs.FirstOrDefault(k => k != null && k.npcId > 0 && k.npcId == visit?.npcId);
        var sprite = npc == null ? Pick(randomNpcSprites.Where(s => s).ToArray()) : npc.sprite;
        if (afterGame)
        {
            var pool = keyNpcs.Where(k => k != null && k.npcId != 1 && k.npcId != 3 && k.npcId != 99 && afterGameNpcIds.Contains(k.npcId)).ToArray();
            var extras = afterGameRandomNpcSprites.Where(s => s).ToArray();
            int pick = Random.Range(0, Mathf.Max(1, pool.Length + extras.Length));
            npc = pick < pool.Length ? pool[pick] : null;
            sprite = npc != null ? npc.sprite : extras.Length > 0 ? extras[pick - pool.Length] : defaultCustomerSprite;
        }
        GM.CustomerArrives(npc?.npcId ?? 0, sprite ? sprite : defaultCustomerSprite, afterGame: afterGame);
        PickOrder();
        dialogue.BeginGreeting();

        customer.gameObject.SetActive(true);
        if (customerRenderer) customerRenderer.sprite = GM.CurrentNpcSprite;
        //TODO: (NPC footsteps while walking up to the counter)
        customerWalk = StartCoroutine(MoveCustomer(true));
    }

    void PickOrder()
    {
        GM.CurrentOrder.Clear();
        int tutorial = GM.CustomersArrived - 1;
        if (tutorial < TutorialOrders.Length)
        {
            foreach (string wanted in TutorialOrders[tutorial])
            {
                var ing = ingredients.FirstOrDefault(i => i && i.displayName == wanted);
                if (ing) GM.CurrentOrder.Add(ing);
                else Debug.LogWarning($"Tutorial order: no ingredient named '{wanted}' in KitchenController's Ingredients list.");
            }
            if (GM.CurrentOrder.Count > 0) return;
        }

        int max = Mathf.Max(minOrderSize, Difficulty.MaxOrderSize);
        int n = Random.Range(minOrderSize, max + 1);
        foreach (var ing in ingredients.OrderBy(_ => Random.value).Take(n))
        {
            // Duplicates only make sense when thrown veggies come back (ingredient refresh).
            int copies = GM.ingredientRefresh ? Random.Range(1, maxCopiesPerIngredient + 1) : 1;
            for (int c = 0; c < copies; c++) GM.CurrentOrder.Add(ing);
        }
    }

    static T Pick<T>(T[] choices) where T : class =>
        choices.Length == 0 ? null : choices[Random.Range(0, choices.Length)];

    // End of day: current customer leaves, the IRS walks in and says the pass/fail lines.
    void BeginAudit()
    {
        if (!GM.AuditInProgress || auditStarted) return;
        auditStarted = true;
        StopAllCoroutines();          // cancel any customer walk in progress
        customerEntering = false;
        StartCoroutine(AuditSteps());
    }

    IEnumerator AuditSteps()
    {
        dialogue.Hide();
        if (customer.gameObject.activeSelf) yield return MoveCustomer(false, resume: false);

        int auditorNpcId = dialogue.AuditorNpcId;
        var irs = keyNpcs.FirstOrDefault(k => k != null && k.npcId == auditorNpcId);
        GM.AuditorArrives(auditorNpcId, dialogue.AuditArrivalSprite ? dialogue.AuditArrivalSprite : irs?.sprite);

        customer.gameObject.SetActive(true);
        if (customerRenderer) customerRenderer.sprite = GM.CurrentNpcSprite;
        //TODO: (IRS footsteps / ominous sting)
        yield return MoveCustomer(true, resume: false);
        var portrait = dialogue.BeginAudit(GM.AuditOutcome);
        if (customerRenderer && portrait) customerRenderer.sprite = portrait;
        auditorTalking = true;
        ResumeConversation();
    }

    void ResumeConversation()
    {
        if (GM.AuditInProgress)
        {
            if (!auditorTalking) return;                       // still walking in
            if (GM.CurrentCustomerLine == null)
            {
                auditorTalking = false;
                dialogue.Hide();
                StartCoroutine(FinishAuditVisit());
                return;
            }
            dialogue.Show(customer);
            return;
        }
        if (GM.DayOver) return;                                 // night screen / loss screen
        if (GM.BirdDeparturePending && customerEntering) return;
        if (GM.GoatStory.Stage == GoatStoryStage.Ending) return;
        if (GM.GoatStory.Stage == GoatStoryStage.Choice)
        {
            customer.gameObject.SetActive(false);
            if (GM.CurrentCustomerLine != null) dialogue.Show(null);
            else
            {
                dialogue.Hide();
                ending.ShowChoices(dialogue.FollowChoiceText, dialogue.StayChoiceText, ChooseGoatEnding);
            }
            return;
        }
        if (GM.CurrentCustomerIsConfrontation && GM.Phase == CustomerPhase.AtCounter && GM.CurrentCustomerLine == null)
        {
            GM.BeginCustomerDialogue(CustomerPhase.Farewell, System.Array.Empty<DialogueLine>());
            customerWalk = StartCoroutine(LeaveConfrontation());
            return;
        }
        if (GM.CurrentCustomerIsConfrontation && GM.Phase == CustomerPhase.Farewell) return;

        customer.gameObject.SetActive(GM.Phase != CustomerPhase.BetweenCustomers);
        pigeonDelivery.Refresh();
        if (GM.DeliveryStage == PigeonDeliveryStage.Flying || GM.DeliveryStage == PigeonDeliveryStage.WaitingForLetter ||
            (GM.DeliveryStage == PigeonDeliveryStage.Reading && GM.CurrentCustomerLine == null))
        {
            dialogue.Hide();
            return;
        }
        if (GM.CurrentCustomerLine == null && GM.Phase == CustomerPhase.Farewell)
        {
            if (GM.BirdDeparturePending)
            {
                if (!customerEntering) customerWalk = StartCoroutine(FlyBirdAway());
                return;
            }
            dialogue.BeginPersonalDialogue();
            customerWalk = StartCoroutine(DepartCustomer());
            return;
        }
        if (GM.Phase == CustomerPhase.BetweenCustomers && GM.CurrentCustomerLine == null)
        {
            if (debugGoatNextDay)
            {
                debugGoatNextDay = false;
                GM.StartGoatDayForPlaytest();
                return;
            }
            NewCustomer();
            return;
        }
        if (customerRenderer) customerRenderer.sprite = GM.CurrentNpcSprite;
        dialogue.Show(customer);
    }

    IEnumerator FinishAuditVisit()
    {
        if (GM.AuditOutcome == LossReason.None) yield return MoveCustomer(false, resume: false);
        GM.GetComponent<CurtainTransition>().Close(GM.FinishAudit);
    }

    IEnumerator DepartCustomer()
    {
        // The visit is complete before the walk, even if nightfall interrupts the animation.
        GM.CustomerDeparts();
        yield return MoveCustomer(false, resume: false);
        ResumeConversation();
    }

    IEnumerator LeaveConfrontation()
    {
        yield return MoveCustomer(false, resume: false, durationFactor: confrontationExitSpeedFactor);
        GM.GoatStory.FinishConfrontation();
        dialogue.BeginGoatDecision();
        ResumeConversation();
    }

    void ChooseGoatEnding(bool follow)
    {
        if (!GM.GoatStory.Choose(follow)) return;
        if (follow) ending.PlayEnding(dialogue.EndingLines);
        else ResumeConversation();
    }

    IEnumerator FlyBirdAway()
    {
        customerEntering = true;
        dialogue.Hide();
        Vector3 start = customerRenderer ? customerRenderer.bounds.center : customer.position + Vector3.up;
        customer.gameObject.SetActive(false); // remove the human sprite and its ground shadow together
        if (birdPrefab && cam)
        {
            var bird = Instantiate(birdPrefab, start, cam.transform.rotation, transform);
            float depth = cam.WorldToViewportPoint(start).z;
            Vector3 end = cam.ViewportToWorldPoint(new Vector3(-0.2f, 1.2f, depth));
            yield return bird.Fly(cam, start, end, birdDepartureSeconds, 0.65f);
            Destroy(bird.gameObject);
        }
        else Debug.LogWarning("Bird farewell needs a Bird Flight prefab and a camera.", this);

        GM.CompleteBirdDeparture();
        GM.CustomerDeparts();
        customerEntering = false;
        customerWalk = null;
        dialogue.BeginPersonalDialogue();
        ResumeConversation();
    }

    IEnumerator MoveCustomer(bool arriving, bool resume = true, float durationFactor = 1f)
    {
        customerEntering = true;
        dialogue.Hide();

        Vector3 offscreen = customerStop + (arriving ? Vector3.right : Vector3.left) * 8f;
        if (cam)
        {
            Vector3 viewport = cam.WorldToViewportPoint(customerStop);
            viewport.x = arriving ? 1.2f : -0.2f;
            offscreen = cam.ViewportToWorldPoint(viewport);
        }

        Vector3 start = arriving ? offscreen : customer.position;
        Vector3 end = arriving ? customerStop : offscreen;
        float duration = Mathf.Max(0.01f, entranceDuration * durationFactor);
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            float t = elapsed / duration;
            float slide = Mathf.SmoothStep(0f, 1f, t);
            float bob = Mathf.Abs(Mathf.Sin(slide * Mathf.PI * 4f)) * stepHeight;
            customer.position = Vector3.Lerp(start, end, slide) + Vector3.up * bob;
            yield return null;
        }
        customer.position = end;
        if (!arriving) customer.gameObject.SetActive(false);
        customerEntering = false;
        customerWalk = null;
        if (resume) ResumeConversation();
    }

    IEnumerator ThrowVisual(Color color)
    {
        if (!throwFrom || !potTarget) yield break;
        //TODO: (whoosh as the ingredient is thrown)
        var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(ball.GetComponent<Collider>());
        ball.transform.localScale = Vector3.one * 0.3f;
        ball.GetComponent<Renderer>().material.color = color;

        Vector3 a = throwFrom.position, b = potTarget.position;
        for (float t = 0; t < 1f; t += Time.deltaTime / 0.4f)
        {
            ball.transform.position = Vector3.Lerp(a, b, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.5f;
            yield return null;
        }
        AudioManager.Instance?.PlaySFX("splash");
        Destroy(ball);
    }

    static void Deselect()
    {
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
    }
}
