using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

// Reads the authored schedule and dialogue events, then exercises production dialogue/state methods.
// Scene animation, ingredient collection and letter UI are outside this headless test.
static class NpcOrderChecks
{
    public static void Run(string workspace, Func<GameManager> fresh, Action<string, Action> check)
    {
        string scene = File.ReadAllText(Path.Combine(workspace, "Assets/Scenes/Kitchen.unity"));
        var schedule = Regex.Matches(scene, @"- visitNumber: (\d+)\r?\n    npcId: (\d+)")
            .Select(m => new KeyVisit { visitNumber = int.Parse(m.Groups[1].Value), npcId = int.Parse(m.Groups[2].Value) })
            .OrderBy(v => v.visitNumber).ToArray();
        var data = LoadDialogue(Path.Combine(workspace, "Assets/Data/KitchenDialogue.asset"));
        var dialogue = new KitchenDialogue();
        typeof(KitchenDialogue).GetField("dialogueFile", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(dialogue, data);
        var sheepVisits = schedule.Where(v => v.npcId == 1).ToArray();
        int goatVisit = sheepVisits[dialogue.GoatFarewellVisit - 1].visitNumber;
        int lastVisit = schedule.Last().visitNumber;

        check("current NPC schedule has no collisions and retains every authored character visit", () =>
        {
            Expect(schedule.All(v => v.visitNumber > 0) && schedule.Select(v => v.visitNumber).Distinct().Count() == schedule.Length,
                "Two story NPCs share a slot, or a slot is not positive.");
            var roster = Regex.Matches(scene, @"  - displayName: [^\r\n]+\r?\n    npcId: (\d+)")
                .Select(m => int.Parse(m.Groups[1].Value)).ToHashSet();
            foreach (var npc in schedule.GroupBy(v => v.npcId))
            {
                Expect(roster.Contains(npc.Key), $"NPC {npc.Key} is missing from the kitchen roster.");
                Expect(data.customerEndings.Count(c => c.npcId == npc.Key) == npc.Count(), $"NPC {npc.Key} has missing or repeated farewell visits.");
                int greetings = data.keyGreetings.Count(c => c.npcId == npc.Key);
                Expect(greetings == npc.Count() + (npc.Key == 1 ? 1 : 0), $"NPC {npc.Key} has missing greetings (NPC1 also needs the confrontation).");
            }
            Expect(schedule[0].visitNumber == 1 && schedule[1].visitNumber == 2 && schedule.All(v => v.visitNumber != 3),
                "The tutorial's opening two visits and third random customer changed.");
            Expect(data.betweenCustomers[2].afterNpcId == 1 && data.betweenCustomers[2].afterNpcVisit == 4 &&
                data.betweenCustomers[3].afterNpcId == 1 && data.betweenCustomers[3].afterNpcVisit == dialogue.GoatFarewellVisit,
                "Late personal dialogue still depends on stale customer numbers.");
        });

        foreach (bool skip in new[] { false, true })
            check($"all {lastVisit} arrivals with {(skip ? "playtest skipping" : "normal dialogue and overnight returns")} retain tutorial, bird and goat events", () =>
            {
                var gm = fresh();
                var playedPersonal = new List<int>();
                for (int number = 1; number <= lastVisit; number++)
                {
                    int npcId = schedule.FirstOrDefault(v => v.visitNumber == number)?.npcId ?? 0;
                    gm.CustomerArrives(npcId, null);
                    dialogue.BeginGreeting();
                    if (!skip && npcId > 0) ReturnTomorrow(gm);
                    if (skip) dialogue.SkipVisitForPlaytest();
                    else
                    {
                        ReadAll(gm);
                        // Model the third customer's cooking-triggered forest tutorial.
                        if (number == 3)
                        {
                            gm.AddIngredient(new IngredientData());
                            gm.StartCooking();
                            Expect(gm.ForestDialoguePending, "The third cook did not request the forest tutorial.");
                            dialogue.BeginForestUnlockDialogue();
                            ReadAll(gm);
                            Expect(gm.ForestUnlocked, "The forest tutorial did not unlock travel.");
                        }
                        gm.SellSoup(11);
                        gm.MarkCustomerServed();
                        dialogue.BeginFarewell();
                        if (npcId > 0) ReturnTomorrow(gm);
                        ReadAll(gm);
                    }
                    if (gm.BirdDeparturePending) gm.CompleteBirdDeparture();
                    gm.CustomerDeparts();
                    if (!skip || gm.Phase != CustomerPhase.BetweenCustomers)
                    {
                        dialogue.BeginPersonalDialogue();
                        if (gm.CurrentCustomerLine != null)
                        {
                            playedPersonal.Add(number);
                            if (npcId > 0 && number > 2) ReturnTomorrow(gm);
                        }
                        if (skip) gm.SkipCustomerForPlaytest();
                        else ReadAll(gm);
                    }
                    Expect(gm.CustomersArrived == number && gm.CurrentCustomerLine == null && gm.Phase == CustomerPhase.BetweenCustomers,
                        $"Arrival {number} was duplicated or did not finish.");
                    var expectedStage = number >= goatVisit ? GoatStoryStage.NextDay : GoatStoryStage.NotStarted;
                    // Nightfall during the final personal thought starts the already-scheduled encounter.
                    Expect(gm.GoatStory.Stage == expectedStage || (!skip && number >= goatVisit && gm.GoatStory.SpecialForest),
                        $"The goat event triggered at the wrong customer: {number}.");
                }
                Expect(gm.BirdDeparted && gm.DeliveryStage == PigeonDeliveryStage.Complete, "Reordering lost the bird or pigeon event.");
                if (!skip) Expect(playedPersonal.SequenceEqual(new[] { 1, 2, sheepVisits[3].visitNumber, goatVisit }),
                    "Personal dialogue played after the wrong customers.");
                Morning(gm);
                Expect(gm.GoatStory.SpecialForest && !gm.TryResumeStoryCustomer(), "The next-day goat was lost or a completed visit repeated.");
            });

        check("NPC-linked personal dialogue follows later reorderings and excludes after-game customers", () =>
        {
            var gm = fresh();
            // Place NPC1's fourth visit at an unrelated global slot.
            for (int i = 0; i < 9; i++) gm.CustomerArrives(0, null);
            for (int i = 0; i < 4; i++) gm.CustomerArrives(1, null);
            dialogue.BeginPersonalDialogue();
            Expect(gm.CurrentCustomerLine?.text == data.betweenCustomers[2].playerLines[0].text,
                "Moving NPC1 changed her fourth-visit personal lines.");
            gm.CustomerArrives(2, null);
            dialogue.BeginPersonalDialogue();
            Expect(gm.CurrentCustomerLine == null, "Another NPC received her personal lines.");
            gm.CustomerArrives(1, null, afterGame: true);
            dialogue.BeginPersonalDialogue();
            Expect(gm.CurrentCustomerLine == null, "After-game customers replay story thoughts.");
        });

        check("goat playtest shortcut follows the new farewell slot", () =>
        {
            var gm = fresh();
            gm.PrepareGoatFarewellForPlaytest(schedule, goatVisit);
            gm.CustomerArrives(1, null);
            Expect(gm.CustomersArrived == goatVisit && gm.CurrentNpcVisit == dialogue.GoatFarewellVisit, "The shortcut uses an old customer number.");
            dialogue.BeginGreeting();
            dialogue.SkipVisitForPlaytest();
            Expect(gm.GoatStory.Stage == GoatStoryStage.NextDay, "The shortcut did not schedule the goat.");
            gm.StartGoatDayForPlaytest();
            Expect(gm.GoatStory.SpecialForest, "The shortcut did not start the goat encounter.");
        });
        Console.WriteLine($"NPC order: {schedule.Length} key visits through customer {lastVisit}; personal thoughts follow NPC1 at {sheepVisits[3].visitNumber}/{goatVisit}; goat follows customer {goatVisit} next day.");
    }

    static void ReadAll(GameManager gm)
    {
        while (gm.CurrentCustomerLine != null)
        {
            Time.frameCount++;
            gm.AdvanceCustomerDialogue();
            if (gm.DeliveryStage == PigeonDeliveryStage.Flying)
            {
                gm.AdvancePigeonFlight(1f);
                Expect(gm.OpenDeliveredLetter(), "Delivered letter could not be opened.");
            }
        }
        if (gm.DeliveryStage == PigeonDeliveryStage.Reading)
        {
            Time.frameCount++;
            Expect(gm.FinishReadingLetter(), "Tutorial letter could not be completed.");
        }
    }

    static void ReturnTomorrow(GameManager gm)
    {
        int number = gm.CustomersArrived, npc = gm.CurrentNpcId, visit = gm.CurrentNpcVisit;
        var line = gm.CurrentCustomerLine;
        var phase = gm.Phase;
        long earned = gm.TotalEarned;
        Morning(gm);
        Expect(gm.TryResumeStoryCustomer() && gm.CustomersArrived == number && gm.CurrentNpcId == npc &&
            gm.CurrentNpcVisit == visit && gm.CurrentCustomerLine == line && gm.Phase == phase && gm.TotalEarned == earned,
            "Nightfall changed a story visit, unread dialogue or payout.");
    }

    static void Morning(GameManager gm)
    {
        gm.EndDay();
        Expect(gm.AuditInProgress, "Story visit incorrectly blocked nightfall.");
        gm.AuditorArrives(99, null);
        // Settlement is covered separately. Avoid losing a simulated run that intentionally takes dozens of nights.
        typeof(GameManager).GetProperty("Night").SetValue(gm, NightPhase.Summary);
        gm.FinishNightSummary();
    }

    static KitchenDialogueData LoadDialogue(string path)
    {
        var data = new KitchenDialogueData();
        var greetings = new List<CustomerConversation>();
        var endings = new List<CustomerConversation>();
        var personal = new List<BetweenCustomerDialogue>();
        var forest = new List<DialogueLine>();
        string section = "";
        CustomerConversation conversation = null;
        BetweenCustomerDialogue between = null;
        DialogueLine line = null;
        PersonalDialogueLine thought = null;
        foreach (string row in File.ReadLines(path))
        {
            if (Regex.IsMatch(row, @"^  \w+:"))
            {
                section = row.Trim().Split(':')[0];
                conversation = null;
                between = null;
            }
            var npc = Regex.Match(row, @"^  - npcId: (\d+)");
            if (npc.Success && (section == "keyGreetings" || section == "customerEndings"))
            {
                conversation = new CustomerConversation { npcId = int.Parse(npc.Groups[1].Value), lines = Array.Empty<DialogueLine>() };
                (section == "keyGreetings" ? greetings : endings).Add(conversation);
            }
            var after = Regex.Match(row, @"^  - afterCustomer: (\d+)");
            if (after.Success && section == "betweenCustomers")
            {
                between = new BetweenCustomerDialogue { afterCustomer = int.Parse(after.Groups[1].Value), playerLines = Array.Empty<PersonalDialogueLine>() };
                personal.Add(between);
            }
            var binding = Regex.Match(row, @"^    (afterNpcId|afterNpcVisit): (\d+)");
            if (binding.Success && between != null)
                typeof(BetweenCustomerDialogue).GetField(binding.Groups[1].Value).SetValue(between, int.Parse(binding.Groups[2].Value));
            if (row.StartsWith("    - text:"))
            {
                string text = row.Substring("    - text:".Length).Trim().Trim('\'', '"');
                if (conversation != null) { line = new DialogueLine { text = text }; conversation.lines = conversation.lines.Append(line).ToArray(); }
                if (between != null) { thought = new PersonalDialogueLine { text = text }; between.playerLines = between.playerLines.Append(thought).ToArray(); }
            }
            if (section == "forestUnlockLines" && row.StartsWith("  - text:"))
            {
                line = new DialogueLine { text = row.Substring("  - text:".Length).Trim().Trim('\'', '"') };
                forest.Add(line);
            }
            var action = Regex.Match(row, @"^\s+afterLine: (\d+)");
            if (!action.Success) continue;
            var value = (AfterDialogueLine)int.Parse(action.Groups[1].Value);
            if (conversation != null || section == "forestUnlockLines") line.afterLine = value;
            if (between != null) thought.afterLine = value;
        }
        data.keyGreetings = greetings.ToArray();
        data.customerEndings = endings.ToArray();
        data.betweenCustomers = personal.ToArray();
        data.forestUnlockLines = forest.ToArray();
        return data;
    }

    static void Expect(bool condition, string failure) { if (!condition) throw new Exception(failure); }
}
