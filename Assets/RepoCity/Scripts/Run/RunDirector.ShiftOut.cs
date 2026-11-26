using System.Collections;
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
    //   Gestures: a handshake for the first deploy ever and for mission 8; palm to palm for the other story missions; a fist
    //   bump for a contract run; a high five for a trip or a lead.
    public partial class RunDirector
    {
        public enum Gesture { Handshake, Palm, FistBump, HighFive }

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
        bool testShiftGo, testShiftBack;
        // Her lines that take turns: palm to palm's countdown alternates, and an ask isn't said twice running.
        bool holdNext;
        string lastShiftAsk = "";

        /// <summary>How long after he lets her hand hang she says so (seconds).</summary>
        public const float ShiftWait = 12f;
        // In the kiosk's own frame: where he steps up to, where she stands, the two-shot's camera and its look, and the
        // hands' meeting point across the counter (a little to his right, clear of the travel globe in the middle).
        static readonly Vector3 HisSpot = new Vector3(-0.03f, 0f, 1.56f), HerSpot = new Vector3(-0.05f, 0.08f, 0.66f);
        static readonly Vector3 ShotFrom = new Vector3(-1.35f, 1.56f, 1.11f), ShotAt = new Vector3(0f, 1.4f, 1.11f);

        // This trip's gesture, her ask and her countdown.
        Gesture PickGesture(bool firstEver, out string ask, out string count)
        {
            string Either(string a, string b)
            {
                string pick = lastShiftAsk == a ? b : lastShiftAsk == b ? a : (Random.value < 0.5f ? a : b);
                lastShiftAsk = pick;
                return pick;
            }
            string NowOrCount() => Random.value < 0.25f ? "vela.shift.go.count" : "vela.shift.go.now";
            if (dispatchTravel) { ask = Either("vela.shift.ask.five.1", "vela.shift.ask.five.2"); count = NowOrCount(); return Gesture.HighFive; }
            if (dispatchMission == null) { ask = Either("vela.shift.ask.fist.1", "vela.shift.ask.fist.2"); count = NowOrCount(); return Gesture.FistBump; }
            if (firstEver) { ask = "vela.shift.ask.first"; count = "vela.shift.go.count"; return Gesture.Handshake; }
            if (dispatchMission.id == "m8") { ask = "vela.shift.ask.last"; count = "vela.shift.go.count"; return Gesture.Handshake; }
            ask = Either("vela.shift.ask.sync.1", "vela.shift.ask.sync.2");
            count = holdNext ? "vela.shift.go.hold" : "vela.shift.go.count";
            holdNext = !holdNext;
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
            yield return StepTo(player, me, stepTo, Quaternion.LookRotation(-k.Facing), 0.6f);
            for (float t = 0f; t < 1f && !keeper.Posed; t += Time.deltaTime) yield return null;

            // Where their hands meet: midway between their right shoulders (each leaning in over the counter as they reach),
            // at this gesture's height (as high as both can reach, for a high five; over the counter for the rest), and her
            // hand out over the counter to it.
            HisHand.Lean = HerHand.Lean = ShiftGesture == Gesture.HighFive ? 8f : 15f;
            HisHand.LeanAxis = player.transform.right;
            HerHand.LeanAxis = keeper.transform.right;
            var meet = Meet(k);
            ShiftMeet = meet;
            Aim(k, meet, 0f, 0f);
            HerHand.HandPose = HisHand.HandPose = ShiftGesture == Gesture.FistBump ? HandReach.Pose.Fist : ShiftGesture == Gesture.Handshake ? HandReach.Pose.Grip : HandReach.Pose.Flat;
            HerHand.Rate = 2.2f;
            HerHand.Goal = 1f;
            for (float t = 0f; t < 0.5f; t += Time.deltaTime) { Aim(k, meet, 0f, 0f); PlaceBubble(); yield return null; }

            // Her ask once her send-off's said; Shift takes once her hand's out (on the first deploy ever, once she's asked).
            ShiftScene = "ask";
            float askedAt = -1f, askTime = 0f;
            bool waited = false, go = false;
            while (true)
            {
                KeeperCatchUp();
                PlaceBubble();
                Aim(k, meet, 0f, Mathf.Sin(Time.time * 1.6f) * 0.006f); // (her hand, held out, not quite still)
                bool herTurn = keeper.Speaking || keeperNext != null;
                if (askedAt < 0f && !herTurn)
                {
                    KeeperSay(ask);
                    askedAt = Time.time;
                    askTime = SayTime(ask, StoryLines.Get(ask));
                }
                ShiftTakes = HerHand.Weight > 0.9f && (!firstEver || (askedAt >= 0f && Time.time - askedAt >= askTime));
                hud.SetPrompt(ShiftTakes ? $"Shift  SHIFT TO {city.ToUpperInvariant()}   Esc not yet" : "Esc not yet");
                var kb = Keyboard.current;
                var pad = Gamepad.current;
                bool back = testShiftBack || (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)) ||
                            (pad != null && pad.buttonEast.wasPressedThisFrame);
                bool shift = testShiftGo || AutoShift || (kb != null && kb.shiftKey.wasPressedThisFrame) || (pad != null && pad.rightTrigger.wasPressedThisFrame);
                testShiftGo = testShiftBack = false;
                if (back) break;
                if (shift && ShiftTakes) { go = true; break; }
                if (askedAt >= 0f && !waited && Time.time - askedAt >= ShiftWait)
                {
                    waited = true;
                    KeeperSay("vela.shift.wait");
                }
                yield return null;
            }

            // Not yet (or a test's rehearsal over): her hand comes down, then it's his eyes at the counter again, where he stood.
            IEnumerator BackOut(bool say)
            {
                ShiftScene = "back";
                hud.SetPrompt("");
                HerHand.Goal = HisHand.Goal = 0f;
                if (say) KeeperSay("vela.shift.cancel");
                for (float t = 0f; t < 0.6f; t += Time.deltaTime) { Aim(k, meet, 0f, 0f); PlaceBubble(); yield return null; }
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
            if (!go) { yield return BackOut(true); yield break; }

            // His hand to hers.
            ShiftScene = "touch";
            hud.SetPrompt("");
            ShiftTakes = false;
            HisHand.Rate = 2.4f;
            HisHand.Goal = 1f;
            for (float t = 0f; t < 0.5f && HisHand.Weight < 0.98f; t += Time.deltaTime) { Aim(k, meet, 1f - HisHand.Weight, 0f); PlaceBubble(); yield return null; }
            Aim(k, meet, 0f, 0f);
            var green = new Color(0.25f, 1.6f, 0.55f);
            CodeSparks.Make(meet, green, game.codeParticles, ShiftGesture == Gesture.HighFive ? 90 : 60);
            GameSounds.Play("toggle", 0.5f);
            var flow = ShiftGesture == Gesture.Palm ? CodeSparks.Make(meet, green, game.codeParticles, 70, stream: true) : null;
            if (RehearseTouch > 0f)
            {
                // (a test's look at the touch: held, then backed out of with nothing said)
                ShiftScene = "touch";
                for (float t = 0f; t < RehearseTouch; t += Time.deltaTime) { Aim(k, meet, 0f, GestureMotion(t)); PlaceBubble(); yield return null; }
                if (flow != null) Destroy(flow.gameObject);
                yield return BackOut(false);
                yield break;
            }

            // Her countdown; the gesture plays under it, and on its last word the screen glitches and goes black.
            ShiftScene = "count";
            KeeperSay(count);
            float countTime = Mathf.Max(0.8f, SayTime(count, StoryLines.Get(count)) - 0.2f);
            for (float t = 0f; t < countTime; t += Time.deltaTime)
            {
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
        Vector3 Meet(Kiosk k)
        {
            // (the shoulders as they'll be, leaning in: his toward her, hers toward him)
            Vector3 a = HisHand.Shoulder - k.Facing * HisHand.LeanReach(HisHand.Lean), b = HerHand.Shoulder + k.Facing * HerHand.LeanReach(HerHand.Lean);
            var mid = (a + b) * 0.5f;
            float half = new Vector2(a.x - b.x, a.z - b.z).magnitude * 0.5f;
            float reach = Mathf.Min(HisHand.Length, HerHand.Length) * 0.86f; // (well inside both arms: a hand at full stretch looks stiff)
            float rise = Mathf.Sqrt(Mathf.Max(0f, reach * reach - half * half)); // the farthest up or down from the shoulders
            float shoulders = Mathf.Max(a.y, b.y);
            float y = ShiftGesture == Gesture.HighFive ? shoulders + Mathf.Min(0.2f, rise)
                    : k.transform.position.y + Kiosk.CounterHeight + (ShiftGesture == Gesture.FistBump ? 0.17f : 0.15f);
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
                default: return 0f;
            }
        }

        // Both hands' targets this frame: hers offered at the meeting point, his coming to it (<paramref name="his"/> how far
        // he still has to come, 0..1), both moved by the gesture's motion (<paramref name="motion"/>: a handshake's up and
        // down, the others' bump back toward each one's own side).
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
                    Set(HisHand, meet - side * 0.016f + shake + toHim * (0.16f * his) - up * (0.08f * his), -toHim, side, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand, meet + side * 0.016f + shake, toHim, -side, -up + side * 0.6f - toHim * 0.3f);
                    break;
                }
                case Gesture.Palm:
                {
                    // Her palm up over the counter, his laid flat on it.
                    Set(HisHand, meet + up * (0.018f + 0.12f * his) + toHim * (0.1f * his), -toHim, -up, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand, meet - up * 0.018f, toHim, up, -up + side * 0.6f - toHim * 0.3f);
                    break;
                }
                case Gesture.FistBump:
                {
                    // Knuckles to knuckles, palms down: each palm's middle 6 cm behind its fist's front.
                    var back = motion; // (negative: both spring back)
                    Set(HisHand, meet + toHim * (0.06f + 0.16f * his - back), -toHim, -up, -up - side * 0.6f + toHim * 0.3f);
                    Set(HerHand, meet - toHim * (0.06f - back), toHim, -up, -up + side * 0.6f - toHim * 0.3f);
                    break;
                }
                default:
                {
                    // Up high, fingers up and a little toward each other, palm to palm.
                    var hisFingers = (up - toHim * 0.25f).normalized;
                    var herFingers = (up + toHim * 0.25f).normalized;
                    var recoil = motion; // (negative: both bounce back)
                    Set(HisHand, meet + toHim * (0.016f + 0.2f * his - recoil) - up * (0.25f * his), hisFingers, -toHim, -side - up * 0.5f + toHim * 0.2f);
                    Set(HerHand, meet - toHim * (0.016f - recoil), herFingers, toHim, side - up * 0.5f - toHim * 0.2f);
                    break;
                }
            }
        }

        static void Set(HandReach hand, Vector3 palm, Vector3 fingers, Vector3 facing, Vector3 elbow)
        {
            hand.Target = palm;
            hand.FingerDir = fingers;
            hand.PalmFacing = facing;
            hand.Elbow = elbow;
        }

        // Him walking a step or two to <paramref name="to"/> (posed: the scene moves him and his legs).
        IEnumerator StepTo(PlayerController player, CodeCharacter body, Vector3 to, Quaternion facing, float seconds)
        {
            var from = player.transform.position;
            var turn = player.transform.rotation;
            float dist = (to - from).magnitude;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                player.transform.SetPositionAndRotation(Vector3.Lerp(from, to, k), Quaternion.Slerp(turn, facing, k));
                body?.SetMotion(dist > 0.05f ? dist / seconds : 0f, true);
                yield return null;
            }
            player.transform.SetPositionAndRotation(to, facing);
            body?.SetMotion(0f, true);
        }
    }
}
