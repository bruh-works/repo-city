using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using RepoCity.Run;
using Object = UnityEngine.Object;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace RepoCity.EditorTools
{
    // A phone (Part 2, stage A, Nov 29: "optimize for phone"). `parttest touch` plays on a simulated touch screen alone,
    // its touches the only input (the long walks are teleports, as elsewhere here): the title's New Game tapped, the film
    // (Nov 30: its picture muted and its sound through the game's audio; a tap on the picture doesn't skip it, nor does
    // "Tap for sound" when the browser holds the sound, and its SKIP button does), the on-screen stick walking and running, a drag on the right looking round, JUMP and BOARD, MAP and
    // BACK, PAUSE and the pause menu's Resume tapped; then Dispatch with USE (its word DISPATCH), the dossier and its stamp,
    // HOLD at Vela's shift (its word SHIFT), and mission 1 in Toronto: USE at the door (ENTER), by the crack (FIX) and at
    // the exit (LEAVE), HOLD in the ring (PUSH) till it's done. The phone's quality settings aren't tried here (the editor's
    // are never touched); the web build's phone tour has them.
    static partial class RepoCitySmokeTest
    {
        static Touchscreen testTouch;

        static void TouchEvent(int id, Vector2 at, TouchPhase phase)
        {
            var s = new TouchState { touchId = id, position = at, pressure = phase == TouchPhase.Ended ? 0f : 1f, phase = phase };
            InputSystem.QueueStateEvent(testTouch, s);
        }

        // A tap: down, held a moment, up.
        static IEnumerator Tap(Vector2 at, float hold = 0.12f, int id = 1)
        {
            TouchEvent(id, at, TouchPhase.Began);
            yield return hold;
            TouchEvent(id, at, TouchPhase.Ended);
            yield return 0.25f;
        }

        // A button of the phone's controls, tapped (or held this long).
        static IEnumerator TapButton(string word, float hold = 0.12f) => Tap(TouchControls.Instance.ScreenPointOf(word), hold);

        static Vector2 ScreenOf(RectTransform rt) => RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center));

        static IEnumerator TouchRun(RepoCityGame game, PlayerController player, FieldInfo interiorField)
        {
            var runs = game.Runs;
            var hud = Object.FindAnyObjectByType<GameHud>();
            var menu = Object.FindAnyObjectByType<MainMenu>();
            TestInputBegin();
            Buttons.Pinned = null; // (this part follows the input)
            RunDirector.AutoShift = false; // Vela's shift is HOLD here
            testTouch = InputSystem.AddDevice<Touchscreen>(TestPadName + "Touch");
            TouchControls.SetPhone();
            var tc = TouchControls.Instance;
            yield return 0.3f;

            // The title, by touch: New Game tapped; the film (its picture muted, its sound through the game's audio): a tap
            // on the picture doesn't skip it, nor one while "Tap for sound" shows (the browser holding the sound, made up
            // here), and its SKIP button does. (An editor in the background holds the video at its first frame, so all
            // this is done before the film's 4 s wait for a picture that never moves.)
            menu.ShowTitle();
            yield return 0.6f;
            bool title = menu.IsOpen && !game.Started && !TouchControls.Shown;
            var newGame = GameObject.Find("Button: New Game");
            if (newGame != null) yield return Tap(ScreenOf((RectTransform)newGame.transform));
            for (int i = 0; i < 60 && OpeningFilm.Current == null; i++) yield return 0.1f;
            var film = OpeningFilm.Current;
            bool filmUp = film != null; // (once skipped it's destroyed, and a destroyed film reads as null)
            for (int i = 0; i < 60 && OpeningFilm.Active && (OpeningFilm.Current == null || !OpeningFilm.Current.Started); i++) yield return 0.25f;
            WebSound.TestRunning = false;
            yield return 1.1f;
            string filmHint = "", cue = film != null ? film.CueShown : "";
            foreach (var t in Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsInactive.Exclude)) if (t.enabled && t.text.EndsWith("  Skip")) filmHint = t.text;
            bool muted = film != null && film.VideoMuted && film.OwnSound, skipUp = film != null && film.SkipButton != null && film.SkipButton.Shown;
            yield return Tap(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
            WebSound.TestRunning = null;
            yield return 0.2f;
            bool kept = OpeningFilm.Active && OpeningFilm.Current == film && film != null && film.Outcome == "", cueGone = film != null && film.CueShown == "";
            if (skipUp) yield return Tap(film.SkipButton.ScreenPoint);
            for (int i = 0; i < 80 && (!game.Started || player.Frozen); i++) yield return 0.25f;
            yield return 0.5f;
            Check(title && filmUp && muted && skipUp && filmHint == "" && cue == "Tap for sound" && kept && cueGone && OpeningFilm.LastOutcome == "skipped" &&
                  game.Started && !player.Frozen && TouchControls.Shown && tc.ShowingButtons.Contains("JUMP"),
                  $"on a touch screen alone: New Game tapped; the film's picture muted ({muted}) with its sound through the game's audio; SKIP up " +
                  $"({skipUp}) and no hint (\"{filmHint}\"); \"{cue}\" while the sound's held; a tap on the picture doesn't skip it ({kept}), " +
                  $"SKIP does ({OpeningFilm.LastOutcome}); play starts with the phone's controls up ({tc.ShowingButtons})");

            // The stick: a thumb down on the left, pushed part way walks, all the way runs; let go, he stops.
            player.Teleport(game.PlazaSpawn + Vector3.up * 0.1f, Quaternion.identity);
            yield return 0.5f;
            float scale = Screen.height / 1080f;
            var thumb = new Vector2(Screen.width * 0.18f, Screen.height * 0.35f);
            TouchEvent(2, thumb, TouchPhase.Began);
            yield return 0.1f;
            TouchEvent(2, thumb + new Vector2(0f, 60f * scale), TouchPhase.Moved);
            yield return 0.7f;
            float part = new Vector2(player.Planar.x, player.Planar.z).magnitude, partMove = tc.Move.magnitude;
            TouchEvent(2, thumb + new Vector2(0f, 200f * scale), TouchPhase.Moved);
            yield return 0.6f;
            float full = new Vector2(player.Planar.x, player.Planar.z).magnitude, fullMove = tc.Move.magnitude;
            TouchEvent(2, thumb + new Vector2(0f, 200f * scale), TouchPhase.Ended);
            yield return 0.5f;
            float stopped = new Vector2(player.Planar.x, player.Planar.z).magnitude;
            Check(partMove > 0.4f && partMove < 0.6f && part > 1.2f && part < player.walkSpeed * 1.3f && fullMove > 0.99f && full > player.runSpeed * 0.9f && stopped < 0.2f,
                  $"the on-screen stick: part way ({partMove:0.00}) walks ({part:0.0} m/s), all the way runs ({full:0.0} m/s), let go and he stops");

            // Look: a drag on the right turns the camera.
            var cam = player.cameraRig;
            float yaw0 = cam.Yaw;
            var lookAt = new Vector2(Screen.width * 0.6f, Screen.height * 0.6f);
            TouchEvent(3, lookAt, TouchPhase.Began);
            yield return 0.1f;
            for (int k = 1; k <= 5; k++) { TouchEvent(3, lookAt + new Vector2(40f * k * scale, 0f), TouchPhase.Moved); yield return 0.05f; }
            TouchEvent(3, lookAt + new Vector2(200f * scale, 0f), TouchPhase.Ended);
            yield return 0.3f;
            float turned = Mathf.DeltaAngle(yaw0, cam.Yaw);
            Check(turned > 20f && turned < 45f, $"a drag across the right of the screen turns the camera ({turned:0} degrees for 200 reference pixels)");

            // JUMP and BOARD.
            float y0 = player.transform.position.y, top = y0;
            TouchEvent(1, tc.ScreenPointOf("JUMP"), TouchPhase.Began);
            for (int i = 0; i < 8; i++) { yield return 0.05f; top = Mathf.Max(top, player.transform.position.y); }
            TouchEvent(1, tc.ScreenPointOf("JUMP"), TouchPhase.Ended);
            yield return 1.0f;
            yield return TapButton("BOARD");
            yield return 0.5f;
            bool riding = player.Riding;
            yield return TapButton("BOARD");
            yield return 0.5f;
            Check(top > y0 + 0.3f && riding && !player.Riding, $"JUMP jumps ({(top - y0) * 100f:0} cm up), BOARD steps on and off the board");

            // MAP and BACK; PAUSE, and the pause menu's Resume tapped.
            yield return TapButton("MAP");
            for (int i = 0; i < 20 && !game.Map.IsOpen; i++) yield return 0.1f;
            yield return 0.4f;
            bool mapOpen = game.Map.IsOpen, back = tc.ShowingButtons.Contains("BACK");
            yield return TapButton("BACK");
            for (int i = 0; i < 20 && game.Map.IsOpen; i++) yield return 0.1f;
            yield return TapButton("PAUSE");
            for (int i = 0; i < 20 && !game.Paused; i++) yield return 0.1f;
            yield return 0.4f;
            bool paused = game.Paused && menu.IsOpen && !TouchControls.Shown;
            var resume = GameObject.Find("Button: Resume");
            if (resume != null) yield return Tap(ScreenOf((RectTransform)resume.transform));
            for (int i = 0; i < 20 && game.Paused; i++) yield return 0.1f;
            yield return 0.4f;
            Check(mapOpen && back && !game.Map.IsOpen && paused && !game.Paused && TouchControls.Shown,
                  "MAP opens the map (BACK showing) and BACK closes it; PAUSE pauses (the controls put away under the menu), and Resume tapped plays on");

            // Dispatch: USE (its word DISPATCH), USE on the dossier, USE stamps it; HOLD at Vela's shift (its word SHIFT).
            player.Teleport(runs.DispatchSpot + Vector3.up * 0.1f, Quaternion.LookRotation(-runs.DispatchKiosk.Facing));
            yield return 0.6f;
            string dispatchWord = tc.UseText;
            yield return TapButton("USE");
            for (int i = 0; i < 30 && !runs.CounterOpen; i++) yield return 0.1f;
            yield return 1.0f;
            for (int i = 0; i < 60 && runs.KeeperWaiting != null; i++) yield return 0.25f;
            bool counter = runs.CounterOpen && tc.ShowingButtons.Contains("BACK");
            yield return TapButton("USE"); // the dossier
            yield return 1.0f;
            for (int i = 0; i < 60 && runs.KeeperWaiting != null; i++) yield return 0.25f;
            yield return TapButton("USE"); // stamp it
            for (int i = 0; i < 160 && !runs.ShiftTakes; i++) yield return 0.25f;
            yield return 0.3f;
            string shiftWord = tc.ShowingButtons;
            var holdAt = tc.ScreenPointOf("HOLD");
            TouchEvent(1, holdAt, TouchPhase.Began);
            for (int i = 0; i < 40 && runs.ShiftScene != ""; i++) yield return 0.25f;
            TouchEvent(1, holdAt, TouchPhase.Ended);
            var session = runs.Session;
            yield return WaitActive(session, player);
            Check(dispatchWord == "DISPATCH" && counter && shiftWord.Contains("SHIFT") && session.State == RunState.Active && game.InRealCity,
                  $"Dispatch by touch: USE reads {dispatchWord}, opens the counter (BACK up), the dossier and stamps it; at Vela's shift HOLD comes up " +
                  $"({shiftWord}), and holding it deploys mission 1 to {(game.InRealCity ? game.Real.Manifest.name : "nowhere")}");
            runs.Squad.Clear();
            runs.Squad.enabled = false;
            yield return 1.0f;

            // The contract: USE at the door (ENTER), by the crack (FIX), at the exit (LEAVE).
            string doorWord = "", fixWord = "", leaveWord = "";
            bool fixedIt = false;
            if (session.Contracts.Count > 0)
            {
                int ri = Array.FindIndex(game.city.City.repos, r => r.id == session.Contracts[0].Def.repo);
                if (ri >= 0 && game.Real.TryDoor(ri, out var door))
                {
                    player.Teleport(door.position + door.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-door.outward));
                    yield return 0.6f;
                    doorWord = tc.UseText;
                    yield return TapButton("USE");
                    for (int i = 0; i < 60 && (interiorField.GetValue(game) == null || player.Frozen); i++) yield return 0.25f;
                    var interior = interiorField.GetValue(game) as Interior;
                    var crack = interior?.spots.Find(sp => sp.bug != null && !sp.bug.Fixed);
                    if (crack != null)
                    {
                        player.Teleport(crack.position + Vector3.up * 0.1f, player.transform.rotation);
                        yield return 0.6f;
                        fixWord = tc.UseText;
                        yield return TapButton("USE");
                        for (int i = 0; i < 60 && (!crack.bug.Fixed || player.Frozen || game.Busy); i++) yield return 0.25f;
                        fixedIt = crack.bug.Fixed;
                        player.Teleport(interior.exit.position + Vector3.up * 0.1f, interior.spawnRotation);
                        yield return 0.6f;
                        leaveWord = tc.UseText;
                        yield return TapButton("USE");
                        for (int i = 0; i < 40 && (interiorField.GetValue(game) != null || player.Frozen); i++) yield return 0.25f;
                    }
                }
            }
            Check(doorWord == "ENTER" && fixWord == "FIX" && leaveWord == "LEAVE" && fixedIt && !game.Inside && session.ExtractionOpen,
                  $"the contract by touch: USE reads {doorWord} at the door, {fixWord} by the crack, {leaveWord} at the exit; the uplink opens");

            // The push: HOLD in the ring (its word PUSH) till it's done.
            string pushWords = "";
            if (runs.Exits.Count > 0)
            {
                player.Teleport(runs.Exits[0].at + Vector3.up * 0.1f, Quaternion.identity);
                yield return 0.8f;
                pushWords = tc.ShowingButtons;
                var at = tc.ScreenPointOf("HOLD");
                TouchEvent(1, at, TouchPhase.Began);
                Time.timeScale = 4f;
                for (int i = 0; i < 300 && session.State != RunState.Success && session.State != RunState.Hub; i++) yield return 0.1f;
                Time.timeScale = 1f;
                TouchEvent(1, at, TouchPhase.Ended);
                yield return WaitReport(runs);
            }
            for (int i = 0; i < 20 && runs.ScreenOpen; i++) { yield return TapButton("USE"); yield return 0.3f; }
            for (int i = 0; i < 60 && (game.InRealCity || player.Frozen || game.Busy); i++) yield return 0.25f;
            Check(pushWords.Contains("PUSH") && session.End == RunEnd.Extracted && runs.Store.Data.missionsDone.Contains("m1") && !game.InRealCity,
                  $"the push by touch: HOLD comes up in the ring ({pushWords}) and holding it finishes mission 1; on a touch screen alone, he's home");
            runs.Squad.enabled = true;

            TouchControls.ResetForTests();
            PadCleanup();
            RunDirector.AutoShift = true;
        }
    }
}
