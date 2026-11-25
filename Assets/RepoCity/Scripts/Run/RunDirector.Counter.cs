using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity.Run
{
    // At a kiosk's counter (the Nov 24 second batch, item 4): what the four kiosks share. E at a counter puts Repo Man's
    // view at the counter (his eyes, looking at the things on it and the keeper behind it), his own body out of the way.
    // A and D (or the d-pad, or the pointer) pick one of the things; E (or a click, or A) takes it up close: the camera
    // moves in, the focus blur softens what's around it, and it opens (a list, a note, a book). Esc (or B) puts it back,
    // and Esc again leaves the counter. The keeper says the copy, in a bubble over the counter and in their own voice;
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
        Vector3 camFrom, camAt;

        /// <summary>The counter's view: from his eyes at the counter, looking down at its things and up at the keeper.</summary>
        static void CounterView(Kiosk k, out Vector3 from, out Vector3 at)
        {
            from = k.Spot + Vector3.up * 1.66f + k.Facing * 0.35f;
            at = k.CounterTop + Vector3.up * 0.36f;
        }

        /// <summary>Where the keeper's bubble sits at the counter: over their shoulder, to his right (its bottom's middle).</summary>
        static Vector3 BubbleSpot(Kiosk k) => k.transform.TransformPoint(new Vector3(-0.62f, 1.98f, 0.55f));
        public const float BubbleScaleCounter = 0.0011f, BubbleScaleClose = 0.0004f;

        // The keeper's bubble here, this size (canvas pixels to metres).
        void BubbleAt(Vector3 bottomMiddle, float scale)
        {
            if (counterBubble == null) return;
            counterBubble.transform.position = bottomMiddle;
            counterBubble.SetScale(scale);
        }

        // The view moves to the counter (his body hidden, his rig off, the pointer free); the keeper's bubble is up.
        IEnumerator CounterBegin(Kiosk k)
        {
            CounterOpen = true;
            CounterKiosk = k;
            CounterPicked = CounterFocus = "";
            var player = game.Player;
            player.Frozen = true;
            if (player.cameraRig != null) player.cameraRig.enabled = false;
            if (player.character != null && player.character.Body != null) player.character.Body.enabled = false;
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
            if (player.character != null && player.character.Body != null) player.character.Body.enabled = true;
            if (player.cameraRig != null) { player.cameraRig.enabled = true; player.cameraRig.SnapBehind(); }
            hud.SetPrompt("");
            CounterOpen = false;
            CounterKiosk = null;
            CounterPicked = CounterFocus = "";
            yield return null; // the key that closed it doesn't also do something else
            player.Frozen = false;
        }

        /// <summary>The keeper says this (their bubble, and their voice if it's recorded).</summary>
        void KeeperSay(string id, params (string, string)[] fill)
        {
            if (counterBubble == null || !StoryLines.Has(id)) return;
            string text = StoryLines.Get(id, fill);
            counterBubble.Say(text);
            Said.Add(id);
            LastLine = id;
            CounterKiosk?.Keeper?.Speak(id, text);
            LogNow?.said.Add($"{(CounterKiosk?.Keeper != null ? CounterKiosk.Keeper.Name : "Keeper")}: {text}");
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
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(p0, from, k), Quaternion.Slerp(r0, r1, k));
                ThirdPersonCamera.LendPointer();
                yield return null;
            }
            cam.transform.SetPositionAndRotation(from, r1);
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
            blur.Center = new Vector2(c.x, c.y);
            float aspect = cam.aspect, reach = 0.2f;
            var corners = new Vector3[4];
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
                if (pad.dpad.left.wasPressedThisFrame || pad.leftShoulder.wasPressedThisFrame) keys.side--;
                if (pad.dpad.right.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame) keys.side++;
                if (pad.dpad.up.wasPressedThisFrame) keys.step--;
                if (pad.dpad.down.wasPressedThisFrame) keys.step++;
                keys.open |= (!his && pad.buttonSouth.wasPressedThisFrame) || pad.buttonWest.wasPressedThisFrame;
                keys.back |= pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame;
            }
            if (mouse != null && items != null && Camera.main != null)
            {
                var ray = Camera.main.ScreenPointToRay(mouse.position.ReadValue());
                if (Physics.Raycast(ray, out var hit, 4f))
                    for (int i = 0; i < items.Count; i++)
                        if (items[i] != null && hit.collider != null && hit.collider.gameObject == items[i].gameObject) { keys.hover = i; break; }
                keys.click = !his && mouse.leftButton.wasPressedThisFrame;
                keys.moved = mouse.delta.ReadValue().sqrMagnitude > 0.5f; // (a pointer at rest doesn't undo A and D)
                if (mouse.rightButton.wasPressedThisFrame) keys.back = true;
            }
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
