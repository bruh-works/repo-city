using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity.Run
{
    // Shifting out from Dispatch (the user's Nov 26 amendments, items 1 and 3: story/Shift amendments 2026-11-26.md). Once a
    // choice is stamped at the counter and Vela's said her send-off, the camera takes a two-shot across the counter, side on
    // and waist up, with no blur. She reaches over the counter in this trip's gesture and asks if he's ready to shift. Shift
    // (RT) brings his hand to hers: green glyphs come off the touch, she counts it down, and on her last word the screen
    // glitches and fades to the city. Esc (B) backs out: she lowers her hand ("not yet"), nothing's taken, and he's at the
    // counter again. If he hasn't answered twelve seconds after she asks, she says so, once. The first deploy ever plays
    // all of it; after that, Shift works as soon as her hand is out, even while she's still saying her send-off.
    //   Gestures: one for every mission, a contract run's and a trip's taking turns, a lead's (RunDirector.ShiftGestures.cs).
    public partial class RunDirector
    {
        public enum Gesture { Handshake, Palm, FistBump, HighFive, Note, Token, Signal, Link, Clasp, Pinky, TwoHand, Thumbprint, LowFive, LeadCard }

        /// <summary>For tests and the web build's run test: Shift is pressed for him as soon as it takes (the scene plays).</summary>
        public static bool AutoShift;
        /// <summary>For tests: after the touch, hold it this long and then back out, with no countdown and no city (0 off).</summary>
        public static float RehearseTouch;
        /// <summary>For tests: where the scene is ("" not on; "reach", "ask", "touch", "count", "gone", "back").</summary>
        public string ShiftScene { get; private set; } = "";
        /// <summary>For tests: this scene's gesture, her ask and her countdown, and whether Shift takes now.</summary>
        public Gesture ShiftGesture { get; private set; }
        public string ShiftAsk { get; private set; } = "";
        public string ShiftCount { get; private set; } = "";
        public bool ShiftTakes { get; private set; }
        /// <summary>For tests: the hands (his, hers) and where they meet (world), while the scene's on.</summary>
        public HandReach HisHand { get; private set; }
        public HandReach HerHand { get; private set; }
        public Vector3 ShiftMeet { get; private set; }
        /// <summary>For tests: as if Shift (or Esc) were pressed in the scene this frame.</summary>
        public void ShiftScenePress(bool back = false) { if (back) testShiftBack = true; else testShiftGo = true; }
        /// <summary>For tests: as if Shift were held down (on) or let go (off), for a held shift.</summary>
        public void ShiftSceneHold(bool on) => testShiftHold = on;
        bool testShiftGo, testShiftBack, testShiftHold;
        // Her lines that take turns: palm to palm's countdown alternates, and an ask isn't said twice running.
        bool holdNext;

        /// <summary>How long after he lets her hand hang she says so (seconds).</summary>
        public const float ShiftWait = 12f;
        // In the kiosk's own frame: where he steps up to, where she stands, the two-shot's camera and its look, and the
        // hands' meeting point across the counter (a little to his right, clear of the travel globe in the middle).
        static readonly Vector3 HisSpot = new Vector3(-0.03f, 0f, 1.56f), HerSpot = new Vector3(-0.05f, 0.08f, 0.66f);
        static readonly Vector3 ShotFrom = new Vector3(-1.35f, 1.56f, 1.11f), ShotAt = new Vector3(0f, 1.4f, 1.11f);

        // This trip's gesture, her ask and her countdown: a story mission's own (a replay keeps it), a contract run's and a
        // trip's taking turns (never the one she gave last time, even in another session), a lead's card.
        Gesture PickGesture(bool firstEver, out string ask, out string count)
        {
            // (never the ask she used last time, even in another session: KeeperLast)
            string Either(string a, string b) => PickFresh("vela", "ask", new List<string> { a, b });
            string NowOrCount() => Random.value < 0.25f ? "vela.shift.go.count" : "vela.shift.go.now";
            string Story() { string c = holdNext ? "vela.shift.go.hold" : "vela.shift.go.count"; holdNext = !holdNext; return c; }
            if (dispatchTravel && trackedBefore != null) { ask = "vela.shift.ask.lead.1"; count = NowOrCount(); return Gesture.LeadCard; } // (a lead followed)
            if (dispatchTravel)
            {
                bool low = PickFresh("vela", "travel", new List<string> { "five", "low" }) == "low";
                ask = low ? "vela.shift.ask.low.1" : Either("vela.shift.ask.five.1", "vela.shift.ask.five.2");
                count = NowOrCount();
                return low ? Gesture.LowFive : Gesture.HighFive;
            }
            if (dispatchMission == null)
            {
                bool print = PickFresh("vela", "contract", new List<string> { "fist", "print" }) == "print";
                ask = print ? "vela.shift.ask.print.1" : Either("vela.shift.ask.fist.1", "vela.shift.ask.fist.2");
                count = NowOrCount();
                return print ? Gesture.Thumbprint : Gesture.FistBump;
            }
            switch (dispatchMission.id)
            {
                case "m1": ask = firstEver ? "vela.shift.ask.first" : "vela.shift.ask.sync.1"; count = "vela.shift.go.count"; return Gesture.Handshake;
                case "m2": ask = "vela.shift.ask.m2"; count = Story(); return Gesture.Note;
                case "m3": ask = "vela.shift.ask.m3"; count = Story(); return Gesture.Token;
                case "m4": ask = "vela.shift.ask.m4"; count = Story(); return Gesture.Signal;
                case "m5": ask = "vela.shift.ask.m5"; count = Story(); return Gesture.Link;
                case "m6": ask = "vela.shift.ask.m6"; count = Story(); return Gesture.Clasp;
                case "m7": ask = "vela.shift.ask.m7"; count = Story(); return Gesture.Pinky;
                case "m8": ask = "vela.shift.ask.last"; count = "vela.shift.go.count"; return Gesture.TwoHand;
            }
            ask = Either("vela.shift.ask.sync.1", "vela.shift.ask.sync.2");
            count = Story();
            return Gesture.Palm;
        }

        /// <summary>How long a line of hers takes: its recording, or a reading pace for one not recorded yet.</summary>
        static float SayTime(string id, string text)
        {
            var clip = VoiceLines.Load(VoiceLines.KeyFor(id, text));
            if (clip != null) return clip.length;
            int words = string.IsNullOrEmpty(text) ? 0 : text.Split(' ').Length;
            return 0.4f + words * 0.36f;
        }

        // The scene, from the stamp to the black (done(true): go; done(false): not yet, and he's at the counter again).
        IEnumerator ShiftOut(Kiosk k, System.Action<bool> done)
        {
            var keeper = k.Keeper;
            var vela = keeper != null ? keeper.Character : null;
            var player = game.Player;
            var me = player.character;
            HerHand = HandReach.For(vela);
            HisHand = HandReach.For(me);
            if (HerHand == null || HisHand == null || !HerHand.Ready || !HisHand.Ready) { done(true); yield break; } // no scene: off as before
            bool firstEver = Store.Data.nextRunId <= 1 && !dispatchTravel && dispatchMission != null && dispatchMission.id == "m1";
            ShiftGesture = PickGesture(firstEver, out string ask, out string count);
            // (palm to palm where a shift's parts are missing: mission 8's needs her left arm, every ask its words)
            if (ShiftGesture == Gesture.TwoHand && !HerHand.Left.Ready) ShiftGesture = Gesture.Handshake;
            if (!StoryLines.Has(ask)) { ShiftGesture = Gesture.Palm; ask = "vela.shift.ask.sync.1"; }
            bool hold = Holds(ShiftGesture);
            ShiftAsk = ask;
            ShiftCount = count;
            string city = dispatchChosen != null ? dispatchChosen.name : "the city";
            testShiftGo = testShiftBack = false;
            game.Music?.Prefetch(dispatchChosen?.slug); // (the city's own music starts loading now)
            ShiftScene = "reach";
            ShiftTakes = false;
            game.Comm?.Interrupt(); // (nothing of his over hers)

            // The two-shot (a cut to their side: the counter's view is from his eyes): he steps up to the counter, and she
            // comes to its edge.
            var kt = k.transform;
            var standAt = player.transform.position;
            var standRot = player.transform.rotation;
            player.Posed = true;
            keeper.PoseAt = HerSpot;
            Focus(null);
            hud.SetPrompt("");
            yield return CameraTo(kt.TransformPoint(ShotFrom), kt.TransformPoint(ShotAt), 0f);
            me.SetShown(true);
            ShowCounterThings(false); // (the counter's things are for its close-ups: the hands meet over a clear counter)
            BubbleAt(BubbleSpot(k), BubbleScaleShot);
            var stepTo = kt.TransformPoint(HisSpot);
            stepTo.y = standAt.y;
            yield return StepTo(player, stepTo, Quaternion.LookRotation(-k.Facing), 0.6f);
            // She's at the counter's edge, turned to him and stood up from any work she was at, before anything's aimed from
            // where she is: her hands' rest, her lean, where their hands meet (Nov 28: once the meeting point was taken from
            // her shoulder while she was still on one knee over a fix, and her hand stopped short of his). At the counter
            // already, she's there before he's stepped up; from the far end of the kiosk it's about two and a half seconds.
            for (float t = 0f; t < 4f && !keeper.PoseSettled; t += Time.deltaTime) yield return null;

            // Hands on the counter (the Nov 26 evening playtest: he looked to be walking on the spot, hands at his sides):
            // his left on his side of it and his right too till it reaches for hers; her left on her side.
            HisHand.LeanAxis = player.transform.right;
            HerHand.LeanAxis = keeper.transform.right;
            HisHand.Lean = RestLean;
            RestHands(k);

            // Where their hands meet: midway between their right shoulders (each leaning in over the counter as they reach),
            // at this gesture's height (as high as both can reach, for a high five; over the counter for the rest), and her
            // hand out over the counter to it.
            float lean = LeanFor(ShiftGesture);
            HerHand.Lean = lean;
            var meet = Meet(k, lean);
            ShiftMeet = meet;
            MakeProps(k);
            orderSlide = 0f;
            Aim(k, meet, 1f, 0f);
            var pose = HisPose(ShiftGesture);
            HerHand.HandPose = HerPose(ShiftGesture);
            HerHand.Rate = 2.2f;
            HerHand.Goal = 1f;
            // (the work order slid over as her hand goes out)
            for (float t = 0f; t < 0.6f; t += Time.deltaTime) { orderSlide = t / 0.6f; Aim(k, meet, 1f, 0f); PlaceBubble(); yield return null; }
            orderSlide = 1f;

            // Her ask once her send-off's said; Shift takes once her hand's out (on the first deploy ever, once she's asked).
            ShiftScene = "ask";
            float askedAt = -1f, askTime = 0f, held = 0f, his = 1f;
            bool waited = false, go = false;
            while (true)
            {
                KeeperCatchUp();
                PlaceBubble();
                Aim(k, meet, his, Mathf.Sin(Time.time * 1.6f) * 0.006f); // (her hand, held out, not quite still; his on the counter till he reaches)
                bool herTurn = keeper.Speaking || keeperNext != null;
                if (askedAt < 0f && !herTurn)
                {
                    KeeperSay(ask);
                    askedAt = Time.time;
                    askTime = SayTime(ask, StoryLines.Get(ask));
                }
                ShiftTakes = HerHand.Weight > 0.9f && (!firstEver || (askedAt >= 0f && Time.time - askedAt >= askTime));
                hud.SetPrompt(ShiftTakes ? $"{(hold ? $"Hold {Buttons.Shift}" : Buttons.Shift)}  SHIFT TO {city.ToUpperInvariant()}   {Buttons.KioskBack} not yet" : $"{Buttons.KioskBack} not yet");
                var kb = Keyboard.current;
                var pad = Gamepad.current;
                bool back = testShiftBack || (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)) ||
                            (pad != null && pad.buttonEast.wasPressedThisFrame);
                bool shift = testShiftGo || AutoShift || (kb != null && kb.shiftKey.wasPressedThisFrame) || (pad != null && pad.rightTrigger.wasPressedThisFrame);
                bool down = testShiftHold || AutoShift || (kb != null && kb.shiftKey.isPressed) || (pad != null && pad.rightTrigger.isPressed);
                testShiftGo = testShiftBack = false;
                if (back) break;
                if (hold)
                {
                    // Held: his hand comes to hers over the first half second while the bar by their hands fills; let go
                    // early, and it goes back to the counter and the bar empties (nothing lost).
                    held = ShiftTakes && down ? Mathf.Min(HoldSeconds, held + Time.deltaTime) : Mathf.Max(0f, held - Time.deltaTime * 2f);
                    his = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(held / 0.5f));
                    HisHand.HandPose = held > 0f ? pose : HandReach.Pose.Flat;
                    HisHand.Lean = Mathf.Lerp(RestLean, lean, 1f - his);
                    HoldBar(meet, held / HoldSeconds);
                    if (held >= HoldSeconds) { go = true; break; }
                }
                else if (shift && ShiftTakes) { go = true; break; }
                if (askedAt >= 0f && !waited && Time.time - askedAt >= ShiftWait)
                {
                    waited = true;
                    KeeperSay("vela.shift.wait");
                }
                yield return null;
            }

            // Not yet (or a test's rehearsal over): their hands come off the counter and down, then it's his eyes at the counter
            // again, where he stood. (<paramref name="his"/>: where his right hand is, 1 on the counter, 0 at hers.)
            IEnumerator BackOut(bool say, float hisAt)
            {
                ShiftScene = "back";
                hud.SetPrompt("");
                HoldBar(meet, 0f);
                HerHand.Goal = HisHand.Goal = HisHand.Left.Goal = HerHand.Left.Goal = 0f;
                HerHand.Lean = HisHand.Lean = 0f;
                if (say) KeeperSay("vela.shift.cancel");
                for (float t = 0f; t < 0.6f; t += Time.deltaTime) { Aim(k, meet, hisAt, 0f); PlaceBubble(); yield return null; }
                ClearProps();
                me.SetShown(false);
                ShowCounterThings(true);
                player.Posed = false;
                player.Teleport(standAt, standRot);
                keeper.PoseAt = null;
                HerHand.Release();
                HisHand.Release();
                CounterView(k, out var from, out var look);
                yield return CameraTo(from, look, 0f);
                BubbleAt(BubbleSpot(k), BubbleScaleCounter);
                ShiftScene = "";
                done(false);
            }
            if (!go) { yield return BackOut(true, his); yield break; }

            // His hand off the counter to hers (a held shift's is there already), leaning in as it goes.
            ShiftScene = "touch";
            hud.SetPrompt("");
            HoldBar(meet, 0f);
            ShiftTakes = false;
            HisHand.Lean = lean;
            HisHand.HandPose = pose;
            if (!hold)
                for (float t = 0f; t < 0.5f; t += Time.deltaTime) { Aim(k, meet, 1f - Mathf.SmoothStep(0f, 1f, t / 0.5f), 0f); PlaceBubble(); yield return null; }
            Aim(k, meet, 0f, 0f);
            var flow = TouchEffects(k, meet);
            if (RehearseTouch > 0f)
            {
                // (a test's look at the touch: held, then backed out of with nothing said)
                ShiftScene = "touch";
                for (float t = 0f; t < RehearseTouch; t += Time.deltaTime) { leftCover = Mathf.Clamp01((t - 0.3f) / 0.4f); Aim(k, meet, 0f, GestureMotion(t)); PlaceBubble(); yield return null; }
                if (flow != null) Destroy(flow.gameObject);
                yield return BackOut(false, 0f);
                yield break;
            }

            // Her countdown; the gesture plays under it, and on its last word the screen glitches and goes black.
            ShiftScene = "count";
            KeeperSay(count);
            float countTime = Mathf.Max(0.8f, SayTime(count, StoryLines.Get(count)) - 0.2f);
            for (float t = 0f; t < countTime; t += Time.deltaTime)
            {
                leftCover = Mathf.Clamp01((t - 0.3f) / 0.4f); // (mission 8: her left hand over both, once they've shaken)
                Aim(k, meet, 0f, GestureMotion(t));
                PlaceBubble();
                yield return null;
            }
            game.Music?.Sting($"shift.{dispatchChosen?.slug}"); // (-ty SHIFT, into the city's key)
            for (float t = 0f; t < 0.45f; t += GameClock.UnscaledDelta)
            {
                Aim(k, meet, 0f, GestureMotion(countTime + t));
                SetGlitch(Mathf.Lerp(0.55f, 0.2f, t / 0.45f));
                hud.Fade = t / 0.45f;
                yield return null;
            }
            hud.Fade = 1f;
            SetGlitch(0f);
            // Under the black: as they were (he's off to the city from here; if it doesn't load, he's where he stood).
            if (flow != null) Destroy(flow.gameObject);
            ClearProps();
            HerHand.Release();
            HisHand.Release();
            ShowCounterThings(true);
            player.Posed = false;
            player.Teleport(standAt, standRot);
            keeper.PoseAt = null;
            ShiftScene = "gone";
            done(true);
        }

        void ShowCounterThings(bool on)
        {
            if (dispatchItems == null) return;
            foreach (var thing in dispatchItems) if (thing != null) thing.gameObject.SetActive(on);
        }

        // The hands' meeting point (world): midway between the two right shoulders, across the counter; high for a high five
        // (as high as both arms reach, up to 20 cm over the shoulders), else over the counter, never past either's reach.
        Vector3 Meet(Kiosk k, float lean)
        {
            // (the shoulders as they'll be, leaning in <lean> degrees: his toward her, hers toward him; from as far as each
            // leans now)
            Vector3 a = HisHand.Shoulder - k.Facing * (HisHand.LeanReach(lean) - HisHand.LeanReach(HisHand.LeanNow));
            Vector3 b = HerHand.Shoulder + k.Facing * (HerHand.LeanReach(lean) - HerHand.LeanReach(HerHand.LeanNow));
            var mid = (a + b) * 0.5f;
            float half = new Vector2(a.x - b.x, a.z - b.z).magnitude * 0.5f;
            float reach = Mathf.Min(HisHand.Length, HerHand.Length) * 0.86f; // (well inside both arms: a hand at full stretch looks stiff)
            float rise = Mathf.Sqrt(Mathf.Max(0f, reach * reach - half * half)); // the farthest up or down from the shoulders
            float shoulders = Mathf.Max(a.y, b.y);
            float y = ShiftGesture == Gesture.HighFive ? shoulders + Mathf.Min(0.2f, rise)
                    : k.transform.position.y + Kiosk.CounterHeight + 0.06f + MeetLift(ShiftGesture);
            y = Mathf.Clamp(y, shoulders - rise, shoulders + rise);
            return new Vector3(mid.x, y, mid.z);
        }

        /// <summary>Her bubble's size in the two-shot (canvas pixels to metres): the camera's nearer than at the counter.</summary>
        public const float BubbleScaleShot = 0.0006f;

        // The gesture's own motion at time t after the touch (metres, along its way): a handshake's two shakes, a fist
        // bump's bump and spring back, a high five's slap and recoil; palm to palm holds still.
        float GestureMotion(float t)
        {
            switch (ShiftGesture)
            {
                case Gesture.Handshake: return t < 1.1f ? Mathf.Sin(t * Mathf.PI * 2f * 1.8f) * 0.035f * (1f - t / 1.1f) : 0f;
                case Gesture.FistBump: return t < 0.35f ? -0.05f * Mathf.Sin(t / 0.35f * Mathf.PI) : 0f;
                case Gesture.HighFive: return t < 0.3f ? -0.06f * Mathf.Sin(t / 0.3f * Mathf.PI) : 0f;
                case Gesture.LowFive: return t < 0.3f ? -0.05f * Mathf.Sin(t / 0.3f * Mathf.PI) : 0f;
                case Gesture.TwoHand: return t < 1.1f ? Mathf.Sin(t * Mathf.PI * 2f * 1.8f) * 0.03f * (1f - t / 1.1f) : 0f;
                case Gesture.Link: return -0.02f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.4f)); // (pulled tight, and held)
                default: return 0f;
            }
        }

        // Both hands' targets this frame: hers offered at the meeting point, his on its way there from its rest on the counter
        // (<paramref name="his"/> how far he still has to come: 1 at rest, 0 at hers, with a small lift between), both moved
        // by the gesture's motion (<paramref name="motion"/>: a handshake's up and down, the others' bump back toward each
        // one's own side).
        void Aim(Kiosk k, Vector3 meet, float his, float motion)
        {
            var toHim = k.Facing;      // across the counter, from her to him
            var side = k.transform.right; // the kiosk's own right (his left, her right)
            var up = Vector3.up;
            switch (ShiftGesture)
            {
                case Gesture.Handshake:
                {
                    // Thumbs up, palms facing: his toward his left, hers toward hers; hers on his palm's side.
                    var shake = up * motion;
                    Set(HisHand.Right, meet - side * 0.016f + shake, -toHim, side, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand.Right, meet + side * 0.016f + shake, toHim, -side, -up + side * 0.6f - toHim * 0.3f);
                    break;
                }
                case Gesture.Palm:
                {
                    // Her palm up over the counter, his laid flat on it.
                    Set(HisHand.Right, meet + up * 0.018f, -toHim, -up, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand.Right, meet - up * 0.018f, toHim, up, -up + side * 0.6f - toHim * 0.3f);
                    break;
                }
                case Gesture.FistBump:
                {
                    // Knuckles to knuckles, palms down: each palm's middle 6 cm behind its fist's front.
                    var back = motion; // (negative: both spring back)
                    Set(HisHand.Right, meet + toHim * (0.06f - back), -toHim, -up, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand.Right, meet - toHim * (0.06f - back), toHim, -up, -up + side * 0.6f - toHim * 0.3f);
                    break;
                }
                case Gesture.TwoHand:
                {
                    // The handshake; then her left hand over both (from its rest on the counter, as leftCover goes 0 to 1).
                    var shake = up * motion;
                    Set(HisHand.Right, meet - side * 0.016f + shake, -toHim, side, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand.Right, meet + side * 0.016f + shake, toHim, -side, -up + side * 0.6f - toHim * 0.3f);
                    if (HerHand.Left.Ready && herLeftRest.set)
                    {
                        float c = Mathf.SmoothStep(0f, 1f, leftCover);
                        var over = meet + up * 0.07f + shake;
                        Set(HerHand.Left, Vector3.Lerp(herLeftRest.target, over, c) + up * (Mathf.Sin(c * Mathf.PI) * 0.05f),
                            Vector3.Slerp(herLeftRest.fingers, toHim, c), -up, Vector3.Slerp(herLeftRest.elbow, (-up - side * 0.6f - toHim * 0.3f).normalized, c));
                        HerHand.Left.HandPose = c > 0.5f ? HandReach.Pose.Grip : HandReach.Pose.Flat;
                    }
                    break;
                }
                case Gesture.LowFive:
                {
                    // Down low: her palm up just over the counter, his slapped down onto it and off.
                    Set(HisHand.Right, meet + up * (0.018f - motion), -toHim, -up, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand.Right, meet - up * 0.018f, toHim, up, -up + side * 0.6f - toHim * 0.3f);
                    break;
                }
                case Gesture.Signal:
                {
                    // Index fingertips together (each tip just its own side of the meeting point), palms down.
                    Set(HisHand.Right, HisHand.Right.PalmForTip(meet + toHim * 0.008f, -toHim, -up), -toHim, -up, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand.Right, HerHand.Right.PalmForTip(meet - toHim * 0.008f, toHim, -up), toHim, -up, -up + side * 0.6f - toHim * 0.3f);
                    break;
                }
                case Gesture.Note:
                case Gesture.LeadCard:
                case Gesture.Token:
                {
                    // Each pinching an end of the note or card, or a half of the token, out over the counter, palms down.
                    float half = ShiftGesture == Gesture.Note ? NoteLong * 0.5f : ShiftGesture == Gesture.LeadCard ? CardLong * 0.5f : TokenRadius;
                    Set(HisHand.Right, meet + toHim * (half - 0.01f + PinchAhead(HisHand.Right)) + up * 0.025f, -toHim, -up, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand.Right, meet - toHim * (half - 0.01f + PinchAhead(HerHand.Right)) + up * 0.025f, toHim, -up, -up + side * 0.6f - toHim * 0.3f);
                    break;
                }
                case Gesture.Link:
                {
                    // Fingers hooked like two links of a chain, his palm up, hers down, pulled tight (motion: apart).
                    Set(HisHand.Right, meet + toHim * (0.045f - motion) - up * 0.02f, -toHim, up, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand.Right, meet - toHim * (0.045f - motion) + up * 0.02f, toHim, -up, -up + side * 0.6f - toHim * 0.3f);
                    break;
                }
                case Gesture.Clasp:
                {
                    // Each gripping the other's forearm just past the hand: thumbs up, palms facing, side by side as in a
                    // handshake (leaning further in for it: LeanFor).
                    Set(HisHand.Right, meet - toHim * 0.065f - side * 0.035f, -toHim, side, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand.Right, meet + toHim * 0.065f + side * 0.035f, toHim, -side, -up + side * 0.6f - toHim * 0.3f);
                    break;
                }
                case Gesture.Pinky:
                {
                    // Fists, thumbs up, the little fingers hooked under them.
                    Set(HisHand.Right, meet + toHim * 0.03f - side * 0.02f + up * 0.03f, -toHim, side, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand.Right, meet - toHim * 0.03f + side * 0.02f + up * 0.03f, toHim, -side, -up + side * 0.6f - toHim * 0.3f);
                    break;
                }
                case Gesture.Thumbprint:
                {
                    // Her hand flat on the work order as she slides it over; his thumb pressed to it, the hand turned thumb down.
                    var order = OrderAt(k, meet);
                    Set(HerHand.Right, order - toHim * 0.07f + up * 0.02f, toHim, -up, -up + side * 0.6f - toHim * 0.3f);
                    Set(HisHand.Right, meet + toHim * 0.03f + up * 0.075f - side * 0.01f, -toHim, -side, -up - side * 0.6f + toHim * 0.3f);
                    break;
                }
                default:
                {
                    // Up high, fingers up and a little toward each other, palm to palm.
                    var hisFingers = (up - toHim * 0.25f).normalized;
                    var herFingers = (up + toHim * 0.25f).normalized;
                    var recoil = motion; // (negative: both bounce back)
                    Set(HisHand.Right, meet + toHim * (0.016f - recoil), hisFingers, -toHim, -side - up * 0.5f + toHim * 0.2f);
                    Set(HerHand.Right, meet - toHim * (0.016f - recoil), herFingers, toHim, side - up * 0.5f - toHim * 0.2f);
                    break;
                }
            }
            // His, from its rest on the counter (lifted a little on the way, not dragged across it).
            float u = Mathf.Clamp01(his);
            if (u > 0f && hisRest.set)
            {
                var h = HisHand.Right;
                h.Target = Vector3.Lerp(h.Target, hisRest.target, u) + up * (Mathf.Sin(u * Mathf.PI) * 0.06f);
                h.FingerDir = Vector3.Slerp(h.FingerDir.normalized, hisRest.fingers, u);
                h.PalmFacing = Vector3.Slerp(h.PalmFacing.normalized, hisRest.facing, u);
                h.Elbow = Vector3.Slerp(h.Elbow.normalized, hisRest.elbow, u);
            }
            PlaceProps(k, meet, his, 1f - u);
        }

        static void Set(HandReach.Arm hand, Vector3 palm, Vector3 fingers, Vector3 facing, Vector3 elbow)
        {
            hand.Target = palm;
            hand.FingerDir = fingers;
            hand.PalmFacing = facing;
            hand.Elbow = elbow;
        }

        /// <summary>How far he leans in with his hands resting on the counter (degrees); he leans further as he reaches.</summary>
        public const float RestLean = 4f;

        // A hand resting flat on the counter: where its palm's middle goes, the way its fingers point and its palm faces, and
        // the way its elbow bends.
        struct HandRest { public Vector3 target, fingers, facing, elbow; public bool set; }
        HandRest hisRest;

        /// <summary>For tests: the counter's top surface (world height), under the resting hands.</summary>
        public float CounterTopY { get; private set; }

        // Both of his hands and her left on the counter (eased in as they come to it): his right waits there till Shift.
        void RestHands(Kiosk k)
        {
            var side = k.transform.right; // (his left, her right)
            CounterTopY = k.transform.TransformPoint(new Vector3(0f, Kiosk.CounterHeight + 0.06f, 0f)).y;
            hisRest = RestOn(k, HisHand.Right, true, -side);
            Rest(HisHand.Right, hisRest);
            if (HisHand.Left.Ready) Rest(HisHand.Left, RestOn(k, HisHand.Left, true, side));
            herLeftRest = HerHand.Left.Ready ? RestOn(k, HerHand.Left, false, -side) : default;
            if (HerHand.Left.Ready) Rest(HerHand.Left, herLeftRest);
        }

        static void Rest(HandReach.Arm arm, HandRest rest)
        {
            Set(arm, rest.target, rest.fingers, rest.facing, rest.elbow);
            arm.HandPose = HandReach.Pose.Flat;
            arm.Rate = 3f;
            arm.Goal = 1f;
        }

        // A hand flat on the counter's top just in front of its shoulder, a little out from it, the elbow bent (about 55% of
        // the arm from the shoulder, at most 25 cm out in front: a hand at rest, not reaching): between 6 cm in from the
        // counter's edge on its side and the counter's middle.
        HandRest RestOn(Kiosk k, HandReach.Arm arm, bool his, Vector3 outward)
        {
            var kt = k.transform;
            var s = kt.InverseTransformPoint(arm.Shoulder);
            float y = Kiosk.CounterHeight + 0.06f + 0.022f; // (the top's surface, and the palm's middle just over it)
            float near = his ? Kiosk.Depth * 0.5f + 0.05f : Kiosk.Depth * 0.5f - 0.49f, mid = Kiosk.Depth * 0.5f - 0.22f;
            float v = Mathf.Max(0f, s.y - y), want = arm.Length * 0.55f;
            float h = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0f, want * want - v * v)), 0.05f, 0.25f);
            float z = his ? Mathf.Clamp(s.z - h, mid, near) : Mathf.Clamp(s.z + h, near, mid);
            float x = s.x + kt.InverseTransformDirection(outward).x * 0.05f;
            var up = Vector3.up;
            var toward = his ? -k.Facing : k.Facing; // (across the counter, the way he or she faces)
            return new HandRest
            {
                target = kt.TransformPoint(new Vector3(x, y, z)),
                fingers = (toward - outward * 0.25f).normalized,
                facing = -up,
                elbow = (-up * 0.6f - toward * 0.5f + outward * 0.5f).normalized,
                set = true,
            };
        }

        // Him walking a step or two to <paramref name="to"/> (posed: the scene moves him; his legs go at the step's pace,
        // then stand still).
        IEnumerator StepTo(PlayerController player, Vector3 to, Quaternion facing, float seconds)
        {
            var from = player.transform.position;
            var turn = player.transform.rotation;
            float dist = (to - from).magnitude;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                player.transform.SetPositionAndRotation(Vector3.Lerp(from, to, k), Quaternion.Slerp(turn, facing, k));
                player.PoseSpeed = dist > 0.05f ? dist / seconds : 0f;
                yield return null;
            }
            player.transform.SetPositionAndRotation(to, facing);
            player.PoseSpeed = 0f;
        }
    }
}
