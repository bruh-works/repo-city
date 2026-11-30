using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using RepoCity.Arcade;
using RepoCity.Run;
using Object = UnityEngine.Object;

namespace RepoCity.EditorTools
{
    // Going back at the kiosks (Nov 29, the user's ask: "change the text from esc to backspace after you confirm you can go
    // back already with backspace. check the right click on the mouse when at kiosk"). `parttest kioskback`, with real key
    // and button events through the Input System (not the counters' test presses): at each of the four kiosks, E at the
    // counter and E on a thing there, then Backspace puts it back and Backspace again steps away; the same with a right
    // click. Then STREAKFALL: Backspace leaves the game for the counter, again leaves the counter; a right click the same.
    static partial class RepoCitySmokeTest
    {
        // Queued keyboard and mouse events reach the game while the editor's in the background (as when this runs); put
        // back by PadCleanup.
        static void TestInputBegin()
        {
            var settings = InputSystem.settings;
            if (!padSettingsSaved)
            {
                padSettingsSaved = true;
                savedBackground = settings.backgroundBehavior;
                savedInPlayMode = settings.editorInputBehaviorInPlayMode;
            }
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        }

        // A key pressed and let go on the keyboard itself.
        static IEnumerator KeyPress(Key key)
        {
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(key));
            yield return 0.12f;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            yield return 0.25f;
        }

        // A right click on the mouse itself (in the middle of the screen, the pointer not moving).
        static IEnumerator RightClick()
        {
            var at = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = at }.WithButton(MouseButton.Right, true));
            yield return 0.12f;
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = at });
            yield return 0.25f;
        }

        static IEnumerator GoBack(bool rightClick) => rightClick ? RightClick() : KeyPress(Key.Backspace);

        static IEnumerator KioskBackChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var hud = Object.FindAnyObjectByType<GameHud>();
            var machine = game.Arcade;
            TestInputBegin();
            // E at the counter, then E on a thing there (the arcade's BEST card, one to the right: its first thing plays).
            var stops = new (string name, Vector3 spot, Kiosk kiosk, int right)[]
            {
                ("Dispatch", runs.DispatchSpot, runs.DispatchKiosk, 0),
                ("the Archive", runs.ArchiveSpot, runs.ArchiveKiosk, 0),
                ("the Upgrade kiosk", runs.UpgradeSpot, runs.UpgradeKiosk, 0),
                ("STREAKFALL's kiosk", machine != null ? machine.Spot : Vector3.zero, runs.ArcadeKiosk, 1),
            };
            var lines = new List<string>();
            int good = 0, tries = 0;
            foreach (var (name, spot, kiosk, right) in stops)
                foreach (bool click in new[] { false, true })
                {
                    tries++;
                    player.Teleport(spot + Vector3.up * 0.1f, Quaternion.LookRotation(-kiosk.Facing));
                    yield return 0.6f;
                    yield return KeyPress(Key.E);
                    for (int i = 0; i < 30 && !runs.CounterOpen; i++) yield return 0.1f;
                    yield return 1.0f;
                    for (int i = 0; i < 60 && runs.KeeperWaiting != null; i++) yield return 0.25f;
                    bool counter = runs.CounterOpen;
                    for (int k = 0; k < right; k++) yield return KeyPress(Key.D);
                    yield return 0.2f;
                    string counterPrompt = hud.PromptText;
                    yield return KeyPress(Key.E);
                    for (int i = 0; i < 20 && runs.CounterFocus == ""; i++) yield return 0.1f;
                    yield return 0.8f;
                    string opened = runs.CounterFocus, openPrompt = hud.PromptText;
                    yield return GoBack(click);
                    for (int i = 0; i < 20 && runs.CounterFocus != ""; i++) yield return 0.1f;
                    yield return 0.5f;
                    bool putBack = runs.CounterFocus == "" && runs.CounterOpen;
                    yield return GoBack(click);
                    for (int i = 0; i < 20 && (runs.CounterOpen || player.Frozen); i++) yield return 0.25f;
                    bool away = !runs.CounterOpen && !player.Frozen;
                    bool ok = counter && opened != "" && putBack && away && counterPrompt.Contains("Backspace leave") && openPrompt.Contains("Backspace put it back");
                    if (ok) good++;
                    lines.Add($"{name}, {(click ? "a right click" : "Backspace")}: {(ok ? "ok" : $"counter {counter}, opened \"{opened}\", put back {putBack}, away {away}, " + $"\"{counterPrompt}\" / \"{openPrompt}\"")}");
                    yield return 0.6f;
                }
            foreach (var l in lines) report.AppendLine("INFO  kiosk back: " + l);
            Check(good == tries && tries == 8,
                  $"at all four kiosks, with real key and button events: Backspace puts a thing back and again steps away from the counter, " +
                  $"and so does a right click ({good} of {tries}); the prompts name Backspace (\"... Backspace leave\", \"... Backspace put it back\")");

            // STREAKFALL: its first thing plays; Backspace (then a right click) leaves the game for the counter, again the counter.
            var gameLines = new List<string>();
            int left = 0;
            if (machine != null)
                foreach (bool click in new[] { false, true })
                {
                    player.Teleport(machine.Spot + Vector3.up * 0.1f, Quaternion.LookRotation(-runs.ArcadeKiosk.Facing));
                    yield return 0.6f;
                    yield return KeyPress(Key.E);
                    for (int i = 0; i < 30 && !runs.CounterOpen; i++) yield return 0.1f;
                    yield return 1.0f;
                    for (int i = 0; i < 60 && runs.KeeperWaiting != null; i++) yield return 0.25f;
                    yield return KeyPress(Key.E); // PLAY
                    for (int i = 0; i < 30 && !StreakfallMachine.IsOpen; i++) yield return 0.1f;
                    yield return 1.0f;
                    bool playing = StreakfallMachine.IsOpen;
                    yield return GoBack(click);
                    for (int i = 0; i < 20 && StreakfallMachine.IsOpen; i++) yield return 0.1f;
                    yield return 0.5f;
                    bool atCounter = !StreakfallMachine.IsOpen && runs.ArcadeCounterOpen;
                    yield return GoBack(click);
                    for (int i = 0; i < 20 && (runs.CounterOpen || player.Frozen); i++) yield return 0.25f;
                    bool away = !runs.CounterOpen && !player.Frozen;
                    bool ok = playing && atCounter && away;
                    if (ok) left++;
                    gameLines.Add($"{(click ? "a right click" : "Backspace")}: {(ok ? "ok" : $"playing {playing}, back at the counter {atCounter}, away {away}")}");
                    yield return 0.6f;
                }
            Check(left == 2, $"STREAKFALL: Backspace leaves the game for the counter and again steps away; a right click the same ({string.Join("; ", gameLines)})");
            PadCleanup();
        }
    }
}
