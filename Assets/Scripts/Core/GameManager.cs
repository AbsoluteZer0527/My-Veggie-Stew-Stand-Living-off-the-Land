using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

public enum SoupState { Empty, Filling, Cooking, Ready, Ruined }
public enum CustomerPhase { AtCounter, Farewell, BetweenCustomers }
public enum PigeonDeliveryStage { NotStarted, Flying, WaitingForLetter, Reading, Complete }
// None = daytime. Audit = IRS visit in the kitchen. Summary = black night screen. Lost = game over screen.
public enum NightPhase { None, Audit, Summary, Lost }
public enum LossReason { None, Jail, Evicted }

public class GameManager : MonoBehaviour
{
    public static GameManager I { get; private set; }

    [Header("Day")]
    public float dayLength = 300f;
    [Tooltip("Rent charged on the first night.")]
    [Min(0)] public int rentPerDay = 80;
    [Tooltip("Added to rent each difficulty level, up to day 10.")]
    [Min(0)] public int rentIncreasePerLevel = 20;
    [Tooltip("Extra rent per difficulty level after day 5, up to day 10.")]
    [Min(0)] public int lateRentIncreasePerLevel = 30;
    [Min(1), Tooltip("Playtest: start the game on this day (difficulty and rent follow it). Keep at 1 for release.")]
    public int startDay = 1;
    public float TimeLeft { get; private set; }
    public NightPhase Night { get; private set; }
    public LossReason Loss { get; private set; }
    public bool DayOver => Night != NightPhase.None;          // freezes normal gameplay
    public LossReason AuditOutcome { get; private set; }
    public bool AuditInProgress => Night == NightPhase.Audit;
    public bool AuditorPresent { get; private set; }
    public int Day { get; private set; } = 1;
    public long RentDue => rentPerDay + (long)rentIncreasePerLevel * (Difficulty.Level - 1) +
        (long)lateRentIncreasePerLevel * Mathf.Max(0, Difficulty.Level - 5);

    [Header("Tutorial (the first customers of the game)")]
    [Tooltip("While customer 1, 2, ... is the latest arrival, the day clock stops at this fraction of the day. " +
             "Customers past the end of the list don't stop it.")]
    public float[] tutorialClockCaps = { 0.25f, 0.5f };
    [Tooltip("Fixed cook seconds for customer 1, 2, 3... (customer 3 is long so the player can explore the forest). " +
             "Customers past the end of the list use the normal cook time.")]
    public float[] tutorialCookSeconds = { 5f, 10f, 60f };

    [Header("Soup")]
    [Tooltip("Cook time = ingredients in the pot × this")]
    public float cookSecondsPerIngredient = 5f;
    [Tooltip("On: thrown ingredients fall back onto the board and can be added again (duplicates allowed).\n" +
             "Off: each ingredient goes in once and stays in the soup until Discard.")]
    public bool ingredientRefresh = true;
    [Min(0f), Tooltip("Seconds to serve ready stew on day 1. The window shortens to one third by day 10.")]
    public float servingWindowSeconds = 15f;
    [Min(0f), Tooltip("The clock starts ticking this many seconds before the soup is ready.")]
    public float clockTickSeconds = 5f;
    [Min(0f), Tooltip("Seconds the exploded timer stays on the HUD.")]
    public float explosionDisplaySeconds = 4f;
    public SoupState Soup { get; private set; } = SoupState.Empty;
    public List<IngredientData> PotContents { get; } = new();
    public float TotalCookTime => CustomersArrived >= 1 && CustomersArrived <= tutorialCookSeconds.Length && Phase == CustomerPhase.AtCounter
        ? tutorialCookSeconds[CustomersArrived - 1]
        : PotContents.Count * cookSecondsPerIngredient * Upgrades.CookTimeMultiplier;
    public float SoupTimeLeft { get; private set; }
    public float CookTimeLeft => Soup == SoupState.Cooking ? SoupTimeLeft : 0f;
    float explosionEndsAt;
    public float ExplosionTimeLeft => Mathf.Max(0f, explosionEndsAt - Time.time);

