using UnityEngine;

// Everything the night shop sells. Levels live on GameManager (so they reset with a new run);
// this class turns levels into gameplay numbers, like Difficulty does for the day number.
public enum UpgradeId
{
    Minimap,
    ExtraHeart,
    Reload,
    Lime,
    Spices,
    Coals,
}

public static class Upgrades
{
    public const int MaxTotalHearts = 5;

    public static int Level(UpgradeId id) => GameManager.I ? GameManager.I.UpgradeLevel(id) : 0;
    public static bool Has(UpgradeId id) => Level(id) > 0;

    public static int MaxLevel(UpgradeId id) => id switch
    {
        UpgradeId.Minimap    => 1,
        UpgradeId.ExtraHeart => Mathf.Max(0, MaxTotalHearts - (GameManager.I ? GameManager.I.startingHearts : 2)),
        UpgradeId.Reload     => 3,
        UpgradeId.Lime       => 8,   // +25% each, up to +200% (3x the serving window)
        UpgradeId.Spices     => 5,   // +20% each, up to +100%
        UpgradeId.Coals      => 5,   // -10% each, down to 50% cook time
        _ => 0,
    };

    // Can it show up in tonight's shop? (Not maxed, prerequisites met.)
    public static bool CanOffer(UpgradeId id) => Level(id) < MaxLevel(id);

    // Always offered until bought, before any random picks.
    public static bool IsGuaranteed(UpgradeId id) => id == UpgradeId.Minimap;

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
}
