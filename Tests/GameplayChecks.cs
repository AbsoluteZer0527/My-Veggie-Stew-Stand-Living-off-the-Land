using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

static class GameplayChecks
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    static int checks;

    static GameManager Fresh()
    {
        var gm = new GameManager();
        typeof(GameManager).GetProperty("I").SetValue(null, gm);
        return gm;
    }

    static void Main(string[] args)
    {
        GameplayMechanicsScenarios.Run(Fresh, new IngredientData(), new IngredientData(), Check);
        NpcOrderChecks.Run(args.Length > 0 ? args[0] : Environment.CurrentDirectory, Fresh, Check);
        Check("forest hotkey bypasses the tutorial lock while mouse travel, pause and nightfall stay guarded", () =>
        {
            var gm = Fresh();
            var door = new SceneDoor { sceneToLoad = "Forest", hotkey = Key.Digit3 };
            Keyboard.current = new Keyboard();
            Keyboard.current[Key.Digit3].wasPressedThisFrame = true;
            CurtainTransition.Transitions = 0;
            void Press() => typeof(SceneDoor).GetMethod("Update", PrivateInstance).Invoke(door, null);
            door.Go();
            Expect(CurtainTransition.Transitions == 0, "Mouse travel bypassed the forest tutorial lock.");
            Press();
            Expect(CurtainTransition.Transitions == 1 && CurtainTransition.Destination == "Forest", "The forest shortcut lost its tutorial bypass.");
            typeof(GameManager).GetProperty("ForestUnlocked").SetValue(gm, true);
            door.Go();
            Expect(CurtainTransition.Transitions == 2, "Unlocked mouse travel failed.");
            PauseMenu.IsOpen = true;
            Press();
            PauseMenu.IsOpen = false;
            CurtainTransition.IsPlaying = true;
            Press();
            CurtainTransition.IsPlaying = false;
            gm.EndDay();
            Press();
            Expect(CurtainTransition.Transitions == 2, "The hotkey travelled during a pause, transition or audit.");
            Keyboard.current = null;
        });
        Check("playtest controls and stamina grants remain available in release builds", () =>
        {
            Application.isEditor = false;
            Debug.isDebugBuild = false;
            var gm = Fresh();
            typeof(GameManager).GetProperty("TimeLeft").SetValue(gm, 300f);
            gm.InitializeDebugButtons(false);
            gm.GrantStaminaForPlaytest();
            Keyboard.current = new Keyboard();
            Keyboard.current.numpadPlusKey.wasPressedThisFrame = true;
            typeof(GameManager).GetMethod("Update", PrivateInstance).Invoke(gm, null);
            Expect(gm.ShowPlaytestButtons && Upgrades.Has(UpgradeId.Sprint) && gm.UpgradeLevel(UpgradeId.Stamina) == 4,
                "Release playtest controls or the stamina grant are unavailable.");
            typeof(GameManager).GetMethod("Update", PrivateInstance).Invoke(gm, null);
            Expect(!gm.ShowPlaytestButtons, "The playtest controls cannot be hidden again.");
            Debug.isDebugBuild = true;
            gm = Fresh();
            gm.InitializeDebugButtons(true);
            Expect(gm.ShowPlaytestButtons, "Development playtest controls disappeared.");
            Application.isEditor = true;
            Debug.isDebugBuild = false;
            Keyboard.current = null;
        });
        Console.WriteLine($"GAMEPLAY CHECKS: passed all {checks} scenarios using production gameplay source; Unity scene, input and audio boundaries are stubbed.");
    }

    static void Expect(bool condition, string failure) { if (!condition) throw new Exception(failure); }
    static void Check(string name, Action run) { run(); checks++; Console.WriteLine("PASS: " + name); }
}
