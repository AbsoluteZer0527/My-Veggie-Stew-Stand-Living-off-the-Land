using System;

public enum GoatStoryStage
{
    NotStarted, NextDay, Waiting, Watching, Fleeing, AwaitingCustomers,
    Confrontation, Choice, Ending, AfterGame
}

// Run-level story state. No scene objects: health, timers and decisions survive forest reloads and nights.
public sealed class GoatStoryProgress
{
    public GoatStoryStage Stage { get; private set; }
    public int EncounterDay { get; private set; }
    public int Health { get; private set; } = 5;
    public bool WasDamaged { get; private set; }
    public bool Killed { get; private set; }
    public float StillSecondsLeft { get; private set; } = 5f;
    public float FleeSeconds { get; private set; }
    public int CustomersLeft { get; private set; }
    int lastCountedCustomer;

    public bool SpecialForest => Stage is GoatStoryStage.Waiting or GoatStoryStage.Watching or GoatStoryStage.Fleeing;
    bool AwaitingReturn => !WasDamaged && (Stage is GoatStoryStage.Fleeing or GoatStoryStage.AwaitingCustomers);
    public bool ConfrontationReady => AwaitingReturn && CustomersLeft == 0;
    public bool IsModal => Stage is GoatStoryStage.Confrontation or GoatStoryStage.Choice or GoatStoryStage.Ending;

    public void Schedule(int day)
    {
        if (Stage != GoatStoryStage.NotStarted) return;
        EncounterDay = day + 1;
        Stage = GoatStoryStage.NextDay;
    }

    public void StartDay(int day)
    {
        if (Stage == GoatStoryStage.NextDay && day >= EncounterDay) Stage = GoatStoryStage.Waiting;
    }

    public void NoticePlayer()
    {
        if (Stage == GoatStoryStage.Waiting) Stage = GoatStoryStage.Watching;
    }

    public void Tick(float seconds, int latestCustomer)
    {
        seconds = Math.Max(0f, seconds);
        if (Stage == GoatStoryStage.Watching)
        {
            float waiting = Math.Min(StillSecondsLeft, seconds);
            StillSecondsLeft -= waiting;
            seconds -= waiting;
            if (StillSecondsLeft <= 0f)
            {
                Stage = GoatStoryStage.Fleeing;
                // Returning to the kitchen before the goat disappears must still unlock NPC1.
                CustomersLeft = 1;
                // Include the customer already waiting at the counter when the goat starts running.
                lastCountedCustomer = Math.Max(0, latestCustomer - 1);
            }
        }
        if (Stage == GoatStoryStage.Fleeing) FleeSeconds += seconds;
    }

    public void Damage(int remainingHealth)
    {
        if (!SpecialForest) return;
        WasDamaged = true;
        CustomersLeft = 0;
        Health = Math.Max(0, Math.Min(Health, remainingHealth));
        StillSecondsLeft = 0f;
        Killed = Health == 0;
        Stage = Killed ? GoatStoryStage.AfterGame : GoatStoryStage.Fleeing;
    }

    public void Escape()
    {
        if (Stage != GoatStoryStage.Fleeing) return;
        Stage = WasDamaged ? GoatStoryStage.AfterGame : GoatStoryStage.AwaitingCustomers;
    }

    public void CustomerLeft(int customerNumber, bool served)
    {
        if (!AwaitingReturn || !served || customerNumber <= lastCountedCustomer) return;
        lastCountedCustomer = customerNumber;
        CustomersLeft = Math.Max(0, CustomersLeft - 1);
    }

    public bool BeginConfrontation()
    {
        if (!ConfrontationReady) return false;
        Stage = GoatStoryStage.Confrontation;
        return true;
    }

    public void FinishConfrontation()
    {
        if (Stage == GoatStoryStage.Confrontation) Stage = GoatStoryStage.Choice;
    }

    public bool Choose(bool follow)
    {
        if (Stage != GoatStoryStage.Choice) return false;
        Stage = follow ? GoatStoryStage.Ending : GoatStoryStage.AfterGame;
        return true;
    }
}
