using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;

namespace RepoCity
{
    /// <summary>The controls in the player's hands.</summary>
    public enum Hands { KeyboardMouse, Xbox, PlayStation }

    /// <summary>
    /// What's in the player's hands, and what the game's buttons are called on it. The last real input decides: a key, a
    /// click, the wheel or the mouse moving is the keyboard and mouse; a pad's button, a trigger or a stick pushed past
    /// halfway is that pad. A PlayStation pad is told by its names: in a browser every pad comes as a standard one, the
    /// browser's name for it its product ("DualSense Wireless Controller (STANDARD GAMEPAD Vendor: 054c ...)", Firefox's
    /// "054c-0ce6-..."); anything that isn't Sony's gets Xbox names. Every prompt, hint and tip names its buttons through
    /// here, so they change as the player picks up the other one; spoken lines stay as recorded. The pointer hides while
    /// a pad's in use. Menus take the d-pad and the left stick from here too: a step on the press, repeating while held.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class Buttons : MonoBehaviour
    {
        /// <summary>The hands the last real input came from (the keyboard and mouse to begin with).</summary>
        public static Hands Current { get; private set; } = Hands.KeyboardMouse;
        /// <summary>For tests: names as for these hands, whatever the input (null: the input decides).</summary>
        public static Hands? Pinned { get => pinned; set { if (pinned != value) { pinned = value; Version++; } } }
        static Hands? pinned;
        /// <summary>Goes up whenever the names change (the hands, or the PlayStation pad's Share or Create): a label that
        /// names buttons writes itself again when it moves (ButtonText).</summary>
        public static int Version { get; private set; }
        /// <summary>The hands the names are for: <see cref="Pinned"/> if set, else <see cref="Current"/>.</summary>
        public static Hands Showing => Pinned ?? Current;
        /// <summary>A pad's in use (its names are showing).</summary>
        public static bool Pad => Showing != Hands.KeyboardMouse;
        /// <summary>The pad plugged in, by family (the one last used if there are several); null with none.</summary>
        public static Hands? Plugged => Gamepad.current != null ? Family(Gamepad.current) : (Hands?)null;
        /// <summary>When the last touch came down (GameClock.UnscaledTime; -100 none yet).</summary>
        public static float LastTouch { get; private set; } = -100f;
        /// <summary>These hands until the input says otherwise (a phone: its on-screen buttons carry the pad's names).</summary>
        public static void Prefer(Hands hands)
        {
            if (Current != Hands.KeyboardMouse || hands == Hands.KeyboardMouse) return;
            Current = hands;
            Version++;
            Cursor.visible = false;
        }
        /// <summary>Raised when the hands change.</summary>
        public static event System.Action Changed;

        // The PlayStation 4's pad has Share where the 5's has Create.
        static bool shareButton;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            Current = Hands.KeyboardMouse;
            LastTouch = -100f;
            pinned = null;
            Changed = null;
            shareButton = false;
            Version++;
            for (int i = 0; i < 4; i++) { nav[i] = false; heldSince[i] = -1f; }
            var go = new GameObject("Buttons") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            go.AddComponent<Buttons>();
        }

        void Update()
        {
            Track();
            Nav();
        }

        // ---------- which hands ----------

