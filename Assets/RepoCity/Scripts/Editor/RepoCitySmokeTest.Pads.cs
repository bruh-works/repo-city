using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using RepoCity.Run;
using Object = UnityEngine.Object;

namespace RepoCity.EditorTools
{
    // Xbox and PlayStation pads (Nov 29, the user's ask: "optimize game for controller, xbox and playstation"). `parttest
    // pads` plays from the title to a finished mission on a pad alone: a simulated one, added through the Input System, its
    // buttons and sticks the only input (no keyboard, no mouse; the long walks are the test's teleports, as elsewhere here).
    // On the way: Dispatch's counter, Vela's shift on RT, a tower's door, the fix, the push, a console, the map (its
    // waypoint, its pad search) and pause (Controls, the Logbook). Then the prompts as the hands change: the Xbox pad's
    // names, the keyboard's again on a key, a PlayStation pad's on that pad.
    static partial class RepoCitySmokeTest
    {
        static Gamepad testPad;
        static GamepadState padNow;

        // The test pad's buttons and sticks from now on (they stay until changed).
        static void PadSet(GamepadState state)
        {
            padNow = state;
            InputSystem.QueueStateEvent(testPad, state);
        }

        // A button pressed and let go.
        static IEnumerator PadPress(GamepadButton button, float hold = 0.12f)
        {
            PadSet(padNow.WithButton(button, true));
            yield return hold;
            PadSet(padNow.WithButton(button, false));
            yield return 0.2f;
        }

        static void PadStick(Vector2 left)
        {
            var s = padNow;
            s.leftStick = left;
            PadSet(s);
        }

        static void PadTrigger(float right)
        {
            var s = padNow;
            s.rightTrigger = right;
            PadSet(s);
        }

        // The words on screen that are this exactly (a label of the pause menu's Controls, say), active.
        static bool Showing(Component under, string words)
        {
            foreach (var t in under.GetComponentsInChildren<Text>(false))
                if (t.text == words) return true;
            return false;
        }