    [Header("Customer")]
    public List<IngredientData> CurrentOrder { get; } = new();
    public int CurrentNpcId { get; private set; }
    public Sprite CurrentNpcSprite { get; private set; }
    public int CustomersArrived { get; private set; }
    readonly Dictionary<int, int> keyNpcVisits = new();
    public int CurrentNpcVisit { get; private set; }
    public CustomerPhase Phase { get; private set; }
    public bool HasAdvancedDialogue { get; private set; }
    public PigeonDeliveryStage DeliveryStage { get; private set; }
    public float PigeonFlightProgress { get; private set; }
    public bool LetterBackRevealed { get; private set; }
    int lastDialogueAdvanceFrame;
    public bool ForestUnlocked { get; private set; }
    public bool ForestDialoguePending { get; private set; }
    public bool BirdDeparturePending { get; private set; }
    public bool BirdDeparted { get; private set; }
    public bool ForestBirdSeen { get; private set; }
    public GoatStoryProgress GoatStory { get; private set; } = new();
    public bool CurrentCustomerIsConfrontation { get; private set; }
    public bool CurrentCustomerIsAfterGame { get; private set; }
    bool currentCustomerServed;
    public bool StoryInputLocked => GoatStory.IsModal;
    // Ordinary story visits can cross nightfall; only the final decision holds the clock.
    bool ProtectStoryDialogue => GoatStory.IsModal;
    public bool ShowPlaytestButtons { get; private set; }
    bool debugButtonsInitialized;
    public Vector3 GoatPosition { get; private set; }
    public int GoatPositionSeed { get; private set; }
    public int GoatForestSeed { get; private set; }
    public bool HasGoatPosition { get; private set; }
    public int GoatDeathDay { get; private set; } = -1;
    readonly Queue<DialogueLine> customerLines = new();
    public DialogueLine CurrentCustomerLine => customerLines.Count > 0 ? customerLines.Peek() : null;

    sealed class InterruptedCustomer
    {
        public int npcId, visit;
        public Sprite sprite;
        public CustomerPhase phase;
        public bool served;
        public IngredientData[] order;
        public DialogueLine[] lines;
    }
    InterruptedCustomer returningCustomer;

    void RememberInterruptedCustomer()
    {
        if (CurrentNpcId <= 0 || CurrentCustomerIsAfterGame || CurrentCustomerIsConfrontation || AuditorPresent ||
            (Phase == CustomerPhase.BetweenCustomers && customerLines.Count == 0)) return;
        returningCustomer = new InterruptedCustomer
        {
            npcId = CurrentNpcId, visit = CurrentNpcVisit, sprite = CurrentNpcSprite,
            phase = Phase, served = currentCustomerServed,
            order = CurrentOrder.ToArray(), lines = customerLines.ToArray()
        };
    }

    // Resume the same logical visit before any new arrival. Never charge for a served order twice.
    public bool TryResumeStoryCustomer()
    {
        if (DayOver || returningCustomer == null) return false;
        var saved = returningCustomer;
        returningCustomer = null;
        AuditorPresent = false;
        CurrentNpcId = saved.npcId;
        CurrentNpcVisit = saved.visit;
        CurrentNpcSprite = saved.sprite;
        currentCustomerServed = saved.served;
        CurrentCustomerIsConfrontation = CurrentCustomerIsAfterGame = false;
        CurrentOrder.Clear();
        CurrentOrder.AddRange(saved.order);
        BeginCustomerDialogue(saved.phase, saved.lines);
        return true;
    }

    public void CustomerArrives(int npcId, Sprite sprite, bool confrontation = false, bool afterGame = false)
    {
        AuditorPresent = false; // even the IRS can arrive as a normal stew customer
        CurrentCustomerIsConfrontation = confrontation;
        CurrentCustomerIsAfterGame = afterGame;
        currentCustomerServed = false;
        CustomersArrived++;
        CurrentNpcId = npcId;
        if (npcId > 0)
        {
            keyNpcVisits.TryGetValue(npcId, out int previous);
            CurrentNpcVisit = previous + 1;
            keyNpcVisits[npcId] = CurrentNpcVisit;
        }
        else CurrentNpcVisit = 0;
        CurrentNpcSprite = sprite;
    }

    public void MarkCustomerServed() => currentCustomerServed = true;

    public void CustomerDeparts() => GoatStory.CustomerLeft(CustomersArrived, currentCustomerServed);

    public void RememberGoatPosition(Vector3 position)
    {
        GoatPosition = position;
        GoatPositionSeed = ForestSeed;
        HasGoatPosition = true;
    }

