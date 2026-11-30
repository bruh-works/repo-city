using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using RepoCity.Run;
using Object = UnityEngine.Object;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace RepoCity.EditorTools
{
    // A phone, stage B (Nov 29): every screen by touch. `parttest touchtap`, on a simulated touch screen: the end credits'
    // SKIP button skips them, a bare tap doesn't (Nov 30); a counter's thing tapped is picked and opened (the stick and the look drag step aside meanwhile, BACK
    // puts it back and leaves); a console's light tapped is pressed and UNDO takes it back (its buttons read UNDO, HINT,
    // RESTART); the map's repo tapped gets a waypoint, two fingers pinch it nearer, one drags it; the pause menu is a
    // thumb's size, and its Logbook, Back and Resume work by tapping.
    static partial class RepoCitySmokeTest
    {
        static IEnumerator TouchTapRun(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var menu = Object.FindAnyObjectByType<MainMenu>();
            TestInputBegin();
            Buttons.Pinned = null;
            testTouch = InputSystem.AddDevice<Touchscreen>(TestPadName + "Touch");
            TouchControls.SetPhone();
            var tc = TouchControls.Instance;
            var middle = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            yield return 0.3f;

            // The end credits from the title: a bare tap doesn't skip them (Nov 30); their SKIP button does.
            menu.ShowTitle();
            yield return 0.5f;
            menu.CreditsPressed();
            for (int i = 0; i < 30 && !CreditsRoll.Active; i++) yield return 0.1f;
            yield return 2.5f;
            var credits = CreditsRoll.Current;
            bool rolling = credits != null, skipUp = credits != null && credits.SkipButton != null && credits.SkipButton.Shown;
            yield return Tap(middle);
            yield return 0.6f;
            bool kept = CreditsRoll.Active && CreditsRoll.Current == credits;
            if (skipUp) yield return Tap(credits.SkipButton.ScreenPoint);
            for (int i = 0; i < 50 && CreditsRoll.Active; i++) yield return 0.1f;
            yield return 0.5f;
            Check(rolling && skipUp && kept && !CreditsRoll.Active && menu.IsOpen,
                  $"on a touch screen the end credits show SKIP ({skipUp}); a bare tap doesn't skip them ({kept}); SKIP does, back to the title");

            // Into play, all four kiosks open (missions 1 to 3 done).
            var d = runs.Store.Data;
            foreach (var id in new[] { "m1", "m2", "m3" }) MissionBook.Complete(d, MissionBook.Get(id));
            d.extractions = 3;
            runs.Store.Save();
            runs.RefreshTerminals();
            game.StartGame(true);
            for (int i = 0; i < 60 && (!game.Started || player.Frozen); i++) yield return 0.25f;
            yield return 1.0f;
            bool menuBig = menu.ForThumbsOn;

            // The HUD on a phone, out of the thumbs' way: the minimap top right, his face bottom left, his box and the prompt
            // clear of the right thumb's buttons, the stick's resting place clear of his face.
            var hud = Object.FindAnyObjectByType<GameHud>();
            var comm = CommBox.Instance;
            comm.Silence();
            for (int i = 0; i < 20 && comm.IsOpen; i++) yield return 0.1f;
            comm.Say("hub.bugs", StoryLines.Get("hub.bugs"), 5f, 0f, CommBox.Kind.Event);
            var door = game.city.Doors[game.city.Doors.Count / 3];
            player.Teleport(door.position + door.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-door.outward));
            yield return 1.6f;
            var mini = Object.FindAnyObjectByType<MiniMap>();
            Rect miniR = mini != null ? mini.ScreenRect : Rect.zero, boxR = comm.BoxScreenRect, faceR = comm.FaceScreenRect, promptR = hud.PromptScreenRect;
            var hits = new System.Collections.Generic.List<string>();
            foreach (var word in new[] { "JUMP", "USE", "HOLD", "SHIFT", "BOARD", "MAP", "PAUSE", "BACK", "UPLINK" })
            {
                var b = tc.ButtonScreenRect(word);
                if (b.width <= 0f) continue;
                if (b.Overlaps(miniR)) hits.Add($"{word} on the minimap");
                if (b.Overlaps(boxR)) hits.Add($"{word} on his box");
                if (b.Overlaps(faceR)) hits.Add($"{word} on his face");
                if (b.Overlaps(promptR)) hits.Add($"{word} on the prompt");
            }
            if (tc.StickRestRect.Overlaps(faceR)) hits.Add("the stick's rest on his face");
            string head = Prompt(player).Split(new[] { "   " }, System.StringSplitOptions.None)[0];
            bool laid = hud.PhoneLaid && miniR.xMin > Screen.width * 0.5f && miniR.yMin > Screen.height * 0.4f && faceR.xMax < Screen.width * 0.35f &&
                        faceR.yMin < Screen.height * 0.2f && boxR.width > Screen.width * 0.3f && promptR.width > 0f && comm.IsOpen;
            Check(laid && hits.Count == 0,
                  $"the HUD on a phone, out of the thumbs' way: the minimap top right, his face bottom left, his box ({boxR.width:0} px wide) and " +
                  $"the prompt (\"{head}\") clear of the buttons" +
                  (hits.Count > 0 ? $"; overlapping: {string.Join(", ", hits)}" : "") +
                  (laid ? "" : $" (laid {hud.PhoneLaid}, minimap {miniR}, face {faceR}, box {boxR}, prompt {promptR}, comm {comm.IsOpen})"));
            comm.Silence();
            yield return 0.5f;

            // A counter by tapping: USE at the Archive, then a tap on one of its things picks and opens it.
            player.Teleport(runs.ArchiveSpot + Vector3.up * 0.1f, Quaternion.LookRotation(-runs.ArchiveKiosk.Facing));
            yield return 0.6f;
            yield return TapButton("USE");
            for (int i = 0; i < 30 && !runs.CounterOpen; i++) yield return 0.1f;
            yield return 1.2f;
            for (int i = 0; i < 60 && runs.KeeperWaiting != null; i++) yield return 0.25f;
            bool counterOpen = runs.CounterOpen;
            var items = runs.ArchiveItems;
            string want = "", opened = "";
            if (items != null && items.Count > 1 && Camera.main != null)
            {
                var item = items[0].Key != runs.CounterPicked ? items[0] : items[1]; // (not the one picked out first)
                want = item.Key;
                var col = item.GetComponentInChildren<Collider>();
                var at = Camera.main.WorldToScreenPoint(col != null ? col.bounds.center : item.transform.position);
                yield return Tap(new Vector2(at.x, at.y));
                for (int i = 0; i < 20 && runs.CounterFocus == ""; i++) yield return 0.1f;
                yield return 0.8f;
                opened = runs.CounterFocus;
            }
            yield return TapButton("BACK");
            for (int i = 0; i < 20 && runs.CounterFocus != ""; i++) yield return 0.1f;
            yield return 0.5f;
            bool putBack = runs.CounterFocus == "" && runs.CounterOpen;
            yield return TapButton("BACK");
            for (int i = 0; i < 20 && (runs.CounterOpen || player.Frozen); i++) yield return 0.25f;
            yield return 0.4f;
            Check(counterOpen && want != "" && opened == want && putBack && !runs.CounterOpen,
                  $"a counter by tapping: at the Archive a tap on its \"{want}\" (not the thing picked out first) picks and opens it " +
                  $"(\"{opened}\"), BACK puts it back and BACK again leaves");

            // A console by tapping: a light tapped is pressed, UNDO takes it back, BACK walks away.
            var console = runs.Console;
            bool? solved = null;
            game.StartCoroutine(console.Play(new LightsOutBoard(0), "MERGE CONSOLE (touch test)", () => { }, ok => solved = ok));
            for (int i = 0; i < 20 && !console.IsOpen; i++) yield return 0.1f;
            yield return 0.6f;
            string consoleWords = tc.ShowingButtons;
            bool consoleAside = !tc.ZonesShown;
            yield return Tap(console.ScreenPointOf(1, 1));
            yield return 0.2f;
            int moves = console.Board.Moves;
            var cursor = console.Cursor;
            yield return TapButton("PATCH"); // (UNDO here)
            bool undone = !console.Board.CanUndo;
            yield return TapButton("BACK");
            for (int i = 0; i < 20 && console.IsOpen; i++) yield return 0.1f;
            Check(consoleAside && consoleWords.Contains("UNDO") && consoleWords.Contains("HINT") && consoleWords.Contains("RESTART") && moves == 1 &&
                  cursor == new Vector2Int(1, 1) && undone && !console.IsOpen && solved == false,
                  $"the merge console by tapping (the stick and the look drag aside): a light tapped is pressed, UNDO takes it back, BACK walks away ({consoleWords})");
            yield return 0.6f;

            // The map by touch: a repo tapped gets a waypoint; two fingers pinch it nearer; one finger drags it.
            yield return TapButton("MAP");
            var map = game.Map;
            for (int i = 0; i < 20 && !map.IsOpen; i++) yield return 0.1f;
            yield return 0.8f;
            int target = -1;
            foreach (var lot in game.city.Layout.lots) if (lot.repoIndex >= 0) { target = lot.repoIndex; break; }
            bool marked = false;
            if (target >= 0)
            {
                var lot = game.city.Layout.lots.Find(l => l.repoIndex == target);
                typeof(CityMap).GetField("center", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(map, new Vector3(lot.position.x, 0f, lot.position.z));
                yield return 0.4f;
                var at = map.MapCamera.WorldToScreenPoint(new Vector3(lot.position.x, 0f, lot.position.z));
                yield return Tap(new Vector2(at.x, at.y));
                yield return 0.3f;
                marked = game.ActiveWaypoint != null && game.ActiveWaypoint.repoIndex == target;
            }
            float zoom0 = map.Zoom;
            float s = Screen.height / 1080f;
            TouchEvent(4, middle + new Vector2(-80f * s, 0f), TouchPhase.Began);
            TouchEvent(5, middle + new Vector2(80f * s, 0f), TouchPhase.Began);
            yield return 0.1f;
            for (int k = 1; k <= 6; k++)
            {
                TouchEvent(4, middle + new Vector2((-80f - 40f * k) * s, 0f), TouchPhase.Moved);
                TouchEvent(5, middle + new Vector2((80f + 40f * k) * s, 0f), TouchPhase.Moved);
                yield return 0.06f;
            }
            TouchEvent(4, middle + new Vector2(-320f * s, 0f), TouchPhase.Ended);
            TouchEvent(5, middle + new Vector2(320f * s, 0f), TouchPhase.Ended);
            yield return 0.3f;
            float zoom1 = map.Zoom;
            var c0 = map.Center;
            TouchEvent(6, middle, TouchPhase.Began);
            yield return 0.1f;
            for (int k = 1; k <= 5; k++) { TouchEvent(6, middle + new Vector2(60f * k * s, 0f), TouchPhase.Moved); yield return 0.05f; }
            TouchEvent(6, middle + new Vector2(300f * s, 0f), TouchPhase.Ended);
            yield return 0.3f;
            float panned = Mathf.Abs(map.Center.x - c0.x);
            bool stillMarked = game.ActiveWaypoint != null && game.ActiveWaypoint.repoIndex == target; // (a drag isn't a tap)
            yield return TapButton("BACK");
            for (int i = 0; i < 20 && map.IsOpen; i++) yield return 0.1f;
            Check(marked && zoom1 < zoom0 * 0.75f && panned > 1f && stillMarked && !map.IsOpen,
                  $"the map by touch: a repo tapped gets a waypoint, two fingers apart pinch it nearer ({zoom0:0} to {zoom1:0} m), one finger drags it " +
                  $"({panned:0} m) without a waypoint of its own, BACK closes it");
            game.ClearWaypoint();
            yield return 0.5f;

            // The pause menu a thumb's size; its Logbook, Back and Resume by tapping.
            yield return TapButton("PAUSE");
            for (int i = 0; i < 20 && !game.Paused; i++) yield return 0.1f;
            yield return 0.4f;
            var log = GameObject.Find("Button: Logbook");
            if (log != null) yield return Tap(ScreenOf((RectTransform)log.transform));
            yield return 0.4f;
            bool logbook = menu.LogbookOpen;
            var back = GameObject.Find("Button: Back");
            if (back != null) yield return Tap(ScreenOf((RectTransform)back.transform));
            yield return 0.4f;
            bool backed = !menu.LogbookOpen && menu.IsOpen;
            var resume = GameObject.Find("Button: Resume");
            if (resume != null) yield return Tap(ScreenOf((RectTransform)resume.transform));
            for (int i = 0; i < 20 && game.Paused; i++) yield return 0.1f;
            Check(menuBig && logbook && backed && !game.Paused,
                  "the pause menu's buttons are a thumb's size on a phone (86 tall, their words bigger), and its Logbook, Back and Resume work by tapping" +
                  (menuBig && logbook && backed && !game.Paused ? "" :
                   $" (bigger {menuBig}; Logbook {logbook} (found {log != null}), " +
                   $"back {backed} (found {back != null}), resumed {!game.Paused} (found {resume != null}))"));

            TouchControls.ResetForTests();
            PadCleanup();
        }
    }
}