        static IEnumerator PadRun(RepoCityGame game, PlayerController player, FieldInfo interiorField)
        {
            var runs = game.Runs;
            var hud = Object.FindAnyObjectByType<GameHud>();
            var menu = Object.FindAnyObjectByType<MainMenu>();
            // The pad's input goes to the game while the editor is in the background (as it is when this runs).
            var settings = InputSystem.settings;
            if (!padSettingsSaved)
            {
                padSettingsSaved = true;
                savedBackground = settings.backgroundBehavior;
                savedInPlayMode = settings.editorInputBehaviorInPlayMode;
            }
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            if (!musicSaved) { musicSaved = true; musicWas = GameMusic.On; } // (the pause menu's Music is a saved setting)
            Buttons.Pinned = null; // (the other parts hold the keyboard's names; this one follows the input)
            RunDirector.AutoShift = false; // Vela's shift is the pad's RT here
            testPad = InputSystem.AddDevice<Gamepad>(TestPadName);
            padNow = new GamepadState();
            PadSet(padNow);
            yield return 0.3f;

            // The families, from the names browsers give pads (a web build sees every pad as a standard one).
            var names = new (string text, Hands want)[]
            {
                ("DualSense Wireless Controller (STANDARD GAMEPAD Vendor: 054c Product: 0ce6)", Hands.PlayStation), // Chrome, Edge
                ("054c-0ce6-DualSense Wireless Controller", Hands.PlayStation), // Firefox
                ("Wireless Controller (STANDARD GAMEPAD Vendor: 054c Product: 09cc)", Hands.PlayStation), // a DualShock 4
                ("Xbox Wireless Controller (STANDARD GAMEPAD Vendor: 045e Product: 0b13)", Hands.Xbox),
                ("Xbox 360 Controller (XInput STANDARD GAMEPAD)", Hands.Xbox),
                ("xinput", Hands.Xbox), // Firefox on Windows
                ("8BitDo Pro 2 (STANDARD GAMEPAD Vendor: 2dc8 Product: 6006)", Hands.Xbox),
            };
            var wrong = new List<string>();
            foreach (var (text, want) in names) if (Buttons.Family(text) != want) wrong.Add(text);
            Check(wrong.Count == 0, $"pads are told apart by the names browsers give them ({names.Length - wrong.Count} of {names.Length} right: " +
                                    "DualSense, DualShock and Sony's id get PlayStation names, Xbox, XInput and the rest Xbox's)" +
                                    (wrong.Count > 0 ? $"; wrong: {string.Join("; ", wrong)}" : ""));

            // The title, on the pad: A on New Game, the opening film, A skips it.
            menu.ShowTitle(); // (laid out for this fresh save: New Game first)
            yield return 0.6f;
            bool title = menu.IsOpen && !game.Started;
            yield return PadPress(GamepadButton.South);
            for (int i = 0; i < 60 && OpeningFilm.Current == null; i++) yield return 0.1f;
            bool film = OpeningFilm.Current != null;
            for (int i = 0; i < 60 && OpeningFilm.Active && (OpeningFilm.Current == null || !OpeningFilm.Current.Started); i++) yield return 0.25f;
            yield return 0.8f;
            yield return PadPress(GamepadButton.South);
            for (int i = 0; i < 80 && (!game.Started || player.Frozen); i++) yield return 0.25f;
            Check(title && film && game.Started && !player.Frozen && !menu.IsOpen && Buttons.Current == Hands.Xbox && !UnityEngine.Cursor.visible,
                  $"on a pad alone: A on the title's New Game plays the opening film, A skips it ({OpeningFilm.LastOutcome}), and play starts; " +
                  $"the names are the Xbox pad's now ({Buttons.Current}) and the pointer's hidden");
            yield return 1.0f;

            // Walking: a stick tilted part way walks, all the way runs.
            player.Teleport(game.PlazaSpawn + Vector3.up * 0.1f, Quaternion.identity);
            yield return 0.5f;
            PadStick(new Vector2(0f, 0.55f));
            yield return 0.7f;
            float part = new Vector2(player.Planar.x, player.Planar.z).magnitude;
            PadStick(new Vector2(0f, 1f));
            yield return 0.6f;
            float full = new Vector2(player.Planar.x, player.Planar.z).magnitude;
            PadStick(Vector2.zero);
            yield return 0.4f;
            Check(part > 1.2f && part < player.walkSpeed * 1.3f && full > player.runSpeed * 0.9f,
                  $"the left stick part way walks ({part:0.0} m/s; walking is {player.walkSpeed:0.0}), all the way runs ({full:0.0} m/s)");

            // Dispatch's counter: X opens it and the dossier, X again stamps it; at Vela's shift, RT.
            player.Teleport(runs.DispatchSpot + Vector3.up * 0.1f, Quaternion.LookRotation(-runs.DispatchKiosk.Facing));
            yield return 0.6f;
            string dispatchPrompt = Prompt(player);
            yield return PadPress(GamepadButton.West);
            for (int i = 0; i < 30 && !runs.CounterOpen; i++) yield return 0.1f;
            yield return 0.8f;
            bool counter = runs.CounterOpen;
            string counterPrompt = hud.PromptText;
            yield return PadPress(GamepadButton.West); // the dossier, up close
            yield return 1.0f;
            for (int i = 0; i < 60 && runs.KeeperWaiting != null; i++) yield return 0.25f;
            string dossierPrompt = hud.PromptText;
            yield return PadPress(GamepadButton.West); // stamp it and deploy
            for (int i = 0; i < 160 && !runs.ShiftTakes; i++) yield return 0.25f;
            bool takes = runs.ShiftTakes;
            string shiftPrompt = hud.PromptText;
            PadTrigger(1f);
            for (int i = 0; i < 40 && runs.ShiftScene != ""; i++) yield return 0.25f;
            PadTrigger(0f);
            var session = runs.Session;
            yield return WaitActive(session, player);
            Check(dispatchPrompt.StartsWith("X  Dispatch") && counter && counterPrompt.Contains("X look closer") && counterPrompt.Contains("B leave") &&
                  dossierPrompt.Contains("X stamp it and deploy") && takes && shiftPrompt.StartsWith("Hold RT  SHIFT TO") && shiftPrompt.Contains("B not yet") &&
                  session.State == RunState.Active && game.InRealCity,
                  $"Dispatch on the pad: \"{dispatchPrompt}\", X opens the counter (\"{counterPrompt}\") and the dossier (\"{dossierPrompt}\"); X stamps it, " +
                  $"Vela's shift asks for RT (\"{shiftPrompt}\"), and holding RT deploys mission 1 to {(game.InRealCity ? game.Real.Manifest.name : "nowhere")}");
            runs.Squad.Clear();
            runs.Squad.enabled = false; // (the repair and the push, on their own)
            yield return 1.0f;

            // The contract: X at the tower's door, X by the crack, X at the exit.
            bool fixedIt = false, inside = false;
            string doorPrompt = "", fixPrompt = "", leavePrompt = "";
            if (session.Contracts.Count > 0)
            {
                string repo = session.Contracts[0].Def.repo;
                int ri = Array.FindIndex(game.city.City.repos, r => r.id == repo);
                if (ri >= 0 && game.Real.TryDoor(ri, out var door))
                {
                    player.Teleport(door.position + door.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-door.outward));
                    yield return 0.6f;
                    doorPrompt = Prompt(player);
                    yield return PadPress(GamepadButton.West);
                    for (int i = 0; i < 60 && (interiorField.GetValue(game) == null || player.Frozen); i++) yield return 0.25f;
                    var interior = interiorField.GetValue(game) as Interior;
                    inside = interior != null;
                    var crack = interior?.spots.Find(sp => sp.bug != null && !sp.bug.Fixed);
                    if (crack != null)
                    {
                        player.Teleport(crack.position + Vector3.up * 0.1f, player.transform.rotation);
                        yield return 0.6f;
                        fixPrompt = Prompt(player);
                        yield return PadPress(GamepadButton.West);
                        for (int i = 0; i < 60 && (!crack.bug.Fixed || player.Frozen || game.Busy); i++) yield return 0.25f;
                        fixedIt = crack.bug.Fixed;
                        player.Teleport(interior.exit.position + Vector3.up * 0.1f, interior.spawnRotation);
                        yield return 0.6f;
                        leavePrompt = Prompt(player);
                        yield return PadPress(GamepadButton.West);
                        for (int i = 0; i < 40 && (interiorField.GetValue(game) != null || player.Frozen); i++) yield return 0.25f;
                    }
                }
            }
            Check(doorPrompt.StartsWith("X  Enter") && inside && fixPrompt == "X  Fix this bug" && fixedIt && leavePrompt.StartsWith("X  Leave") &&
                  !game.Inside && session.ExtractionOpen,
                  $"the contract on the pad: \"{doorPrompt.Split(new[] { "   " }, StringSplitOptions.None)[0]}\", \"{fixPrompt}\", \"{leavePrompt}\"; " +
                  "X does each, and the uplink opens");