    public void RecordGoatDamage(int remainingHealth, Vector3 position)
    {
        RememberGoatPosition(position);
        GoatStory.Damage(remainingHealth);
        if (GoatStory.Killed) GoatDeathDay = Day;
    }

    public void InitializeDebugButtons(bool initiallyVisible)
    {
        if (debugButtonsInitialized) return;
        ShowPlaytestButtons = initiallyVisible;
        debugButtonsInitialized = true;
    }

    public void PrepareGoatFarewellForPlaytest(IEnumerable<KeyVisit> visits, int farewellVisitNumber)
    {
        DiscardSoup();
        CurrentOrder.Clear();
        customerLines.Clear();
        returningCustomer = null;
        GoatStory = new GoatStoryProgress();
        HasGoatPosition = false;
        GoatDeathDay = -1;
        CurrentCustomerIsConfrontation = CurrentCustomerIsAfterGame = false;
        keyNpcVisits.Clear();
        foreach (var visit in visits)
        {
            if (visit == null || visit.visitNumber >= farewellVisitNumber || visit.npcId <= 0) continue;
            keyNpcVisits.TryGetValue(visit.npcId, out int count);
            keyNpcVisits[visit.npcId] = count + 1;
        }
        CustomersArrived = farewellVisitNumber - 1;
        ForestUnlocked = true;
        ForestDialoguePending = false;
        DeliveryStage = PigeonDeliveryStage.Complete;
        LetterBackRevealed = true;
        BirdDeparturePending = false;
        BirdDeparted = ForestBirdSeen = true;
        CleanMoney = DirtyMoney = LaunderCapacity = 0;
        Savings = System.Math.Max(Savings, RentDue * 3);
        TimeLeft = dayLength;
    }

    public void StartGoatDayForPlaytest()
    {
        if (!DayOver && GoatStory.Stage == GoatStoryStage.NextDay) StartNextDay();
    }

    public void SkipCustomerForPlaytest()
    {
        // Keep story unlocks attached to lines that the tester skips.
        while (CurrentCustomerLine != null) AdvanceCustomerDialogue();
        if (DeliveryStage == PigeonDeliveryStage.Flying || DeliveryStage == PigeonDeliveryStage.WaitingForLetter ||
            DeliveryStage == PigeonDeliveryStage.Reading)
        {
            DeliveryStage = PigeonDeliveryStage.Complete;
            LetterBackRevealed = true;
        }
        DiscardSoup();
    }

    public void BeginCustomerDialogue(CustomerPhase phase, IEnumerable<DialogueLine> lines)
    {
        Phase = phase;
        customerLines.Clear();
        foreach (var line in lines)
            if (!string.IsNullOrWhiteSpace(line?.text)) customerLines.Enqueue(line);
    }

    public void AdvanceCustomerDialogue()
    {
        if (customerLines.Count == 0) return;
        var line = customerLines.Dequeue();
        if (line.afterLine == AfterDialogueLine.PigeonDelivery && DeliveryStage == PigeonDeliveryStage.NotStarted)
            DeliveryStage = PigeonDeliveryStage.Flying;
        if (line.afterLine == AfterDialogueLine.RevealLetterBack && DeliveryStage == PigeonDeliveryStage.Reading)
            LetterBackRevealed = true;
        lastDialogueAdvanceFrame = Time.frameCount;
        if (line.afterLine == AfterDialogueLine.UnlockForest) ForestUnlocked = true;
        if (line.afterLine == AfterDialogueLine.BirdDeparture && !BirdDeparted)
            BirdDeparturePending = true;
        if (line.afterLine == AfterDialogueLine.ScheduleGoat) GoatStory.Schedule(Day);
        HasAdvancedDialogue = true;
    }

    public void CompleteBirdDeparture()
    {
        if (!BirdDeparturePending) return;
        BirdDeparturePending = false;
        BirdDeparted = true;
    }

    // Consumed only after the forest is ready and the curtain has opened. Kept across days and scenes.
    public bool TryTakeForestBirdFlyby()
    {
        if (!BirdDeparted || ForestBirdSeen || DayOver) return false;
        ForestBirdSeen = true;
        return true;
    }

