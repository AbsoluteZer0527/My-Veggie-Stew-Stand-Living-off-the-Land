using System;
using System.Linq;
using System.Reflection;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Runs against the real scene, dialogue asset, prefab prices, and GameManager state.
// Batch: Unity -batchmode -nographics -projectPath <project> -executeMethod GameBalanceChecks.Run -quit
public static class GameBalanceChecks
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    static int checks;

    [MenuItem("Tools/Checks/Story progression and game balance")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode before running these checks.");
        var oldManager = GameManager.I;
        var curtainField = typeof(CurtainTransition).GetField("active", BindingFlags.Static | BindingFlags.NonPublic);
        var oldCurtain = curtainField.GetValue(null);
        var randomState = UnityEngine.Random.state;
        var preview = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Kitchen.unity");
        GameObject fixture = null;
        checks = 0;
        try
        {
            var kitchen = preview.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<KitchenController>(true)).Single();
            var dialogue = kitchen.GetComponent<KitchenDialogue>();
            var visits = Field<KeyVisit[]>(kitchen, "keyVisits").OrderBy(v => v.visitNumber).ToArray();
            var systems = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Systems.prefab");
            var config = systems.GetComponent<GameManager>();

            GameManager Fresh()
            {
                if (fixture) Object.DestroyImmediate(fixture);
                fixture = new GameObject("Game balance check fixture") { hideFlags = HideFlags.HideAndDontSave };
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(fixture, preview);
                fixture.SetActive(false); // No Awake, scene loading, audio, or persistent saves.
                var gm = fixture.AddComponent<GameManager>();
                SetManager(gm);
                // Suppress curtain transitions while exercising the real night/morning state methods.
                curtainField.SetValue(null, fixture.AddComponent<CurtainTransition>());
                return gm;
            }

            Check("unfinished key visits return first, with the same order and unread line, across multiple nights", () =>
            {
                var gm = Fresh();
                gm.CustomerArrives(2, null);
                gm.CurrentOrder.Add(kitchen.ingredients[0]);
                var unread = new DialogueLine { text = "Still talking." };
                gm.BeginCustomerDialogue(CustomerPhase.AtCounter, new[]
                {
                    new DialogueLine { text = "Unlock.", afterLine = AfterDialogueLine.UnlockForest }, unread
                });
                gm.AdvanceCustomerDialogue();
                for (int night = 0; night < 3; night++)
                {
                    Morning(gm);
                    Expect(gm.TryResumeStoryCustomer(), "Lost interrupted key visit.");
                    Expect(gm.CurrentNpcId == 2 && gm.CurrentNpcVisit == 1 && gm.CustomersArrived == 1,
                        "Returning customers must not consume another scheduled or character visit.");
                    Expect(gm.CurrentCustomerLine == unread && gm.ForestUnlocked, "Read dialogue must not replay.");
                    Expect(gm.CurrentOrder.SequenceEqual(new[] { kitchen.ingredients[0] }), "The order changed overnight.");
                    Expect(!gm.TryResumeStoryCustomer(), "The return must only be consumed once.");
                }
            });

            Check("paid final NPC returns for farewell only, then schedules the goat for the following day", () =>
            {
                var gm = Fresh();
                for (int i = 0; i < dialogue.GoatFarewellVisit; i++) gm.CustomerArrives(1, null);
                gm.SellSoup(11);
                gm.MarkCustomerServed();
                dialogue.BeginFarewell();
                gm.AdvanceCustomerDialogue();
                var unread = gm.CurrentCustomerLine;
                Morning(gm);
                Expect(gm.GoatStory.Stage == GoatStoryStage.NotStarted, "Unread farewell must not schedule early.");
                Expect(gm.TryResumeStoryCustomer() && gm.Phase == CustomerPhase.Farewell && gm.CurrentCustomerLine == unread,
                    "The farewell was replaced or restarted.");
                Expect(gm.CurrentOrder.Count == 0 && gm.CleanMoney == 0 && gm.Savings == 11, "A served visit must not charge again.");
                dialogue.SkipVisitForPlaytest();
                Expect(gm.GoatStory.Stage == GoatStoryStage.NextDay && gm.GoatStory.EncounterDay == gm.Day + 1,
                    "Finishing the returned farewell must schedule the goat.");
                Expect(gm.Savings == 11, "Skipping farewell duplicated the payout.");
                Morning(gm);
                Expect(gm.GoatStory.SpecialForest && !gm.TryResumeStoryCustomer(), "Goat day or completed-visit cleanup failed.");
            });

            Check("unserved final NPC can cross nightfall without advancing her visit", () =>
            {
                var gm = Fresh();
                for (int i = 0; i < dialogue.GoatFarewellVisit; i++) gm.CustomerArrives(1, null);
                gm.CurrentOrder.Add(kitchen.ingredients[0]);
                dialogue.BeginGreeting();
                Morning(gm);
                Expect(gm.TryResumeStoryCustomer() && gm.CurrentNpcVisit == dialogue.GoatFarewellVisit,
                    "The last visit still blocks nightfall or advances the story.");
                Expect(gm.GoatStory.Stage == GoatStoryStage.NotStarted && gm.CurrentOrder.Count == 1,
                    "An unfinished order must not trigger the goat.");
            });

            Check("random and after-game customers do not return; unfinished personal dialogue does", () =>
            {
                foreach (bool afterGame in new[] { false, true })
                {
                    var gm = Fresh();
                    gm.CustomerArrives(afterGame ? 2 : 0, null, afterGame: afterGame);
                    gm.BeginCustomerDialogue(CustomerPhase.AtCounter, new[] { new DialogueLine { text = "Hello." } });
                    Morning(gm);
                    Expect(!gm.TryResumeStoryCustomer(), "A non-story customer was queued for tomorrow.");
                }
                var story = Fresh();
                story.CustomerArrives(1, null);
                var thought = new DialogueLine { text = "A thought.", playerSpeaks = true };
                story.BeginCustomerDialogue(CustomerPhase.BetweenCustomers, new[] { thought });
                Morning(story);
                Expect(story.TryResumeStoryCustomer() && story.Phase == CustomerPhase.BetweenCustomers &&
                    story.CurrentCustomerLine == thought, "Personal story dialogue disappeared overnight.");
                story.AdvanceCustomerDialogue();
                Morning(story);
                Expect(!story.TryResumeStoryCustomer(), "Completed personal dialogue repeated.");
            });

            Check("skipping the entire authored schedule runs the pigeon, bird and goat events", () =>
            {
                var gm = Fresh();
                int finalVisit = visits.Last().visitNumber;
                int goatVisit = visits.Where(v => v.npcId == 1).ElementAt(dialogue.GoatFarewellVisit - 1).visitNumber;
                for (int number = 1; number <= finalVisit; number++)
                {
                    var visit = visits.FirstOrDefault(v => v.visitNumber == number);
                    gm.CustomerArrives(visit?.npcId ?? 0, null);
                    dialogue.BeginGreeting();
                    dialogue.SkipVisitForPlaytest();
                    if (gm.BirdDeparturePending)
                    {
                        gm.CompleteBirdDeparture();
                        gm.CustomerDeparts();
                        dialogue.BeginPersonalDialogue();
                        gm.SkipCustomerForPlaytest();
                    }
                    Expect(gm.Phase == CustomerPhase.BetweenCustomers && gm.CurrentCustomerLine == null,
                        $"Skip stopped in the wrong phase at customer {number}.");
                    Expect(gm.GoatStory.Stage == (number >= goatVisit ? GoatStoryStage.NextDay : GoatStoryStage.NotStarted),
                        $"Goat scheduled at the wrong visit: {number}.");
                    if (number == goatVisit)
                        Expect(gm.CurrentNpcVisit == dialogue.GoatFarewellVisit, "Goat farewell ordinal does not match the schedule.");
                }
                Expect(gm.BirdDeparted && gm.DeliveryStage == PigeonDeliveryStage.Complete, "Skipping lost earlier story events.");
                Morning(gm);
                Expect(gm.GoatStory.SpecialForest, "Skipping the NPC dialogues prevented the goat from appearing tomorrow.");
                var roster = AssetDatabase.LoadAssetAtPath<ForestRoster>("Assets/Data/Creatures/ForestRoster.asset");
                Expect(roster && roster.StoryGoat && roster.StoryGoat.behaviorPrefab, "The goat spawn asset is missing.");
            });

            Check("the authored schedule is valid and personal lines follow their NPC visits", () =>
            {
                var npcs = Field<KeyNpc[]>(kitchen, "keyNpcs");
                Expect(visits.All(v => v.visitNumber > 0 && npcs.Any(npc => npc.npcId == v.npcId)),
                    "A scheduled visit has an invalid number or missing NPC.");
                Expect(visits.Select(v => v.visitNumber).Distinct().Count() == visits.Length,
                    "Two key NPCs are scheduled for the same customer slot.");
                var lines = Field<KitchenDialogueData>(dialogue, "dialogueFile");
                var sheepVisits = visits.Where(v => v.npcId == 1).ToArray();
                Expect(lines.betweenCustomers[2].MatchesVisit(sheepVisits[3].visitNumber, 1, 4) &&
                    lines.betweenCustomers[3].MatchesVisit(sheepVisits[4].visitNumber, 1, 5), "Personal dialogue timing drifted.");
                var gm = Fresh();
                gm.PrepareGoatFarewellForPlaytest(visits, sheepVisits[4].visitNumber);
                gm.CustomerArrives(1, null);
                Expect(gm.CustomersArrived == sheepVisits[4].visitNumber && gm.CurrentNpcVisit == dialogue.GoatFarewellVisit,
                    "Goat playtest shortcut still uses the old schedule.");
            });

            Check("rent rises faster after day five, with matching prefab defaults and a day-ten cap", () =>
            {
                var gm = Fresh();
                Expect(gm.rentPerDay == config.rentPerDay && gm.rentIncreasePerLevel == config.rentIncreasePerLevel &&
                    gm.lateRentIncreasePerLevel == config.lateRentIncreasePerLevel, "Rent defaults and prefab differ.");
                int[] expected = { 80, 100, 120, 140, 160, 210, 260, 310, 360, 410, 410 };
                for (int i = 0; i < expected.Length; i++)
                {
                    SetProperty(gm, "Day", i + 1);
                    Expect(gm.RentDue == expected[i], $"Unexpected rent on day {i + 1}.");
                }
                Expect(kitchen.baseSoupPrice == 10 && kitchen.minTipPerIngredient == 0 && kitchen.maxTipPerIngredient == 1,
                    "Scene stew pricing does not match the balance change.");
                for (int count = 2; count <= 12; count++)
                    for (int roll = 0; roll < 50; roll++)
                    {
                        int price = (int)typeof(KitchenController).GetMethod("RollSoupPrice", PrivateInstance).Invoke(kitchen, new object[] { count });
                        Expect(price >= 5 * count && price <= 6 * count, "Soup payout exceeds the reduced tip range.");
                    }
            });

            Check("all shop purchase levels cost three times their old price, in both prefab and fallback stock", () =>
            {
                var stock = Field<NightShop.Item[]>(systems.GetComponentInChildren<NightShop>(true), "items");
                var defaults = (NightShop.Item[])typeof(NightShop).GetMethod("DefaultItems", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
                int[] oldBase = { 75, 50, 30, 60, 40, 60, 40, 40, 70 };
                int[] oldIncrease = { 25, 25, 10, 30, 20, 0, 15, 15, 30 };
                foreach (var items in new[] { stock, defaults })
                    for (int i = 0; i < oldBase.Length; i++)
                    {
                        var item = items.Single(it => (int)it.upgrade == i + 1);
                        for (int level = 0; level < Upgrades.MaxLevel(item.upgrade); level++)
                            Expect(item.PriceAt(level) == 3 * (oldBase[i] + oldIncrease[i] * level), "Shop price was not tripled.");
                    }
            });
            GameplayMechanicsScenarios.Run(Fresh, kitchen.ingredients[0], kitchen.ingredients[1], Check);
            Debug.Log($"GAME BALANCE CHECKS: passed all {checks} scenarios.");
        }
        finally
        {
            if (fixture) Object.DestroyImmediate(fixture);
            SetManager(oldManager);
            curtainField.SetValue(null, oldCurtain);
            UnityEngine.Random.state = randomState;
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    static void Morning(GameManager gm)
    {
        gm.EndDay();
        Expect(gm.AuditInProgress, "An ordinary story visit must allow nightfall.");
        gm.AuditorArrives(99, null);
        gm.BeginCustomerDialogue(CustomerPhase.AtCounter, new[] { new DialogueLine { text = "Audit." } });
        // Bypass settlement UI/PlayerPrefs only; use the real new-day reset below.
        SetProperty(gm, "Night", NightPhase.Summary);
        gm.FinishNightSummary();
    }

    static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, PrivateInstance).GetValue(target);
    static void SetProperty(GameManager gm, string name, object value) => typeof(GameManager).GetProperty(name).SetValue(gm, value);
    static void SetManager(GameManager gm) => typeof(GameManager).GetProperty("I").SetValue(null, gm);
    static void Expect(bool condition, string failure) { if (!condition) throw new Exception(failure); }
    static void Check(string name, Action run) { run(); checks++; Debug.Log("PASS: " + name); }
}
#endif