            // The push: RT held in the ring (the clock four times as fast meanwhile, as the other parts push).
            string pushPrompt = "";
            if (runs.Exits.Count > 0)
            {
                player.Teleport(runs.Exits[0].at + Vector3.up * 0.1f, Quaternion.identity);
                yield return 0.6f;
                pushPrompt = runs.Prompt ?? "";
                PadTrigger(1f);
                Time.timeScale = 4f;
                for (int i = 0; i < 300 && session.State != RunState.Success && session.State != RunState.Hub; i++) yield return 0.1f;
                Time.timeScale = 1f;
                PadTrigger(0f);
                yield return WaitReport(runs);
            }
            for (int i = 0; i < 20 && runs.ScreenOpen; i++) { yield return PadPress(GamepadButton.West); yield return 0.3f; }
            for (int i = 0; i < 60 && (game.InRealCity || player.Frozen || game.Busy); i++) yield return 0.25f;
            var data = runs.Store.Data;
            Check(pushPrompt.StartsWith("Hold RT  Extract") && session.End == RunEnd.Extracted && data.missionsDone.Contains("m1") && !game.InRealCity,
                  $"the push on the pad: \"{pushPrompt}\", RT held till it's done; mission 1 is finished on a pad alone, and he's home");
            runs.Squad.enabled = true;
            yield return 1.0f;