    public void AdvancePigeonFlight(float progress)
    {
        if (DeliveryStage != PigeonDeliveryStage.Flying) return;
        PigeonFlightProgress = Mathf.Clamp01(PigeonFlightProgress + progress);
        if (PigeonFlightProgress >= 1f) DeliveryStage = PigeonDeliveryStage.WaitingForLetter;
    }

    public bool OpenDeliveredLetter()
    {
        if (DayOver || DeliveryStage != PigeonDeliveryStage.WaitingForLetter) return false;
        DeliveryStage = PigeonDeliveryStage.Reading;
        return true;
    }

    public bool FinishReadingLetter()
    {
        if (DayOver || DeliveryStage != PigeonDeliveryStage.Reading ||
            (CurrentCustomerLine != null && (!LetterBackRevealed || customerLines.Count != 1)) ||
            Time.frameCount == lastDialogueAdvanceFrame) return false;
        if (CurrentCustomerLine != null) AdvanceCustomerDialogue();
        DeliveryStage = PigeonDeliveryStage.Complete;
        return true;
    }

    [Header("Money")]
    [Tooltip("$ of dirty money you can launder per $1 of soup sold")]
    public float launderRatio = 15f;
    // Today's numbers (reset every morning). HUD shows them as Stew / Hunt / Max.
    public long CleanMoney { get; private set; }       // Stew: kitchen profit today
    public long DirtyMoney { get; private set; }       // Hunt: illegal money today
    public long TodayIncome => CleanMoney + DirtyMoney;
    public event System.Action MoneyEarned;
    public long LaunderCapacity { get; private set; }  // stew × launderRatio
    public long MaxToday => CleanMoney + LaunderCapacity;          // most you can make today and stay clean
    public bool AuditPassed => CleanMoney + DirtyMoney <= MaxToday; // i.e. Hunt <= stew × ratio
    // Piggy bank: running total across days. Rent comes out of this; negative = in the red.
    public long Savings { get; private set; }
    // Gross earnings for this run; rent and daily resets do not reduce it.
    public long TotalEarned { get; private set; }
    long OpeningBalance => Savings - TodayIncome;
    public long Score => Savings;
    public NightReport LastNight { get; private set; }
    const string HighScoreKey = "HighScore64";
    public long HighScore => long.TryParse(PlayerPrefs.GetString(HighScoreKey), NumberStyles.Integer,
        CultureInfo.InvariantCulture, out long saved) ? saved : PlayerPrefs.GetInt("HighScore", 0);

    [Header("Forest")]
    [Min(1), Tooltip("Hearts the player starts with. Each Extra Heart from the shop adds one, up to 5 in total.")]
    public int startingHearts = 2;
    public int MaxHearts => Mathf.Max(1, startingHearts + UpgradeLevel(UpgradeId.ExtraHeart));
    [Tooltip("0 = random each day. Set a number to test the same layout every time.")]
    public int debugSeed = 0;
    public int ForestSeed { get; private set; }
    public HashSet<int> KilledCreatures { get; } = new();
    public bool[] VisitedForestTiles { get; set; }   // centers of the minimap reveal circles

    // ---------- Shop upgrades (kept across days, lost on Restart) ----------
    [System.Serializable]
    public struct StartingUpgrade
    {
        public UpgradeId upgrade;
        [Min(0)] public int level;
    }
    [Header("Upgrades")]
    [Tooltip("Playtest: start the run with these upgrades already bought. Keep empty for release.")]
    public StartingUpgrade[] playtestStartingUpgrades = System.Array.Empty<StartingUpgrade>();
    readonly int[] upgradeLevels = new int[System.Enum.GetValues(typeof(UpgradeId)).Length];
    public int UpgradeLevel(UpgradeId id) => upgradeLevels[(int)id];

    public void GrantStaminaForPlaytest()
    {
        if (DayOver) return;
        upgradeLevels[(int)UpgradeId.Sprint] = Upgrades.MaxLevel(UpgradeId.Sprint);
        upgradeLevels[(int)UpgradeId.Stamina] = Upgrades.MaxLevel(UpgradeId.Stamina);
        ShowMessage("Sprint + max stamina granted. Hold Shift in the forest.", 4f);
    }

    // Night shop purchase. Paid from the piggy bank; doesn't count as today's income or as Total Earned.
    public bool BuyUpgrade(UpgradeId id, int price)
    {
        if (!Upgrades.CanOffer(id) || price < 0 || Savings < price) return false;
        Savings -= price;
        upgradeLevels[(int)id]++;
        return true;
    }

