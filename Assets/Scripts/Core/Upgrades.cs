using UnityEngine;

// Everything the night shop sells. Levels live on GameManager (so they reset with a new run);
// this class turns levels into gameplay numbers, like Difficulty does for the day number.
public enum UpgradeId
{
    Minimap, // Retired shop item: the map is always available. Keep this slot to preserve serialized IDs.
    ExtraHeart,
    Reload,
    Lime,
    Spices,
    Coals,
    // New ids go at the end: Inspector lists store them as numbers.
    Sprint,
    SprintSpeed,
    Stamina,
    Bounties,
}

public static class Upgrades
{
    public const int MaxTotalHearts = 5;

    public static int Level(UpgradeId id) => GameManager.I ? GameManager.I.UpgradeLevel(id) : 0;
    public static bool Has(UpgradeId id) => Level(id) > 0;

    public static int MaxLevel(UpgradeId id) => id switch
    {
        UpgradeId.Minimap    => 0,
        UpgradeId.ExtraHeart => Mathf.Max(0, MaxTotalHearts - (GameManager.I ? GameManager.I.startingHearts : 2)),
        UpgradeId.Reload     => 3,
        UpgradeId.Lime       => 8,   // +25% each, up to +200% (3x the serving window)
        UpgradeId.Spices     => 5,   // +20% each, up to +100%
        UpgradeId.Coals      => 5,   // -10% each, down to 50% cook time
        UpgradeId.Sprint      => 1,
        UpgradeId.SprintSpeed => 5,  // sprint +50% -> +100%
        UpgradeId.Stamina     => 4,  // +25% each, up to 2x
        UpgradeId.Bounties    => 4,  // 15% each, up to 60%
        _ => 0,
    };

    // Can it show up in tonight's shop? (Not maxed, prerequisites met.)
    public static bool CanOffer(UpgradeId id) => Level(id) < MaxLevel(id) &&
        (id is not (UpgradeId.SprintSpeed or UpgradeId.Stamina) || Has(UpgradeId.Sprint));

    // Always offered until bought, before any random picks.
    public static bool IsGuaranteed(UpgradeId id) => id == UpgradeId.Sprint;

    // ---------- Effects ----------
    // Reload: base cooldown (HitscanGun Fire Cooldown, 1.5s) loses 1/6 of itself per buy:
    // 1.5s -> 1.25s -> 1.0s (old default) -> 0.75s.
    public static float ReloadMultiplier => 1f - Level(UpgradeId.Reload) / 6f;

    // Lime: the ready stew waits this much longer before burning.
    public static float ServingWindowMultiplier => 1f + 0.25f * Level(UpgradeId.Lime);

    // Spices: stew sells for more (and so launders more).
    public static float StewValueMultiplier => 1f + 0.2f * Level(UpgradeId.Spices);

    // Coals: stew cooks faster.
    public static float CookTimeMultiplier => 1f - 0.1f * Level(UpgradeId.Coals);

    // Sprint (hold Shift): +50% over walking, +10% more per Sprint Speed buy (up to +100%).
    public static float SprintSpeedMultiplier => 1.5f + 0.1f * Level(UpgradeId.SprintSpeed);

    // Stamina: how long you can sprint, relative to PlayerController's Base Stamina Seconds.
    public static float StaminaMultiplier => 1f + 0.25f * Level(UpgradeId.Stamina);

    // Higher Bounties: each of today's species has this chance to be worth double for the whole day.
    public static float BountyDoubleChance => 0.15f * Level(UpgradeId.Bounties);

    // Rolled from the forest seed, so the kitchen letter, the forest letter and the kill payout all agree.
    public static bool IsBountyDoubled(CreatureData species)
    {
        var gm = GameManager.I;
        if (!gm || !species || BountyDoubleChance <= 0f) return false;
        int hash = 17;
        foreach (char c in species.name) hash = unchecked(hash * 31 + c);   // stable, unlike string.GetHashCode
        var rng = new System.Random(unchecked(gm.ForestSeed * 486187739 ^ hash));
        return rng.NextDouble() < BountyDoubleChance;
    }

    public static int BountyFor(CreatureData species) =>
        species ? species.bountyPrice * (IsBountyDoubled(species) ? 2 : 1) : 0;
}