            // A console: the d-pad or the stick moves, A presses, LB takes it back, B walks away.
            var console = runs.Console;
            bool? solved = null;
            game.StartCoroutine(console.Play(new LightsOutBoard(0), "MERGE CONSOLE (pad test)", () => { }, ok => solved = ok));
            for (int i = 0; i < 20 && !console.IsOpen; i++) yield return 0.1f;
            yield return 0.4f;
            var from = console.Cursor;
            yield return PadPress(GamepadButton.DpadRight);
            var right = console.Cursor;
            PadStick(new Vector2(0f, -1f)); // (down, on the stick)
            yield return 0.25f;
            PadStick(Vector2.zero);
            yield return 0.2f;
            var down = console.Cursor;
            yield return PadPress(GamepadButton.South);
            int moves = console.Board.Moves;
            bool undoable = console.Board.CanUndo;
            yield return PadPress(GamepadButton.LeftShoulder);
            bool undone = !console.Board.CanUndo;
            bool footer = Showing(console, "D-pad or stick, then A:  press a light\nLB:  take it back, quietly      RB:  a hint\nY  start over      B  walk away      (both make noise)");
            yield return PadPress(GamepadButton.East);
            for (int i = 0; i < 20 && console.IsOpen; i++) yield return 0.1f;
            Check(right.x == from.x + 1 && down.y == right.y + 1 && moves == 1 && undoable && undone && footer && !console.IsOpen && solved == false,
                  $"the merge console on the pad: the d-pad moves its cursor ({from} to {right}), the stick too ({down}), A presses a light, LB takes it back, " +
                  "B walks away; its footer names the pad's buttons");
            yield return 0.6f;