    enum BountyReminder { BeforeFirstPayout, Pending, Shown }
    BountyReminder forestBountyReminder;
    bool forestStewReminderShown;

    public bool TryTakeForestBountyReminder()
    {
        if (forestBountyReminder != BountyReminder.Pending) return false;
        forestBountyReminder = BountyReminder.Shown;
        return true;
    }

    public bool TryTakeForestStewReminder()
    {
        if (forestStewReminderShown || Soup != SoupState.Ready || SoupTimeLeft <= 0f || SoupTimeLeft > 15f)
            return false;
        forestStewReminderShown = true;
        return true;
    }

    void Awake()
    {
        if (I != null) { Destroy(gameObject); return; }   // the scene's spare copy; the running one carries over
        I = this;
        DontDestroyOnLoad(gameObject);
        TimeLeft = dayLength;
        Day = startDay;
        foreach (var start in playtestStartingUpgrades)
            for (int i = 0; i < start.level; i++) upgradeLevels[(int)start.upgrade] =
                Mathf.Min(upgradeLevels[(int)start.upgrade] + 1, Upgrades.MaxLevel(start.upgrade));
        ForestSeed = debugSeed != 0 ? debugSeed : Random.Range(1, int.MaxValue);
    }

    // Tutorial: the clock can't run past the current customer's cap (customer 1 = 25%, customer 2 = 50%).
    float MinTimeLeft
    {
        get
        {
            int i = Mathf.Max(CustomersArrived, 1) - 1;
            return i < tutorialClockCaps.Length ? dayLength * (1f - tutorialClockCaps[i]) : 0f;
        }
    }

    void Update()
    {
        var keys = Keyboard.current;
        if (keys != null && (keys.numpadPlusKey.wasPressedThisFrame ||
            (keys.equalsKey.wasPressedThisFrame && (keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed))))
            ShowPlaytestButtons = !ShowPlaytestButtons;
        if (BirdDeparturePending || StoryInputLocked) return;
        if (DayOver)
        {
            // The audit happens in the kitchen: if the day ended in the forest (or mid-door), go back.
            if (AuditInProgress && SceneManager.GetActiveScene().name != "Kitchen" && !CurtainTransition.IsPlaying)
                CurtainTransition.TransitionTo("Kitchen");
            return;
        }
        float elapsed = ProtectStoryDialogue ? Time.deltaTime : Mathf.Min(Time.deltaTime, TimeLeft);
        AdvanceSoupTimer(elapsed);                                           // soup keeps cooking while the clock is held
        if (ProtectStoryDialogue) return;
        TimeLeft -= Mathf.Min(elapsed, Mathf.Max(0f, TimeLeft - MinTimeLeft));
        if (TimeLeft <= 0f) EndDay();
    }

    // Jump the clock forward (e.g. passing out in the forest). The soup keeps cooking through the skipped time.
    public void SkipDayTime(float fraction)
    {
        if (DayOver || BirdDeparturePending || ProtectStoryDialogue) return;
        float skip = Mathf.Min(dayLength * fraction, Mathf.Max(0f, TimeLeft - MinTimeLeft));
        AdvanceSoupTimer(skip);
        TimeLeft -= skip;
        if (TimeLeft <= 0f) EndDay();
    }

    // ---------- Pot ----------
    void AdvanceSoupTimer(float elapsed)
    {
        if (Soup != SoupState.Cooking && Soup != SoupState.Ready) return;

        SoupTimeLeft -= elapsed;
        // Countdown tick for the last few seconds before the alarm (PlayLoopingSFX ignores repeat calls).
        if (Soup == SoupState.Cooking && SoupTimeLeft > 0f && SoupTimeLeft <= clockTickSeconds)
            AudioManager.Instance?.PlayLoopingSFX("clockTicking");
        // Carry the remainder of the frame into the next stage.
        if (Soup == SoupState.Cooking && SoupTimeLeft <= 0f)
        {
            Soup = SoupState.Ready;
            AudioManager.Instance?.StopLoopingSFX("clockTicking", fadeOut: false);
            AudioManager.Instance?.StopLoopingSFX("boiling");
            AudioManager.Instance?.PlayLoopingSFX("timerRinging");
            SoupTimeLeft += servingWindowSeconds * Difficulty.ServingWindow * Upgrades.ServingWindowMultiplier;
        }
        if (Soup == SoupState.Ready && SoupTimeLeft <= 0f)
        {
            Soup = SoupState.Ruined;
            AudioManager.Instance?.StopLoopingSFX("timerRinging");
            AudioManager.Instance?.PlaySFX("timerExplode");
            explosionEndsAt = Time.time + explosionDisplaySeconds + SoupTimeLeft;
        }
        SoupTimeLeft = Mathf.Max(0f, SoupTimeLeft);
    }