        static void Track()
        {
            // A finger on a touch screen: the phone's controls, which work a pad of their own (TouchControls).
            var touch = Touchscreen.current;
            if (touch != null)
                foreach (var t in touch.touches)
                    if (t.press.wasPressedThisFrame)
                    {
                        LastTouch = GameClock.UnscaledTime;
                        if (TouchControls.Instance != null) { Set(Hands.Xbox, null); return; }
                        break;
                    }
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool keys = kb != null && kb.anyKey.wasPressedThisFrame;
            // (a phone's taps can come as a mouse too: there, and just after a touch anywhere, the mouse doesn't count)
            bool mouseCounts = !TouchControls.Phone && GameClock.UnscaledTime - LastTouch > 0.6f;
            bool pointer = mouseCounts && mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame ||
                                              mouse.middleButton.wasPressedThisFrame || mouse.scroll.ReadValue().sqrMagnitude > 0.01f ||
                                              mouse.delta.ReadValue().sqrMagnitude > 9f);
            if (keys || pointer) { Set(Hands.KeyboardMouse, null); return; }
            foreach (var pad in Gamepad.all)
                if (Pressed(pad)) { Set(Family(pad), pad); return; }
        }

        // A button, a trigger, or a stick past halfway (its directions are buttons too), down this frame: not a stick
        // drifting at rest.
        static bool Pressed(Gamepad pad)
        {
            foreach (var c in pad.allControls)
                if (c is ButtonControl b && !b.synthetic && b.wasPressedThisFrame) return true;
            return pad.leftStick.ReadValue().sqrMagnitude > 0.25f && (pad.leftStick.up.wasPressedThisFrame || pad.leftStick.down.wasPressedThisFrame ||
                   pad.leftStick.left.wasPressedThisFrame || pad.leftStick.right.wasPressedThisFrame) ||
                   pad.rightStick.ReadValue().sqrMagnitude > 0.25f && (pad.rightStick.up.wasPressedThisFrame || pad.rightStick.down.wasPressedThisFrame ||
                   pad.rightStick.left.wasPressedThisFrame || pad.rightStick.right.wasPressedThisFrame);
        }

        static void Set(Hands hands, Gamepad pad)
        {
            if (pad != null && ShareButton(pad) != shareButton) { shareButton = !shareButton; Version++; }
            if (hands == Current) return;
            Current = hands;
            Version++;
            Cursor.visible = hands == Hands.KeyboardMouse; // (a locked pointer stays hidden either way)
            Changed?.Invoke();
        }

        /// <summary>A pad's family: Sony's by its class (on the desktop) or its names.</summary>
        public static Hands Family(Gamepad pad)
        {
            if (pad is DualShockGamepad) return Hands.PlayStation;
            var d = pad.description;
            return Family($"{d.product} {d.manufacturer} {pad.displayName} {pad.name}");
        }

        /// <summary>
        /// A pad's family from its names (public for tests). Microsoft's first, as "Xbox Wireless Controller" would
        /// otherwise pass for Sony's "Wireless Controller"; then Sony's names and vendor id (054c); anything else, Xbox.
        /// </summary>
        public static Hands Family(string names)
        {
            string n = (names ?? "").ToLowerInvariant();
            if (n.Contains("xbox") || n.Contains("xinput") || n.Contains("045e") || n.Contains("microsoft")) return Hands.Xbox;
            if (n.Contains("dualsense") || n.Contains("dualshock") || n.Contains("054c") || n.Contains("playstation") ||
                n.Contains("sony") || n.Contains("wireless controller") || n.Contains("ps5") || n.Contains("ps4")) return Hands.PlayStation;
            return Hands.Xbox;
        }

        // A DualShock 4 (Share) rather than a DualSense (Create): by its class, or its names (Sony's pad but not a
        // DualSense, whose product ids are 0ce6 and the Edge's 0df2).
        static bool ShareButton(Gamepad pad)
        {
#if UNITY_EDITOR || UNITY_STANDALONE_OSX || UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_WSA
            if (pad is DualSenseGamepadHID) return false; // (the HID classes are only in desktop builds; the web has names)
            if (pad is DualShockGamepad) return true;
#endif
            var d = pad.description;
            string n = $"{d.product} {d.manufacturer} {pad.displayName}".ToLowerInvariant();
            return Family(n) == Hands.PlayStation && !n.Contains("dualsense") && !n.Contains("0ce6") && !n.Contains("0df2") && !n.Contains("ps5");
        }

        // ---------- names ----------

        /// <summary>The keyboard's name, the Xbox pad's, or the PlayStation pad's, for the hands in use.</summary>
        public static string Pick(string keys, string xbox, string playStation) =>
            Showing == Hands.Xbox ? xbox : Showing == Hands.PlayStation ? playStation : keys;

        /// <summary>Enter, fix, pick up, listen, catch, use; and choose at a kiosk's counter or a screen (E).</summary>
        public static string Interact => Pick("E", "X", "Square");
        /// <summary>Jump (Space); and a menu's choose where the pad's bottom button takes it.</summary>
        public static string Jump => Pick("Space", "A", "Cross");
        /// <summary>A menu's choose on the pad (the keyboard's E).</summary>
        public static string Confirm => Pick("E", "A", "Cross");
        /// <summary>The hoverboard (H).</summary>
        public static string Board => Pick("H", "Y", "Triangle");
        /// <summary>Sprint and boost; the push in an uplink's ring, and every shift (Shift).</summary>
        public static string Shift => Pick("Shift", "RT", "R2");
        /// <summary>Back, leave, put it back, cancel (Esc).</summary>
        public static string Back => Pick("Esc", "B", "Circle");
        /// <summary>Back at a kiosk's counter, in what's opened there, at Vela's shift and at STREAKFALL: the keyboard's is
        /// Backspace there (the user's ask, Nov 29: Esc, Q and a right click work too).</summary>
        public static string KioskBack => Pick("Backspace", "B", "Circle");
        /// <summary>Pause (Esc).</summary>
        public static string Pause => Pick("Esc", "Start", "Options");
        /// <summary>The map (M).</summary>
        public static string Map => Pick("M", "View", shareButton ? "Share" : "Create");
        /// <summary>The tool circle (Q).</summary>
        public static string Tools => Pick("Q", "LT", "L2");
        /// <summary>The Revert pulse (F).</summary>
        public static string Revert => Pick("F", "RB", "R1");
        /// <summary>A Patch Module (R).</summary>
        public static string Patch => Pick("R", "LB", "L1");
        /// <summary>An uplink home from free roam (U).</summary>
        public static string Uplink => Pick("U", "D-pad up", "D-pad up");
        /// <summary>Up and down a list (W/S).</summary>
        public static string UpDown => Pick("W/S", "D-pad", "D-pad");
        /// <summary>Across: a kiosk's items (A/D).</summary>
        public static string Across => Pick("A/D", "D-pad", "D-pad");

        // ---------- menus: the d-pad and the left stick ----------

        /// <summary>This frame's steps from the d-pad or the left stick (the way it's pushed most): on the press, then
        /// every 0.11 s once it's been held 0.4 s.</summary>
        public static bool NavUp => nav[0];
        public static bool NavDown => nav[1];
        public static bool NavLeft => nav[2];
        public static bool NavRight => nav[3];
        /// <summary>-1 up, 1 down, 0 neither (a list's step); and -1 left, 1 right.</summary>
        public static int NavVertical => (nav[1] ? 1 : 0) - (nav[0] ? 1 : 0);
        public static int NavHorizontal => (nav[3] ? 1 : 0) - (nav[2] ? 1 : 0);

        const float RepeatDelay = 0.4f, RepeatEvery = 0.11f;
        static readonly bool[] nav = new bool[4];
        static readonly float[] heldSince = { -1f, -1f, -1f, -1f }, nextStep = new float[4];

        static void Nav()
        {
            var pad = Gamepad.current;
            float now = GameClock.UnscaledTime;
            var stick = pad != null ? pad.leftStick.ReadValue() : Vector2.zero;
            bool across = Mathf.Abs(stick.x) > Mathf.Abs(stick.y);
            for (int i = 0; i < 4; i++)
            {
                bool held = pad != null && (i switch
                {
                    0 => pad.dpad.up.isPressed || (!across && stick.y > 0.5f),
                    1 => pad.dpad.down.isPressed || (!across && stick.y < -0.5f),
                    2 => pad.dpad.left.isPressed || (across && stick.x < -0.5f),
                    _ => pad.dpad.right.isPressed || (across && stick.x > 0.5f),
                });
                nav[i] = false;
                if (!held) { heldSince[i] = -1f; continue; }
                if (heldSince[i] < 0f) { heldSince[i] = now; nextStep[i] = now + RepeatDelay; nav[i] = true; }
                else if (now >= nextStep[i]) { nextStep[i] = Mathf.Max(nextStep[i] + RepeatEvery, now); nav[i] = true; }
            }
        }
    }
}