            // The map: View opens it, the stick pans, A under the cross sets a waypoint (again: clears it), RB searches
            // (languages, then countries, cities and repos; the D-pad picks and X adds), B closes it.
            var map = game.Map;
            yield return PadPress(GamepadButton.Select);
            for (int i = 0; i < 20 && !map.IsOpen; i++) yield return 0.1f;
            yield return 0.6f;
            bool mapOpen = map.IsOpen;
            var c0 = map.Center;
            PadStick(new Vector2(1f, 0f));
            yield return 0.4f;
            PadStick(Vector2.zero);
            yield return 0.2f;
            bool panned = map.Center.x > c0.x + 1f;
            int target = -1;
            foreach (var lot in game.city.Layout.lots) if (lot.repoIndex >= 0) { target = lot.repoIndex; break; }
            bool hovered = false, marked = false, cleared = false;
            if (target >= 0)
            {
                var lot = game.city.Layout.lots.Find(l => l.repoIndex == target);
                typeof(CityMap).GetField("center", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(map, new Vector3(lot.position.x, 0f, lot.position.z));
                yield return 0.4f;
                hovered = map.HoverRepo == target && map.HoverText.Contains("A: set a waypoint");
                yield return PadPress(GamepadButton.South);
                marked = game.ActiveWaypoint != null && game.ActiveWaypoint.repoIndex == target;
                yield return PadPress(GamepadButton.South);
                cleared = game.ActiveWaypoint == null;
            }
            var panel = map.Panel;
            yield return PadPress(GamepadButton.RightShoulder);
            bool listing = panel.Browsing && panel.Shown.Count > 0 && panel.Shown[0].chip.kind == MapFilter.Kind.Language;
            yield return PadPress(GamepadButton.DpadDown);
            int row = panel.SelectedRow;
            var pick = panel.Shown.Count > 1 ? panel.Shown[1].chip : default;
            yield return PadPress(GamepadButton.West);
            bool added = panel.Shown.Count > 1 && map.Filter.Has(pick);
            for (int k = 0; k < 4; k++) yield return PadPress(GamepadButton.RightShoulder); // countries, cities, repos, closed
            bool closedList = !panel.Browsing;
            map.Filter.Clear();
            yield return PadPress(GamepadButton.East);
            for (int i = 0; i < 20 && map.IsOpen; i++) yield return 0.1f;
            Check(mapOpen && panned && hovered && marked && cleared && listing && row == 1 && added && closedList && !map.IsOpen,
                  $"the map on the pad: View opens it, the stick pans, A under the cross marks {(target >= 0 ? game.city.City.repos[target].id : "a repo")} " +
                  $"and clears it again, RB lists languages to pick from (the D-pad, then X adds {pick.Label}), RB goes on to countries, cities, repos " +
                  "and closes, B closes the map");
            yield return 0.6f;

            // Pause: Start; the d-pad to Controls (the Xbox pad's column), B back; the Logbook; Start resumes.
            yield return PadPress(GamepadButton.Start);
            for (int i = 0; i < 20 && !game.Paused; i++) yield return 0.1f;
            yield return 0.4f;
            bool paused = game.Paused && menu.IsOpen;
            yield return PadPress(GamepadButton.DpadDown); // Logbook
            yield return PadPress(GamepadButton.DpadDown); // Controls
            string onControls = Selected();
            if (onControls == "Button: Controls") yield return PadPress(GamepadButton.South); // (A only there: Music's a saved setting)
            yield return 0.4f;
            bool xboxColumn = menu.InSubPanel && Showing(menu, "Xbox pad") && !Showing(menu, "Square") && Showing(menu, "Hold RT");
            yield return PadPress(GamepadButton.East);
            yield return 0.3f;
            bool back = menu.IsOpen && !menu.InSubPanel;
            yield return PadPress(GamepadButton.DpadDown); // (back on Resume) the Logbook
            string onLogbook = Selected();
            if (onLogbook == "Button: Logbook") yield return PadPress(GamepadButton.South);
            yield return 0.4f;
            bool logbook = menu.LogbookOpen && menu.LogbookCount > 0;
            yield return PadPress(GamepadButton.East);
            yield return 0.3f;
            yield return PadPress(GamepadButton.Start);
            for (int i = 0; i < 20 && game.Paused; i++) yield return 0.1f;
            Check(paused && xboxColumn && back && logbook && !game.Paused && !menu.IsOpen,
                  "pause on the pad: Start pauses, the d-pad and A open Controls (its pad column the Xbox pad's), B goes back, " +
                  "A opens the Logbook (its run's page there), B again, and Start resumes" +
                  (paused && xboxColumn && back && logbook ? "" : $" (the d-pad got to \"{onControls}\", then \"{onLogbook}\")"));
            yield return 0.6f;

            // The prompts follow the hands: at a door the Xbox pad's X; a key, and the keyboard's E (the pointer back); a
            // PlayStation pad, and its Square, its column in Controls.
            CityDoors.Door any = game.city.Doors[game.city.Doors.Count / 2];
            player.Teleport(any.position + any.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-any.outward));
            yield return 0.6f;
            string onPad = Prompt(player);
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.RightCtrl));
            yield return 0.15f;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            yield return 0.3f;
            string onKeys = Prompt(player), hudKeys = hud.PromptText;
            bool pointer = UnityEngine.Cursor.visible && Buttons.Current == Hands.KeyboardMouse;
            InputSystem.RemoveDevice(testPad); // (one pad in the hands at a time, as a player has)
            // A PlayStation pad as a browser shows one: a standard pad, known by its name (a DualSense's here).
            var ps = NamedPad("DualSense Wireless Controller (STANDARD GAMEPAD Vendor: 054c Product: 0ce6)");
            yield return PadPressOn(ps, GamepadButton.RightShoulder);
            yield return 0.1f;
            string onPs = Prompt(player), hudPs = hud.PromptText;
            bool psHands = Buttons.Current == Hands.PlayStation && !UnityEngine.Cursor.visible;
            Check(onPad.StartsWith("X  Enter") && onKeys.StartsWith("E  Enter") && hudKeys.StartsWith("E  Enter") && pointer &&
                  onPs.StartsWith("Square  Enter") && hudPs.StartsWith("Square  Enter") && psHands,
                  $"the prompts follow the hands: \"{onPad.Split(new[] { "   " }, StringSplitOptions.None)[0]}\" on the Xbox pad, a key and " +
                  $"\"{onKeys.Split(new[] { "   " }, StringSplitOptions.None)[0]}\" (the pointer back), a PlayStation pad and " +
                  $"\"{onPs.Split(new[] { "   " }, StringSplitOptions.None)[0]}\" (on the HUD too)");
            // Its names elsewhere: the Controls' column, the tips; and a DualShock 4's Share for the map (a DualSense has Create).
            yield return PadPressOn(ps, GamepadButton.Start);
            for (int i = 0; i < 20 && !game.Paused; i++) yield return 0.1f;
            bool psPaused = game.Paused;
            yield return PadPressOn(ps, GamepadButton.DpadDown);
            yield return PadPressOn(ps, GamepadButton.DpadDown);
            string psOn = Selected();
            if (psOn == "Button: Controls") yield return PadPressOn(ps, GamepadButton.South); // (A only there: Music's a saved setting)
            yield return 0.4f;
            bool psControls = menu.InSubPanel, psHeader = Showing(menu, "PlayStation pad"), psCross = Showing(menu, "Cross"),
                 psR2 = Showing(menu, "Hold R2"), psCreate = Showing(menu, "Create, then Cross");
            bool psColumn = psControls && psHeader && psCross && psR2 && psCreate;
            string psWhy = $"paused {psPaused}, on \"{psOn}\", Controls {psControls}, header {psHeader}, Cross {psCross}, Hold R2 {psR2}, Create {psCreate}";
            if (psControls) yield return PadPressOn(ps, GamepadButton.East);
            yield return 0.3f;
            yield return PadPressOn(ps, GamepadButton.Start);
            for (int i = 0; i < 20 && game.Paused; i++) yield return 0.1f;
            string tip = StoryLines.Get("tut.board"), mast = StoryLines.Get("tx.hud", ("secs", "3")), psMap = Buttons.Map, psShift = Buttons.Shift;
            InputSystem.RemoveDevice(ps);
            var ds4 = NamedPad("Wireless Controller (STANDARD GAMEPAD Vendor: 054c Product: 09cc)");
            yield return PadPressOn(ds4, GamepadButton.RightShoulder);
            bool ds4Hands = Buttons.Current == Hands.PlayStation;
            string ds4Map = Buttons.Map;
            InputSystem.RemoveDevice(ds4);
            Check(psColumn && psShift == "R2" && psMap == "Create" && ds4Hands && ds4Map == "Share" &&
                  tip == "Triangle steps onto the hoverboard. Hold R2 to boost." && mast == "Hold Square to silence the mast: 3 s" && !game.Paused,
                  $"with a PlayStation pad (a DualSense, by its name), Controls shows its column (Cross, Hold R2, Create for the map; a DualShock 4's " +
                  $"is {ds4Map}), and the tips name its buttons: \"{tip}\", \"{mast}\"" + (psColumn ? "" : $" ({psWhy})"));

            // Back as it was: the pads gone, the keyboard's names, the settings.
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.RightCtrl));
            yield return 0.15f;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            yield return 0.3f;
            Check(Buttons.Current == Hands.KeyboardMouse && Prompt(player).StartsWith("E  Enter") && UnityEngine.Cursor.visible,
                  "with the pads gone and a key pressed, the keyboard's names are back, and the pointer");
            PadCleanup();
            RunDirector.AutoShift = true;
        }

        const string TestPadName = "RepoCityTestPad";
        static bool padSettingsSaved;
        static InputSettings.BackgroundBehavior savedBackground;
        static InputSettings.EditorInputBehaviorInPlayMode savedInPlayMode;

        const string TestInterface = "RepoCityTest", TestLayout = "RepoCityTestNamedPad";
        static bool testLayout, musicSaved, musicWas;

        // A standard pad with a browser's name for it (a web build sees every pad that way).
        static Gamepad NamedPad(string product)
        {
            if (!testLayout)
            {
                testLayout = true;
                // (the name given as well as in the text: the matcher goes to the name given)
                InputSystem.RegisterLayout("{ \"name\": \"" + TestLayout + "\", \"extend\": \"Gamepad\" }", TestLayout,
                                           new InputDeviceMatcher().WithInterface(TestInterface));
            }
            return (Gamepad)InputSystem.AddDevice(new InputDeviceDescription { interfaceName = TestInterface, product = product });
        }

        // The menu's button picked now.
        static string Selected() => UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject?.name ?? "none";

        // The test's pads gone, and the input settings and the music setting as they were (at the end, or from Finish if
        // the part stopped early).
        static void PadCleanup()
        {
            foreach (var d in new List<InputDevice>(InputSystem.devices))
                if (d.name.StartsWith(TestPadName) || d.description.interfaceName == TestInterface) InputSystem.RemoveDevice(d);
            testPad = null;
            if (testLayout) { testLayout = false; InputSystem.RemoveLayout(TestLayout); }
            if (musicSaved) { musicSaved = false; if (GameMusic.On != musicWas) GameMusic.On = musicWas; }
            if (!padSettingsSaved) return;
            padSettingsSaved = false;
            InputSystem.settings.backgroundBehavior = savedBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = savedInPlayMode;
        }

        // A press on another pad than the test pad (the PlayStation one).
        static IEnumerator PadPressOn(Gamepad pad, GamepadButton button)
        {
            // (two states: WithButton changes the one it's called on, so one state for both would never let go)
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button, true));
            yield return 0.12f;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return 0.2f;
        }
    }
}