// Shared by the Unity editor checks and the headless runner. Exercise production gameplay methods.
public static class GameplayMechanicsScenarios
{
    public static void Run(Func<GameManager> fresh, IngredientData first, IngredientData second,
        Action<string, Action> check)
    {
        check("cooking carries elapsed time across stages and serves each pot only once", () =>
        {
            var gm = fresh();
            gm.tutorialCookSeconds = Array.Empty<float>();
            Expect(!gm.StartCooking() && gm.TakeSoup() == null, "An empty pot can be cooked or served.");
            Expect(gm.AddIngredient(first) && gm.AddIngredient(first) && gm.AddIngredient(second), "Duplicates should be allowed.");
            Expect(gm.StartCooking() && Near(gm.SoupTimeLeft, 15f), "Cook time does not count duplicate ingredients.");
            Expect(!gm.StartCooking() && !gm.AddIngredient(second), "Cooking can be restarted or ingredients added mid-cook.");
            AdvanceSoup(gm, 14f);
            Expect(gm.Soup == SoupState.Cooking && Near(gm.SoupTimeLeft, 1f), "Stew became ready early.");
            AdvanceSoup(gm, 3f);
            Expect(gm.Soup == SoupState.Ready && Near(gm.SoupTimeLeft, 13f), "Elapsed time was lost at the cooking boundary.");
            var served = gm.TakeSoup();
            Expect(served.SequenceEqual(new[] { first, first, second }), "Serving changed the recipe quantities.");
            Expect(gm.TakeSoup() == null && gm.PotContents.Count == 0 && gm.Soup == SoupState.Empty, "The same pot can be served twice.");
            gm.ingredientRefresh = false;
            Expect(gm.AddIngredient(first) && !gm.AddIngredient(first), "Non-refresh ingredients can be duplicated.");
            gm.DiscardSoup();
            Expect(gm.AddIngredient(first), "Discarding did not release the ingredient.");
        });

        check("late stew burns on time; fainting and nightfall cannot preserve an old pot", () =>
        {
            var gm = fresh();
            Set(gm, "Day", 10);
            Set(gm, "TimeLeft", 300f);
            gm.tutorialCookSeconds = Array.Empty<float>();
            gm.tutorialClockCaps = Array.Empty<float>();
            gm.AddIngredient(first);
            gm.AddIngredient(second);
            gm.StartCooking();
            AdvanceSoup(gm, 10f);
            Expect(gm.Soup == SoupState.Ready && Near(gm.SoupTimeLeft, 5f), "Day-ten serving window is wrong.");
            AdvanceSoup(gm, 5.1f);
            Expect(gm.Soup == SoupState.Ruined && gm.TakeSoup() == null, "Burnt stew can be served.");
            gm.DiscardSoup();
            gm.AddIngredient(first);
            gm.StartCooking();
            gm.SkipDayTime(0.25f);
            Expect(Near(gm.TimeLeft, 225f) && gm.Soup == SoupState.Ruined, "Fainting did not advance both clocks.");
            gm.EndDay();
            Expect(gm.Soup == SoupState.Empty && gm.PotContents.Count == 0, "Yesterday's stew survived nightfall.");
        });

        check("tutorial clock protection and long forest-exploration cook are retained", () =>
        {
            var gm = fresh();
            Set(gm, "TimeLeft", gm.dayLength);
            gm.CustomerArrives(1, null);
            gm.AddIngredient(first);
            gm.AddIngredient(second);
            gm.StartCooking();
            Expect(Near(gm.SoupTimeLeft, 5f), "First tutorial cook changed.");
            gm.SkipDayTime(1f);
            Expect(Near(gm.TimeLeft, 225f) && !gm.DayOver, "The first tutorial lost clock protection.");
            gm.CustomerArrives(2, null);
            gm.SkipDayTime(1f);
            Expect(Near(gm.TimeLeft, 150f), "The second tutorial clock cap is wrong.");
            gm.CustomerArrives(0, null);
            gm.DiscardSoup();
            gm.AddIngredient(first);
            gm.StartCooking();
            Expect(Near(gm.SoupTimeLeft, 60f) && gm.ForestDialoguePending, "The exploration cook no longer unlocks the forest.");
            gm.SkipDayTime(1f);
            Expect(gm.AuditInProgress, "The tutorial cap continued after customer two.");
        });

        check("audit equality passes, late income is ignored, and rent is settled only once", () =>
        {
            var gm = fresh();
            gm.launderRatio = 2f;
            int payouts = 0;
            gm.MoneyEarned += () => payouts++;
            gm.SellSoup(10);
            gm.AddDirtyMoney(20);
            gm.SellSoup(-1);
            gm.AddDirtyMoney(-1);
            gm.SellSoup(0);
            gm.AddDirtyMoney(0);
            Expect(gm.AuditPassed && gm.LaunderCapacity == 20 && gm.Savings == 30 && payouts == 2, "Income or audit-limit arithmetic is wrong.");
            gm.EndDay();
            gm.AddDirtyMoney(1000);
            gm.SellSoup(1000);
            Expect(gm.AuditOutcome == LossReason.None && gm.Savings == 30 && gm.TotalEarned == 30 && payouts == 2,
                "A late projectile or serving callback changed the frozen audit.");
            gm.FinishAudit();
            Expect(gm.Night == NightPhase.Summary && gm.Savings == -50 && gm.LastNight.Change == -50,
                "The first rent shortfall should receive a grace day.");
            gm.FinishAudit();
            Expect(gm.Savings == -50, "Rent was charged twice.");
            gm.FinishNightSummary();
            Expect(gm.Day == 2 && gm.Savings == -50 && gm.CleanMoney == 0 && gm.DirtyMoney == 0 &&
                gm.LaunderCapacity == 0 && gm.TotalEarned == 30, "Morning lost savings or retained yesterday's audit allowance.");
        });

        check("one coin over the audit allowance causes jail", () =>
        {
            var gm = fresh();
            gm.launderRatio = 2f;
            gm.SellSoup(10);
            gm.AddDirtyMoney(21);
            gm.EndDay();
            Expect(gm.AuditOutcome == LossReason.Jail, "An over-limit hunt passed the audit.");
            gm.FinishAudit();
            Expect(gm.Loss == LossReason.Jail && gm.Night == NightPhase.Lost, "The failed audit did not end the run.");
        });

        check("rent grace allows recovery but two consecutive unpaid nights cause eviction", () =>
        {
            var gm = fresh();
            gm.EndDay();
            gm.FinishAudit();
            gm.FinishNightSummary();
            Expect(gm.Savings == -80 && gm.Day == 2, "First-night grace failed.");
            gm.EndDay();
            gm.FinishAudit();
            Expect(gm.Loss == LossReason.Evicted && gm.Savings == -180, "A second unpaid night did not evict the player.");

            gm = fresh();
            gm.EndDay();
            gm.FinishAudit();
            gm.FinishNightSummary();
            gm.SellSoup(180);
            gm.EndDay();
            gm.FinishAudit();
            Expect(gm.Night == NightPhase.Summary && gm.Savings == 0, "Repaying debt exactly should avoid eviction.");
            gm.FinishNightSummary();
            gm.EndDay();
            Expect(gm.AuditOutcome == LossReason.None, "Recovered debt incorrectly consumed the next grace day.");
        });

        check("upgrades enforce affordability, prerequisites and caps without changing earned income", () =>
        {
            var gm = fresh();
            Expect(!gm.BuyUpgrade(UpgradeId.Sprint, 180), "An unaffordable purchase succeeded.");
            gm.SellSoup(10000);
            Expect(!gm.BuyUpgrade(UpgradeId.Stamina, 120) && !gm.BuyUpgrade(UpgradeId.SprintSpeed, 120),
                "Sprint improvements can be bought without boots.");
            Expect(!gm.BuyUpgrade(UpgradeId.Sprint, -1) && gm.BuyUpgrade(UpgradeId.Sprint, 180), "Boots purchase failed.");
            Expect(gm.Savings == 9820 && gm.CleanMoney == 10000 && gm.TotalEarned == 10000,
                "Spending was counted as income or charged the wrong amount.");
            foreach (UpgradeId id in Enum.GetValues(typeof(UpgradeId)))
            {
                int cap = Upgrades.MaxLevel(id);
                while (gm.UpgradeLevel(id) < cap) Expect(gm.BuyUpgrade(id, 0), "A valid upgrade level was rejected.");
                Expect(!gm.BuyUpgrade(id, 0) && gm.UpgradeLevel(id) == cap, "An upgrade exceeded its cap.");
            }
            Expect(gm.MaxHearts == 5 && Near(Upgrades.ReloadMultiplier, 0.5f) && Near(Upgrades.CookTimeMultiplier, 0.5f) &&
                Near(Upgrades.ServingWindowMultiplier, 3f) && Near(Upgrades.StewValueMultiplier, 2f) &&
                Near(Upgrades.StaminaMultiplier, 2f) && Near(Upgrades.SprintSpeedMultiplier, 2f), "Max-level effects are wrong.");
        });

        check("stamina playtest grant is free, repeatable and cannot exceed upgrade caps", () =>
        {
            var gm = fresh();
            gm.GrantStaminaForPlaytest();
            gm.GrantStaminaForPlaytest();
            Expect(gm.UpgradeLevel(UpgradeId.Sprint) == 1 && gm.UpgradeLevel(UpgradeId.Stamina) == 4 &&
                gm.Savings == 0 && gm.TotalEarned == 0, "The stamina shortcut charges money or overfills upgrade levels.");
            gm = fresh();
            gm.EndDay();
            gm.GrantStaminaForPlaytest();
            Expect(!Upgrades.Has(UpgradeId.Sprint), "The stamina shortcut is active during the audit.");
        });
    }

    static bool Near(float a, float b) => Math.Abs(a - b) < 0.001f;
    static void Expect(bool condition, string failure) { if (!condition) throw new Exception(failure); }
    static void Set(GameManager gm, string name, object value) => typeof(GameManager).GetProperty(name).SetValue(gm, value);
    static void AdvanceSoup(GameManager gm, float seconds) => typeof(GameManager)
        .GetMethod("AdvanceSoupTimer", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(gm, new object[] { seconds });
}