    public bool CanAddIngredient(IngredientData ing) =>
        (Soup == SoupState.Empty || Soup == SoupState.Filling) && (ingredientRefresh || !PotContents.Contains(ing));

    public bool AddIngredient(IngredientData ing)
    {
        if (!CanAddIngredient(ing)) return false;
        PotContents.Add(ing);
        Soup = SoupState.Filling;
        return true;
    }

    public void SkipCookingForPlaytest()
    {
        if (DayOver || BirdDeparturePending || StoryInputLocked || Phase != CustomerPhase.AtCounter ||
            CurrentCustomerLine != null || CurrentOrder.Count == 0) return;

        // Prepare the exact order, replacing any partial, incorrect, or overcooked stew.
        DiscardSoup();
        PotContents.AddRange(CurrentOrder);
        Soup = SoupState.Filling;
        StartCooking(); // preserve the tutorial's forest-unlock trigger and normal cooking setup
        AdvanceSoupTimer(SoupTimeLeft);
    }

    public bool StartCooking()
    {
        if (Soup != SoupState.Filling) return false;
        explosionEndsAt = 0f;
        SoupTimeLeft = TotalCookTime;
        AudioManager.Instance?.PlayLoopingSFX("boiling");
        Soup = SoupState.Cooking;
        if (CustomersArrived >= 3 && Phase == CustomerPhase.AtCounter && !ForestUnlocked)
            ForestDialoguePending = true;
        return true;
    }

    public List<IngredientData> TakeSoup()
    {
        if (Soup != SoupState.Ready) return null;
        var soup = new List<IngredientData>(PotContents);
        DiscardSoup();
        return soup;
    }

    public void DiscardSoup()
    {
        AudioManager.Instance?.StopLoopingSFX("clockTicking");
        AudioManager.Instance?.StopLoopingSFX("boiling");
        AudioManager.Instance?.StopLoopingSFX("timerRinging"); // covers serving, discarding and day end
        PotContents.Clear();
        SoupTimeLeft = 0f;
        Soup = SoupState.Empty;
    }

    // ---------- Money ----------
    public void SellSoup(int price)
    {
        if (DayOver || price <= 0) return;
        AudioManager.Instance?.PlaySFX("money");
        CleanMoney += price;
        Savings += price;
        TotalEarned += Mathf.Max(0, price);
        LaunderCapacity += (long)System.Math.Round(price * (double)launderRatio);
        if (price > 0) MoneyEarned?.Invoke();
    }

    public void AddDirtyMoney(int amount)
    {
        // Once the audit is decided, late projectile callbacks must not change its income totals.
        if (DayOver || amount <= 0) return;
        if (amount > 0) AudioManager.Instance?.PlaySFX("money");
        DirtyMoney += amount;
        Savings += amount;
        TotalEarned += Mathf.Max(0, amount);
        if (amount > 0) MoneyEarned?.Invoke();
        if (amount > 0 && forestBountyReminder == BountyReminder.BeforeFirstPayout)
            forestBountyReminder = BountyReminder.Pending;
    }

    public string Message { get; private set; } = "";
    public float MessageUntil { get; private set; }
    public Sprite MessageIcon { get; private set; }     // optional picture shown after the message
    public void ShowMessage(string text, float duration = 2f, Sprite icon = null)
    {
        Message = text;
        MessageIcon = icon;
        MessageUntil = Time.time + duration;
    }

    // ---------- Day / night ----------
    // Settlement of a passed audit, for the night screen.
    public class NightReport
    {
        public int day;
        public long stew, hunt;       // today's income (all of it was launderable)
        public long rent;
        public long savingsBefore, savingsAfter;
        public long Income => stew + hunt;
        public long Change => savingsAfter - savingsBefore;   // Income - rent
    }

