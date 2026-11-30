using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity.Run
{
    // At a kiosk's counter (the Nov 24 second batch, item 4): what the four kiosks share. E at a counter puts Repo Man's
    // view at the counter (his eyes, looking at the things on it and the keeper behind it), his own body out of the way.
    // A and D (or the d-pad, or the pointer) pick one of the things; E (or a click, or A) takes it up close: the camera
    // moves in, the focus blur softens what's around it, and it opens (a list, a note, a book). Backspace (or Esc, Q, a
    // right click, B) puts it back, and again leaves the counter; the prompts name Backspace (the user's ask, Nov 29). The
    // keeper says the copy, in a bubble over the counter and in their own voice;
    // nothing's in a panel on the screen. The keys are on the prompt line at the bottom.
    public partial class RunDirector
    {
        /// <summary>A counter's session is on (Repo Man at a kiosk's counter, its things to pick from).</summary>
        public bool CounterOpen { get; private set; }
        /// <summary>The kiosk whose counter he's at (null none).</summary>
        public Kiosk CounterKiosk { get; private set; }
        /// <summary>For tests: what's picked out on the counter, and what's open up close ("" none).</summary>
        public string CounterPicked { get; private set; } = "";
        public string CounterFocus { get; private set; } = "";
        /// <summary>For tests: the keeper's last words in the bubble.</summary>
        public string KeeperSaid => counterBubble != null ? counterBubble.Text : "";
        /// <summary>For tests: as if this key were pressed at the counter this frame ("left", "right", "up", "down", "open", "back").</summary>
        public void CounterPress(string key) => testCounterKey = key;
        string testCounterKey;

        SpeechBubble counterBubble;
        Vector3 camFrom, camAt, bubbleHome;
        RectTransform bubbleBeside; // up close: what the bubble sits beside (null: at the counter, over the keeper)
        // A keeper's line waiting for him to finish his (his voice and a keeper's are never on at once): the latest waits.
        string keeperNext;
        (string, string)[] keeperNextFill;
        float counterBeganAt;
        /// <summary>For tests: lines a keeper said before standing at the counter (none: they wait, 5 s at most).</summary>
        public int KeeperSpokeAway { get; private set; }

        // The keeper's at the counter, in its view (or has had 5 s to get there).
        bool KeeperReady => CounterKiosk == null || CounterKiosk.Keeper == null || CounterKiosk.Keeper.AtCounter || Time.time - counterBeganAt > 5f;
        static readonly Vector3[] corners4 = new Vector3[4];

        /// <summary>The counter's view: from his eyes at the counter, looking down at its things and up at the keeper.</summary>
        static void CounterView(Kiosk k, out Vector3 from, out Vector3 at)
        {
            from = k.Spot + Vector3.up * 1.66f + k.Facing * 0.35f;
            at = k.CounterTop + Vector3.up * 0.36f;
        }

        /// <summary>Where the keeper's bubble sits at the counter: over their shoulder, to his right (its bottom's middle).</summary>
        static Vector3 BubbleSpot(Kiosk k) => k.transform.TransformPoint(new Vector3(-0.3f, 1.98f, 0.55f));
        public const float BubbleScaleCounter = 0.0011f, BubbleScaleClose = 0.00045f;

        /// <summary>How far in front of the counter's things a sheet held up close stands (metres).</summary>
        public const float SheetClear = 0.03f;

        /// <summary>
        /// Where a thing's sheet (or book) is held up close: over it, and out toward him past the front of every thing on
        /// the counter, so none of them can show through what's open (the Nov 26 playtest: the travel globe stood through
        /// its sheet, over the cities' list). The camera's place up close is measured from here, as before.
        /// </summary>
        static Vector3 HeldOver(CounterItem thing, IList<CounterItem> things)
        {
            var toward = -thing.transform.forward; // out of the kiosk, to him
            float reach = 0f;
            foreach (var t in things)
                if (t != null) reach = Mathf.Max(reach, t.Reach(toward) + Vector3.Dot(t.transform.position - thing.transform.position, toward));
            return thing.transform.position + Vector3.up * 0.36f + toward * (reach + SheetClear);
        }

        /// <summary>How much farther a close-up's camera stands on a screen narrower than 16:9 (1 at 16:9 or wider).</summary>
        static float CloseUpFit => Camera.main != null ? Mathf.Max(1f, (16f / 9f) / Mathf.Max(0.3f, Camera.main.aspect)) : 1f;

        // The keeper's bubble here, this size (canvas pixels to metres), its tail down to them: at the counter.
        void BubbleAt(Vector3 bottomMiddle, float scale)
        {
            if (counterBubble == null) return;
            bubbleBeside = null;
            bubbleHome = bottomMiddle;
            counterBubble.SetScale(scale);
            counterBubble.SetWidth(SpeechBubble.Width);
            counterBubble.SetTail(true);
            PlaceBubble();
        }

        // Up close: beside what's open, level with its top, so it never covers it (no tail: the keeper's out of the shot).
        void BubbleBesideThing(RectTransform what)
        {
            if (counterBubble == null) return;
            bubbleBeside = what;
            counterBubble.SetScale(BubbleScaleClose);
            counterBubble.SetWidth(SpeechBubble.CloseWidth);
            counterBubble.SetTail(false);
            PlaceBubble();
        }

        // Where the bubble is this frame: at its spot over the keeper, or beside what's open (which can move: a camera
        // easing in), then pulled wholly into view, however tall what they say makes it.
        void PlaceBubble()
        {
            var cam = Camera.main;
            if (counterBubble == null || cam == null) return;
            var t = counterBubble.transform;
            var rt = counterBubble.Rect;
            t.rotation = cam.transform.rotation;
            float s = rt.lossyScale.x;
            if (bubbleBeside != null)
            {
                bubbleBeside.GetWorldCorners(corners4); // bottom left, top left, top right, bottom right
                t.position = corners4[2] + cam.transform.right * (0.025f + rt.sizeDelta.x * s * 0.5f) - cam.transform.up * (rt.sizeDelta.y * s);
            }
            else t.position = bubbleHome;
            rt.GetWorldCorners(corners4);
            float x0 = 1f, x1 = 0f, y0 = 1f, y1 = 0f, z = 0f;
            foreach (var p in corners4)
            {
                var v = cam.WorldToViewportPoint(p);
                x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x);
                y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
                z += v.z * 0.25f;
            }
            if (z < 0.05f) return;
            float h = 2f * z * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float tail = counterBubble.TailReach * s / h; // (the tail hangs under it)
            const float m = 0.03f;
            float dx = x0 < m ? m - x0 : x1 > 1f - m ? 1f - m - x1 : 0f;
            float dy = y1 > 1f - m ? 1f - m - y1 : y0 - tail < m ? m + tail - y0 : 0f;
            if (dx != 0f || dy != 0f) t.position += cam.transform.right * (dx * h * cam.aspect) + cam.transform.up * (dy * h);
        }

        // One frame up close: the bubble beside what's open and in view, the rest softly blurred.
        void CloseUpFrame(Vector3 held, RectTransform what)
        {
            if (bubbleBeside != what) BubbleBesideThing(what); else PlaceBubble();
            Focus(held, what, counterBubble != null ? counterBubble.Rect : null);
        }

        /// <summary>For tests: the keeper's bubble is wholly on screen (with a margin), and up close clear of what's open.</summary>
        public bool BubbleInView(out string where)
        {
            where = "";
            var cam = Camera.main;
            if (counterBubble == null || cam == null || !counterBubble.Showing) { where = "no bubble"; return false; }
            counterBubble.Rect.GetWorldCorners(corners4);
            var a = cam.WorldToViewportPoint(corners4[0]);
            var b = cam.WorldToViewportPoint(corners4[2]);
            where = $"bubble {a.x:0.00}-{b.x:0.00} across, {a.y:0.00}-{b.y:0.00} up";
            bool inView = a.x >= 0.01f && b.x <= 0.99f && a.y >= 0.01f && b.y <= 0.99f && a.z > 0f;
            if (bubbleBeside == null) return inView;
            bubbleBeside.GetWorldCorners(corners4);
            var c = cam.WorldToViewportPoint(corners4[0]);
            var d = cam.WorldToViewportPoint(corners4[2]);
            where += $"; beside {c.x:0.00}-{d.x:0.00} across, {c.y:0.00}-{d.y:0.00} up";
            bool clear = a.x >= d.x - 0.005f || b.x <= c.x + 0.005f || a.y >= d.y - 0.005f || b.y <= c.y + 0.005f;
            return inView && clear;
        }

        // The view moves to the counter (his body hidden, his rig off, the pointer free); the keeper's bubble is up.
        IEnumerator CounterBegin(Kiosk k)
        {
            CounterOpen = true;
            CounterKiosk = k;
            CounterPicked = CounterFocus = "";
            keeperNext = null;
            counterBeganAt = Time.time;
            var player = game.Player;
            player.Frozen = true;
            if (player.cameraRig != null) player.cameraRig.enabled = false;
            if (player.character != null) player.character.SetShown(false);
            if (counterBubble != null) Destroy(counterBubble.gameObject);
            counterBubble = SpeechBubble.Create(k.transform, Vector3.zero, k.Keeper != null ? k.Keeper.Name : k.Title, k.Ink, k.Edge * 0.12f);
            BubbleAt(BubbleSpot(k), BubbleScaleCounter);
            CounterView(k, out var from, out var at);
            yield return CameraTo(from, at, 0.45f);
        }

        // Back to his own view: the camera rig behind him again, his body back, the bubble gone. <paramref name="hush"/>
        // false: the keeper's last words play out (leaving for a city).
        IEnumerator CounterEnd(bool hush = true)
        {
            Focus(null);
            if (hush) CounterKiosk?.Keeper?.Hush();
            if (counterBubble != null) { Destroy(counterBubble.gameObject); counterBubble = null; }
            var player = game.Player;
            if (player.character != null) player.character.SetShown(true);
            if (player.cameraRig != null) { player.cameraRig.enabled = true; player.cameraRig.SnapBehind(); }
            hud.SetPrompt("");
            keeperNext = keeperThen = null;
            bubbleBeside = null;
            CounterOpen = false;
            CounterKiosk = null;
            CounterPicked = CounterFocus = "";
            yield return null; // the key that closed it doesn't also do something else
            player.Frozen = false;
        }

        // ---- What the keepers remember (the Nov 26 evening playtest: Vela said "First time at the counter?" on every
        // visit). Each introduces herself on the first visit ever; after that, a line for the story's stage, never the one
        // she said last time. The same for goodbyes and Vela's shift asks. Both are in the save; New Game clears them.

        /// <summary>He's met this keeper ("vela", "folio", "rivet", "combo"). A save from before the game kept this counts
        /// what he's done there: deployed (Vela), bought a part (Rivet), played (Combo), read a filing (Folio).</summary>
        public bool KeeperMet(string keeper)
        {
            var d = Store.Data;
            if (d.keepersMet.Contains(keeper)) return true;
            bool before = keeper == "vela" ? d.nextRunId > 1 : keeper == "rivet" ? d.spent > 0 : keeper == "combo" ? d.arcadeBest > 0 :
                          keeper == "folio" && d.archive.Exists(e => e.read);
            if (before) { d.keepersMet.Add(keeper); Store.Save(); }
            return before;
        }

        /// <summary>The keeper's last line of this kind ("greet", "bye", "ask"; "" none yet).</summary>
        public string KeeperLast(string keeper, string kind)
        {
            string key = keeper + "." + kind + "=";
            var e = Store.Data.keeperLast.Find(s => s.StartsWith(key));
            return e != null ? e.Substring(key.Length) : "";
        }

        void Remember(string keeper, string kind, string id)
        {
            string key = keeper + "." + kind + "=";
            Store.Data.keeperLast.RemoveAll(s => s.StartsWith(key));
            Store.Data.keeperLast.Add(key + id);
            Store.Save();
        }

        /// <summary>One of <paramref name="pool"/>, never the keeper's last line of this kind (unless it's the only one),
        /// remembered.</summary>
        string PickFresh(string keeper, string kind, List<string> pool)
        {
            if (pool.Count == 0) return "";
            string last = KeeperLast(keeper, kind);
            var fresh = pool.FindAll(id => id != last);
            string pick = fresh.Count > 0 ? fresh[Random.Range(0, fresh.Count)] : pool[0];
            Remember(keeper, kind, pick);
            return pick;
        }

        /// <summary>The keeper's greeting at the counter, by the story's stage ("early", "mid", "late"). The first visit
        /// ever: her introduction (&lt;keeper&gt;.greet.early.1), and for Vela and Combo their first-time word after it
        /// (early.2), never said again. Later: early is the returning lines (greet.back.N; Folio's and Rivet's early.2
        /// too), mid and late their own.</summary>
        void KeeperGreet(string keeper, string stage)
        {
            if (!KeeperMet(keeper))
            {
                Store.Data.keepersMet.Add(keeper);
                string intro = $"{keeper}.greet.early.1", first = $"{keeper}.greet.early.2";
                Remember(keeper, "greet", intro);
                KeeperSay(intro);
                if ((keeper == "vela" || keeper == "combo") && StoryLines.Has(first)) keeperThen = first;
                return;
            }
            var pool = new List<string>();
            if (stage == "early")
            {
                if (keeper == "folio" || keeper == "rivet") pool.Add($"{keeper}.greet.early.2");
                for (int i = 1; StoryLines.Has($"{keeper}.greet.back.{i}"); i++) pool.Add($"{keeper}.greet.back.{i}");
            }
            else for (int i = 1; StoryLines.Has($"{keeper}.greet.{stage}.{i}"); i++) pool.Add($"{keeper}.greet.{stage}.{i}");
            KeeperSay(PickFresh(keeper, "greet", pool));
        }

        /// <summary>The keeper's goodbye (&lt;keeper&gt;.bye, bye.2 ...), never the last one.</summary>
        string KeeperBye(string keeper)
        {
            var pool = new List<string> { $"{keeper}.bye" };
            for (int i = 2; StoryLines.Has($"{keeper}.bye.{i}"); i++) pool.Add($"{keeper}.bye.{i}");
            return PickFresh(keeper, "bye", pool);
        }

        // A second bubble of the keeper's (the first-time word after her introduction), said once the first is done unless
        // something else is said first; and when the keeper's current line is done.
        string keeperThen;
        float keeperFreeAt;

        /// <summary>For tests: the keeper's line queued after the one she's saying (null none).</summary>
        public string KeeperThen => keeperThen;

        /// <summary>The keeper says this (their bubble, and their voice if it's recorded).</summary>
        void KeeperSay(string id, params (string, string)[] fill) => KeeperSayNow(id, false, fill);

        void KeeperSayNow(string id, bool queued, params (string, string)[] fill)
        {
            if (!queued && id != keeperNext) keeperThen = null; // (anything else said drops the queued word)
            if (counterBubble == null || !StoryLines.Has(id)) return;
            // He's talking (a line of his still playing, or more of his to come in play), or the keeper isn't at the counter
            // yet: the keeper's line waits.
            if ((game.Comm != null && game.Comm.Talking) || !KeeperReady) { keeperNext = id; keeperNextFill = fill; return; }
            keeperNext = null;
            if (CounterKiosk != null && CounterKiosk.Keeper != null && !CounterKiosk.Keeper.AtCounter) KeeperSpokeAway++;
            string text = StoryLines.Get(id, fill);
            counterBubble.Say(text);
            Said.Add(id);
            LastLine = id;
            keeperFreeAt = Time.unscaledTime + SayTime(id, text) + 0.4f;
            CounterKiosk?.Keeper?.Speak(id, text);
            LogNow?.said.Add($"{(CounterKiosk?.Keeper != null ? CounterKiosk.Keeper.Name : "Keeper")}: {text}");
        }

        /// <summary>For tests: a keeper's line waiting for him to finish (its id; null none).</summary>
        public string KeeperWaiting => keeperNext;

        // Each frame at the counter: the keeper's waiting line, once he's done; then her queued second bubble, once her
        // line is done.
        void KeeperCatchUp()
        {
            bool free = !(game.Comm != null && game.Comm.Talking) && KeeperReady;
            if (keeperNext != null)
            {
                if (!free) return;
                string id = keeperNext;
                keeperNext = null;
                KeeperSayNow(id, true, keeperNextFill);
                return;
            }
            if (keeperThen != null && free && Time.unscaledTime >= keeperFreeAt)
            {
                string then = keeperThen;
                keeperThen = null;
                KeeperSayNow(then, true);
            }
        }

        // The camera, eased from where it is to look at <at> from <from>.
        IEnumerator CameraTo(Vector3 from, Vector3 at, float seconds)
        {
            var cam = Camera.main;
            if (cam == null) yield break;
            Vector3 p0 = cam.transform.position;
            var r0 = cam.transform.rotation;
            var r1 = Quaternion.LookRotation(at - from, Vector3.up);
            camFrom = from;
            camAt = at;
            for (float t = 0f; t < seconds; t += GameClock.UnscaledDelta)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(p0, from, k), Quaternion.Slerp(r0, r1, k));
                ThirdPersonCamera.LendPointer();
                PlaceBubble();
                yield return null;
            }
            cam.transform.SetPositionAndRotation(from, r1);
            PlaceBubble();
        }

        // The focus blur: on, centred on <what> (a world point) and sharp out to the corners of <sharp> (what's being
        // looked at, and the bubble over it), or off (null).
        void Focus(Vector3? what, params RectTransform[] sharp)
        {
            var cam = Camera.main;
            var blur = FocusBlur.Of(cam);
            if (blur == null) return;
            if (!what.HasValue) { blur.Target = 0f; return; }
            var c = cam.WorldToViewportPoint(what.Value);
            float aspect = cam.aspect, reach = 0.2f;
            var corners = new Vector3[4];
            float bx0 = c.x, bx1 = c.x, by0 = c.y, by1 = c.y;
            foreach (var rt in sharp)
            {
                if (rt == null || !rt.gameObject.activeInHierarchy) continue;
                rt.GetWorldCorners(corners);
                foreach (var p in corners)
                {
                    var v = cam.WorldToViewportPoint(p);
                    bx0 = Mathf.Min(bx0, v.x); bx1 = Mathf.Max(bx1, v.x); by0 = Mathf.Min(by0, v.y); by1 = Mathf.Max(by1, v.y);
                }
            }
            c = new Vector3((bx0 + bx1) * 0.5f, (by0 + by1) * 0.5f, c.z);
            blur.Center = new Vector2(c.x, c.y);
            foreach (var rt in sharp)
            {
                if (rt == null || !rt.gameObject.activeInHierarchy) continue;
                rt.GetWorldCorners(corners);
                foreach (var p in corners)
                {
                    var v = cam.WorldToViewportPoint(p);
                    reach = Mathf.Max(reach, new Vector2((v.x - c.x) * aspect, v.y - c.y).magnitude);
                }
            }
            blur.Sharp = reach + 0.03f;
            blur.Target = 1f;
        }

        /// <summary>One frame's keys at the counter: sideways (-1, 1), up and down (-1, 1), open, back; and the thing the
        /// pointer's on, if it's on one of <paramref name="items"/> (its index, -1 none) and whether it clicked.</summary>
        struct CounterKeys { public int side, step, hover; public bool open, back, click, moved; }

        CounterKeys ReadCounter(IList<CounterItem> items)
        {
            ThirdPersonCamera.LendPointer(); // the pointer is the counter's
            KeeperCatchUp();
            PlaceBubble();
            var keys = new CounterKeys { hover = -1 };
            // His comm box up over the counter takes Space, Enter, the pad's A and a click (its skip keys): E still acts here.
            bool his = game.Comm != null && game.Comm.IsOpen && game.Comm.CurrentMode == CommBox.Mode.Screen;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            var mouse = Mouse.current;
            if (kb != null)
            {
                if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) keys.side--;
                if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) keys.side++;
                if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) keys.step--;
                if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) keys.step++;
                keys.open |= kb.eKey.wasPressedThisFrame || (!his && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame));
                keys.back |= kb.escapeKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame;
            }
            if (pad != null)
            {
                if (Buttons.NavLeft || pad.leftShoulder.wasPressedThisFrame) keys.side--; // (the d-pad or the stick, repeating)
                if (Buttons.NavRight || pad.rightShoulder.wasPressedThisFrame) keys.side++;
                if (Buttons.NavUp) keys.step--;
                if (Buttons.NavDown) keys.step++;
                keys.open |= (!his && pad.buttonSouth.wasPressedThisFrame) || pad.buttonWest.wasPressedThisFrame;
                keys.back |= pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame;
            }
            var pointer = Pointer.current; // (the mouse, or a finger on a phone: a tap on a thing picks and opens it)
            if (pointer != null && items != null && Camera.main != null)
            {
                var ray = Camera.main.ScreenPointToRay(pointer.position.ReadValue());
                if (Physics.Raycast(ray, out var hit, 4f))
                    for (int i = 0; i < items.Count; i++)
                        if (items[i] != null && hit.collider != null && hit.collider.gameObject == items[i].gameObject) { keys.hover = i; break; }
                keys.click = !his && pointer.press.wasPressedThisFrame;
                keys.moved = pointer.delta.ReadValue().sqrMagnitude > 0.5f; // (a pointer at rest doesn't undo A and D)
            }
            // A right click goes back, as Backspace does: with something opened as well as at the counter itself (Nov 29:
            // teammates found it worked at the counter, not once a thing was up close).
            if (mouse != null && mouse.rightButton.wasPressedThisFrame) keys.back = true;
            switch (testCounterKey)
            {
                case "left": keys.side--; break;
                case "right": keys.side++; break;
                case "up": keys.step--; break;
                case "down": keys.step++; break;
                case "open": keys.open = true; break;
                case "back": keys.back = true; break;
            }
            testCounterKey = null;
            return keys;
        }
    }
}
