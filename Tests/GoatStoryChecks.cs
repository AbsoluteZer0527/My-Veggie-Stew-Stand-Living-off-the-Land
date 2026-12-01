using System;

// Runs against the game's actual state class without starting Unity or fetching test packages.
static class GoatStoryChecks
{
    static int checks;

    static void Main()
    {
        Check("next-day scheduling and a persistent empty forest", () =>
        {
            var story = new GoatStoryProgress();
            story.Schedule(4);
            story.Schedule(9);
            Expect(story.EncounterDay == 5, "Repeated scheduling must not postpone the encounter.");
            story.StartDay(4);
            Expect(!story.SpecialForest, "The farewell day must keep its normal forest.");
            story.StartDay(5);
            story.Tick(300, 56);
            story.StartDay(6);
            Expect(story.Stage == GoatStoryStage.Waiting && story.SpecialForest, "The goat must wait across days until approached.");
            Expect(story.Health == 5 && story.StillSecondsLeft == 5, "Waiting outside the radius must not consume health or the timer.");
        });

        Check("five seconds from first proximity, without a reset on reentry", () =>
        {
            var story = WaitingGoat();
            story.NoticePlayer();
            story.Tick(2, 56);
            story.StartDay(20);
            story.NoticePlayer();
            story.Tick(-1, 56);
            Expect(story.StillSecondsLeft == 3, "Reentry, a new day, or invalid delta must not reset the countdown.");
            story.Tick(2.9f, 56);
            Expect(story.Stage == GoatStoryStage.Watching, "The goat must stand still until five seconds.");
            story.Tick(0.35f, 56);
            Expect(story.Stage == GoatStoryStage.Fleeing, "The goat must flee when the countdown ends.");
            Expect(Math.Abs(story.FleeSeconds - 0.25f) < 0.001f, "Elapsed time crossing the deadline must carry into fleeing.");
        });

        Check("an attack before proximity immediately starts fleeing", () =>
        {
            var story = WaitingGoat();
            story.Damage(4);
            Expect(story.Stage == GoatStoryStage.Fleeing && story.WasDamaged, "Attacks must bypass the waiting period.");
            Expect(story.Health == 4 && story.StillSecondsLeft == 0, "Damage must persist.");
            story.StartDay(20);
            story.NoticePlayer();
            story.Damage(9);
            Expect(story.Health == 4 && story.Stage == GoatStoryStage.Fleeing, "Reloading or later damage must not heal the goat.");
            story.Escape();
            Expect(story.Stage == GoatStoryStage.AfterGame && !story.SpecialForest, "An injured escape must resume the after-game pool.");
            story.CustomerLeft(57, true);
            story.CustomerLeft(58, true);
            Expect(!story.BeginConfrontation(), "An injured goat must never unlock the confrontation.");
        });

        Check("damage while watching or fleeing closes the peaceful branch", () =>
        {
            foreach (float waited in new[] { 2f, 6f })
            {
                var story = WaitingGoat();
                story.NoticePlayer();
                story.Tick(waited, 56);
                story.Damage(3);
                story.Escape();
                Expect(story.Stage == GoatStoryStage.AfterGame, "Any attack before escape must close the peaceful branch.");
            }
        });

        Check("death finishes the encounter once and preserves the remains state", () =>
        {
            var story = WaitingGoat();
            story.Damage(-1);
            Expect(story.Killed && story.Health == 0 && !story.SpecialForest, "A fatal hit must end the encounter.");
            story.Escape();
            story.StartDay(20);
            story.Damage(5);
            story.Schedule(20);
            Expect(story.Stage == GoatStoryStage.AfterGame && story.Killed && story.Health == 0, "A finished encounter must not respawn or change branches.");
        });

        Check("the current served customer unlocks NPC1, without duplicate or abandoned counts", () =>
        {
            var story = CleanEscape(56);
            story.CustomerLeft(55, true);
            story.CustomerLeft(56, false);
            Expect(story.CustomersLeft == 1 && !story.BeginConfrontation(), "Earlier and unserved customers must not unlock NPC1.");
            story.StartDay(20);
            Expect(story.CustomersLeft == 1, "The delay must persist through nightfall.");
            story.CustomerLeft(56, true); // already present when the player went to the forest
            Expect(story.ConfrontationReady, "Serving the current customer must unlock NPC1 without another customer.");
            story.CustomerLeft(56, true);
            story.CustomerLeft(55, true);
            Expect(story.CustomersLeft == 0, "Repeated departures must not change the completed countdown.");
            Expect(story.BeginConfrontation() && !story.BeginConfrontation(), "NPC1's return can begin only once.");
            Expect(story.IsModal && !story.SpecialForest, "The confrontation locks customer gameplay, not the old goat forest.");
        });

        Check("NPC1 unlocks from running without waiting for the goat to disappear", () =>
        {
            var story = WaitingGoat();
            story.NoticePlayer();
            story.Tick(4.9f, 56);
            story.CustomerLeft(57, true);
            story.CustomerLeft(58, true);
            Expect(!story.ConfrontationReady, "Watching alone must not unlock NPC1.");
            story.Tick(0.2f, 58);
            Expect(story.Stage == GoatStoryStage.Fleeing && story.CustomersLeft == 1, "The delay must start as soon as the goat runs.");
            Expect(!story.BeginConfrontation(), "NPC1 must wait until the current customer is served and leaves.");
            story.CustomerLeft(58, true);
            Expect(story.CustomersLeft == 0, "The customer already present when running starts must count.");
            story.StartDay(20);
            Expect(story.BeginConfrontation(), "Leaving the forest during the run must not block NPC1 after serving the current customer.");
            story.Escape();
            Expect(story.Stage == GoatStoryStage.Confrontation && !story.SpecialForest, "A late escape event must not restart the completed encounter.");
        });

        Check("continuing the run and escaping preserve customer progress", () =>
        {
            var story = WaitingGoat();
            story.NoticePlayer();
            story.Tick(5, 56);
            story.CustomerLeft(56, true);
            story.Tick(10, 56);
            Expect(story.CustomersLeft == 0, "Later flee frames must not reset the completed customer countdown.");
            story.Escape();
            story.Escape();
            Expect(story.Stage == GoatStoryStage.AwaitingCustomers && story.CustomersLeft == 0, "Disappearing must preserve the completed countdown.");
            Expect(story.BeginConfrontation(), "An escape must not require another customer after the countdown is complete.");
        });

        Check("harming a running goat cancels pending and ready NPC returns", () =>
        {
            foreach (int served in new[] { 0, 1 })
            {
                var story = WaitingGoat();
                story.NoticePlayer();
                story.Tick(5, 56);
                for (int i = 0; i < served; i++) story.CustomerLeft(56 + i, true);
                story.Damage(4);
                story.Tick(5, 58);
                story.CustomerLeft(59, true);
                story.CustomerLeft(60, true);
                Expect(!story.BeginConfrontation(), "Damage must cancel NPC1 even after the one-customer delay is complete.");
                story.Escape();
                Expect(story.Stage == GoatStoryStage.AfterGame, "The injured goat must still lead to the after-game pool.");
            }
        });

        Check("follow leads to the ending only after NPC1 has left", () =>
        {
            var story = Confrontation();
            Expect(!story.Choose(true), "A choice must not bypass the confrontation.");
            story.FinishConfrontation();
            Expect(story.Stage == GoatStoryStage.Choice && story.IsModal, "NPC1's departure must open the decision.");
            Expect(story.Choose(true) && story.Stage == GoatStoryStage.Ending, "Follow must enter the ending.");
            Expect(!story.Choose(false) && !story.BeginConfrontation(), "Repeated clicks must not reverse the ending.");
        });

        Check("stay releases the story lock and resumes customers", () =>
        {
            var story = Confrontation();
            story.FinishConfrontation();
            Expect(story.Choose(false), "Stay must be selectable.");
            Expect(story.Stage == GoatStoryStage.AfterGame && !story.IsModal, "Stay must resume normal gameplay.");
            Expect(!story.Choose(true), "The decision must be final.");
        });

        Check("invalid premature events cannot skip the story", () =>
        {
            var story = new GoatStoryProgress();
            story.NoticePlayer();
            story.Damage(0);
            story.Escape();
            story.FinishConfrontation();
            Expect(story.Stage == GoatStoryStage.NotStarted && !story.Choose(true), "Future story events must be ignored before scheduling.");
            story = WaitingGoat();
            story.Escape();
            Expect(story.Stage == GoatStoryStage.Waiting, "An unencountered goat cannot escape.");
        });

        Console.WriteLine($"Passed all {checks} goat story scenarios.");
        ForestSpawnGeometryChecks.Run();
    }

    static GoatStoryProgress WaitingGoat()
    {
        var story = new GoatStoryProgress();
        story.Schedule(4);
        story.StartDay(5);
        return story;
    }

    static GoatStoryProgress CleanEscape(int currentCustomer)
    {
        var story = WaitingGoat();
        story.NoticePlayer();
        story.Tick(5, currentCustomer);
        story.Escape();
        Expect(!story.WasDamaged && story.Health == 5, "Peaceful escape must preserve all five hearts.");
        return story;
    }

    static GoatStoryProgress Confrontation()
    {
        var story = CleanEscape(56);
        story.CustomerLeft(56, true);
        Expect(story.BeginConfrontation(), "Completing the current customer must allow NPC1 to return.");
        return story;
    }

    static void Check(string name, Action run)
    {
        run();
        checks++;
        Console.WriteLine($"PASS: {name}");
    }

    static void Expect(bool condition, string failure)
    {
        if (!condition) throw new Exception(failure);
    }
}