    // 1) Timer hit 0: gameplay freezes and the IRS visits the kitchen (KitchenController runs the visit).
    public void EndDay()
    {
        if (DayOver || BirdDeparturePending || ProtectStoryDialogue) return;
        AuditOutcome = !AuditPassed ? LossReason.Jail :
            OpeningBalance < 0 && Savings - RentDue < 0 ? LossReason.Evicted : LossReason.None;
        Night = NightPhase.Audit;
        TimeLeft = 0f;
        RememberInterruptedCustomer();
        DiscardSoup();
        explosionEndsAt = 0f;
        CurrentOrder.Clear();
        customerLines.Clear();
        //TODO: (night sound / music sting)
        // Return from the forest for the audit. In the kitchen the inspector enters directly.
        if (SceneManager.GetActiveScene().name != "Kitchen" && !CurtainTransition.IsPlaying)
            CurtainTransition.TransitionTo("Kitchen");
    }

    // The IRS visitor uses the normal customer slot, but doesn't count as a story visit.
    public void AuditorArrives(int npcId, Sprite sprite)
    {
        if (!AuditInProgress) return; // NPC identity alone must never start an inspection
        AuditorPresent = true;
        CurrentNpcId = npcId;
        CurrentNpcVisit = 0; // audit dialogue has no numbered customer visit
        CurrentNpcSprite = sprite;
    }

    // 2) Called by KitchenController after the IRS finishes talking.
    public void FinishAudit()
    {
        if (!AuditInProgress) return;
        AuditorPresent = false;
        if (AuditOutcome == LossReason.Jail) { Lose(LossReason.Jail); return; }

        var r = new NightReport { day = Day, stew = CleanMoney, hunt = DirtyMoney, rent = RentDue, savingsBefore = OpeningBalance };
        Savings -= r.rent;
        r.savingsAfter = Savings;
        LastNight = r;
        if (Score > HighScore) PlayerPrefs.SetString(HighScoreKey, Score.ToString(CultureInfo.InvariantCulture));
        if (AuditOutcome == LossReason.Evicted) { Lose(LossReason.Evicted); return; }
        Night = NightPhase.Summary;   // NightScreen plays the black-screen animation
    }

    // 3) Called by NightScreen when its animation is done.
    public void FinishNightSummary()
    {
        if (Night != NightPhase.Summary) return;
        StartNextDay();
    }

    void Lose(LossReason reason)
    {
        Loss = reason;
        Night = NightPhase.Lost;      // HUD shows the loss screen with Restart
        //TODO: (loss sting: jail door / eviction)
    }

    // 4) New morning: reset everything per-day. Savings carry over.
    void StartNextDay()
    {
        Day++;
        GoatStory.StartDay(Day);
        CleanMoney = 0;
        DirtyMoney = 0;
        LaunderCapacity = 0;

        Night = NightPhase.None;
        TimeLeft = dayLength;
        DiscardSoup();
        explosionEndsAt = 0f;

        // NewCustomer resumes any interrupted story visit before advancing the schedule.
        CurrentOrder.Clear();
        customerLines.Clear();
        Phase = CustomerPhase.BetweenCustomers;
        CurrentNpcId = 0;
        CurrentNpcVisit = 0;
        CurrentCustomerIsConfrontation = CurrentCustomerIsAfterGame = false;

        // New forest.
        ForestSeed = debugSeed != 0 ? debugSeed : Random.Range(1, int.MaxValue);
        KilledCreatures.Clear();
        GoatForestSeed = GoatStory.SpecialForest ? ForestSeed : 0;
        VisitedForestTiles = null;

        CurtainTransition.TransitionTo("Kitchen", startClosed: true);  // curtain opens on the new morning
    }

    // Loss screen button: back to the title. This whole run (Systems, HUD, money, day) is thrown away;
    // pressing Play builds a fresh one from the Kitchen's Systems.
    // Stays alive until the title has loaded, because the kitchen still runs one more frame before it unloads.
    public void Restart()
    {
        if (leavingToTitle) return;
        leavingToTitle = true;
        Time.timeScale = 1f;
        SceneManager.sceneLoaded += OnTitleLoaded;
        SceneManager.LoadScene("Start");
    }

    bool leavingToTitle;

    void OnTitleLoaded(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= OnTitleLoaded;
        if (I == this) I = null;
        Destroy(gameObject);   // gone before the title's first frame is drawn
    }
}
