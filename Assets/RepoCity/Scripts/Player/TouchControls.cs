using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// A phone's controls (Part 2, stage A, Nov 29: the user's "optimize for phone"). On a touch screen: a stick that comes
    /// up under the left thumb (full tilt runs, part way walks), a drag on the right to look, and round buttons. They work
    /// a gamepad of their own, so the game's input stays as it is (it plays start to finish on a pad, Part 1): the stick is
    /// that pad's left stick, USE its X, JUMP its A, BOARD its Y, BACK its B, SHIFT its right trigger, MAP its View, PAUSE
    /// its Start, TOOLS its left trigger, PATCH and REVERT its shoulders, UPLINK its d-pad up. So the prompts name the pad's
    /// buttons, and each button carries that name under its own. USE shows what it does now (the prompt's word: ENTER,
    /// FIX, PICK UP...); HOLD comes up when a prompt says to hold something (the push, the shift, a mast); BACK while a
    /// counter, a console, the map or a screen is up. The look drag turns the camera directly (TakeLook). Shown on a phone
    /// or tablet (a mobile browser, or the page saying its pointer is a finger), and on any touch screen once it's touched;
    /// on a desktop the keyboard, the mouse or a real pad put them away again. A phone also gets the Mobile quality level,
    /// no shadows and no focus blur (built games only: the editor's settings are never touched).
    /// </summary>
    [DefaultExecutionOrder(-900)]
    public class TouchControls : MonoBehaviour
    {
        /// <summary>A phone or tablet.</summary>
        public static bool Phone { get; private set; }
        public static TouchControls Instance { get; private set; }
        /// <summary>The controls are on screen.</summary>
        public static bool Shown => Instance != null && Instance.shown;
        /// <summary>The pad they work (named so the device tracker knows it).</summary>
        public const string PadName = "RepoCityTouchPad";
        public Gamepad Pad => pad;

        static Vector2 look;
        /// <summary>This frame's look drag, in degrees (across, up), taken once (by the camera).</summary>
        public static Vector2 TakeLook() { var l = look; look = Vector2.zero; return l; }
        /// <summary>Degrees the camera turns for a drag of one reference pixel (1080 to the screen's height).</summary>
        public const float LookAcross = 0.16f, LookUp = 0.11f;

        /// <summary>A phone or tablet from here on: the controls show, and in a built game the phone's settings go on.</summary>
        public static void SetPhone()
        {
            if (Phone) return;
            Phone = true;
            Buttons.Prefer(Hands.Xbox); // (the on-screen buttons carry the pad's names from the start)
            if (!Application.isEditor) PhoneSettings();
        }

        // The phone's quality: the Mobile level (no ambient occlusion, a lower render scale, plain forward lighting), its
        // shadows off (on a copy of its pipeline asset, so no asset changes) and no focus blur.
        static void PhoneSettings()
        {
            int mobile = Array.IndexOf(QualitySettings.names, "Mobile");
            if (mobile >= 0) QualitySettings.SetQualityLevel(mobile, true);
            if (QualitySettings.renderPipeline is UniversalRenderPipelineAsset urp)
            {
                var copy = Instantiate(urp);
                copy.name = urp.name + " (phone)";
                copy.shadowDistance = 0f;
                QualitySettings.renderPipeline = copy;
            }
            FocusBlur.Off = true;
        }

        // Each play in the editor starts as a desktop (the statics outlive a play there).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Begin()
        {
            Phone = false;
            Instance = null;
            look = Vector2.zero;
            FocusBlur.Off = false;
        }

        /// <summary>For tests: a desktop again (the controls put away).</summary>
        public static void ResetForTests()
        {
            Phone = false;
            FocusBlur.Off = false;
            if (Instance != null) Instance.touchMode = false;
        }

        public static TouchControls Ensure(RepoCityGame game)
        {
            if (Instance != null) return Instance;
            var go = new GameObject("Touch controls");
            var tc = go.AddComponent<TouchControls>();
            tc.game = game;
            tc.Build();
            Instance = tc;
            if (Application.isMobilePlatform) SetPhone();
            return tc;
        }

        RepoCityGame game;
        Gamepad pad;
        Canvas canvas;
        RectTransform root;
        MainMenu menu;
        GameHud hud;
        bool shown, touchMode, menuScaled;
        int laidW, laidH;

        /// <summary>How far in from the right edge the right thumb's lowest buttons reach (this canvas's reference pixels: HOLD's
        /// left edge, and a margin).</summary>
        public const float RightButtonsReach = 610f;

        // The HUD's pieces on a phone: the right thumb's buttons' reach, from this canvas (by height) into the HUD's
        // (1920 x 1080, between width and height).
        void PhoneHud()
        {
            laidW = Screen.width;
            laidH = Screen.height;
            float mine = Screen.height / 1080f;
            float hudScale = Mathf.Sqrt(Screen.width / 1920f * (Screen.height / 1080f));
            float reach = RightButtonsReach * mine / Mathf.Max(hudScale, 0.01f) + 14f;
            hud.PhoneLayout(reach);
            var mini = FindAnyObjectByType<MiniMap>();
            if (mini != null) mini.PhoneLayout();
            var comm = FindAnyObjectByType<CommBox>();
            if (comm != null) comm.PhoneLayout(reach);
        }
        GamepadState sent;
        bool anySent;
        Font font;
        Sprite disc, ring;

        // The stick: where the thumb came down (its middle) and where it is (reference units, from the canvas's middle).
        RectTransform stickZone, stickBase, stickKnob;
        int stickPointer = int.MinValue;
        Vector2 stickFrom, stickAt, move;
        const float StickRadius = 120f, KnobRadius = 52f;
        static readonly Vector2 StickRest = new Vector2(250f, 440f); // from the bottom left, while no thumb's on it (over his face)

        RectTransform lookZone;
        int lookPointer = int.MinValue;

        sealed class Btn
        {
            public string word;          // what it says
            public GamepadButton button;  // the pad's button it is (triggers too)
            public RectTransform rt;
            public Image back, edge;
            public Text label, key;
            public bool held, on;
            public int pointer = int.MinValue;
            public Func<bool> show;
            public Func<string> text;    // its word now, if it changes (USE, HOLD)
            public Func<GamepadButton> which; // the pad's button now, if it changes (HOLD)
        }
        readonly List<Btn> buttons = new List<Btn>();

        // ---------- building ----------

        void Build()
        {
            DontDestroyOnLoad(gameObject);
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150; // over the HUD (100), under the menus (200)
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f; // by height: a wide phone gets the same thumb-sized buttons
            gameObject.AddComponent<GraphicRaycaster>();
            root = (RectTransform)transform;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            disc = Circle(64, false);
            ring = Circle(64, true);

            // Look: the right of the screen (under the buttons). The stick: the left.
            lookZone = Zone("Look", new Vector2(0.4f, 0f), new Vector2(1f, 0.88f));
            var lookArea = lookZone.gameObject.AddComponent<TouchArea>();
            lookArea.down = e => { if (lookPointer == int.MinValue) lookPointer = e.pointerId; };
            lookArea.drag = e => { if (e.pointerId == lookPointer) look += new Vector2(e.delta.x * LookAcross, e.delta.y * LookUp) / Mathf.Max(canvas.scaleFactor, 0.01f); };
            lookArea.up = e => { if (e.pointerId == lookPointer) lookPointer = int.MinValue; };
            stickZone = Zone("Stick", new Vector2(0f, 0f), new Vector2(0.4f, 0.88f));
            var stickArea = stickZone.gameObject.AddComponent<TouchArea>();
            stickArea.down = e => { if (stickPointer == int.MinValue) { stickPointer = e.pointerId; stickFrom = stickAt = Local(e.position); } };
            stickArea.drag = e => { if (e.pointerId == stickPointer) stickAt = Local(e.position); };
            stickArea.up = e => { if (e.pointerId == stickPointer) { stickPointer = int.MinValue; move = Vector2.zero; } };
            stickBase = Sprite("Stick base", ring, StickRadius * 2f, new Color(1f, 1f, 1f, 0.35f));
            stickKnob = Sprite("Stick knob", disc, KnobRadius * 2f, new Color(1f, 1f, 1f, 0.45f));

            // The buttons: the right thumb's at the bottom right, the small ones along the top right.
            var br = new Vector2(1f, 0f);
            var tr = new Vector2(1f, 1f);
            Func<bool> playing = () => !Screens();
            Func<bool> arcade = () => Arcade.StreakfallMachine.IsOpen;
            // Each button's word for the screen it's working: STREAKFALL's TURN, DROP and STASH; a console's UNDO, HINT and
            // RESTART; the map's SEARCH; OK where USE chooses on a screen.
            var jumpBtn = Button("JUMP", GamepadButton.South, br, new Vector2(-150f, 150f), 80f, () => playing() || arcade());
            jumpBtn.text = () => arcade() ? "TURN" : "JUMP";
            var useBtn = Button("USE", GamepadButton.West, br, new Vector2(-330f, 125f), 88f, () => !TapScreen());
            useBtn.text = () => arcade() ? "DROP" : Screens() ? "OK" : UseWord();
            var boardBtn = Button("BOARD", GamepadButton.North, br, new Vector2(-150f, 335f), 62f, () => (playing() && !game.Inside) || ConsoleOpen());
            boardBtn.text = () => ConsoleOpen() ? "RESTART" : "BOARD";
            Button("SHIFT", GamepadButton.RightTrigger, br, new Vector2(-330f, 315f), 66f, () => playing() && HoldWord() == null); // (HOLD has it then)
            var holdBtn = Button("HOLD", GamepadButton.RightTrigger, br, new Vector2(-510f, 150f), 76f, () => HoldWord() != null);
            holdBtn.text = () => HoldWord() ?? "HOLD";
            holdBtn.which = () => HoldButton();
            Button("UPLINK", GamepadButton.DpadUp, br, new Vector2(-150f, 500f), 52f, () => playing() && FreeRoam() && !(runs?.FreeUplinkOpen ?? false));
            Button("TOOLS", GamepadButton.LeftTrigger, br, new Vector2(-510f, 330f), 54f, () => hud?.Wheel != null && hud.Wheel.Shown);
            var patchBtn = Button("PATCH", GamepadButton.LeftShoulder, br, new Vector2(-660f, 400f), 48f,
                                  () => (hud?.Wheel != null && hud.Wheel.Shown) || arcade() || ConsoleOpen());
            patchBtn.text = () => ConsoleOpen() ? "UNDO" : arcade() ? "STASH" : "PATCH";
            var revertBtn = Button("REVERT", GamepadButton.RightShoulder, br, new Vector2(-560f, 480f), 48f,
                                   () => (hud?.Wheel != null && hud.Wheel.Shown) || arcade() || ConsoleOpen() || MapOpen());
            revertBtn.text = () => ConsoleOpen() ? "HINT" : arcade() ? "STASH" : MapOpen() ? "SEARCH" : "REVERT";
            Button("PAUSE", GamepadButton.Start, tr, new Vector2(-80f, -78f), 50f, () => true);
            Button("MAP", GamepadButton.Select, tr, new Vector2(-205f, -78f), 50f, () => playing() || (game.Map != null && game.Map.IsOpen));
            Button("BACK", GamepadButton.East, tr, new Vector2(-330f, -78f), 52f, () => Screens());
            SetShown(false);
        }

        RectTransform Zone(string name, Vector2 min, Vector2 max)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(root, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = rt.offsetMax = Vector2.zero;
            go.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f); // (catches touches, draws nothing)
            return rt;
        }

        RectTransform Sprite(string name, Sprite sprite, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(root, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        Btn Button(string word, GamepadButton button, Vector2 anchor, Vector2 at, float radius, Func<bool> show)
        {
            var b = new Btn { word = word, button = button, show = show };
            var go = new GameObject($"Button: {word}", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(root, false);
            b.rt = (RectTransform)go.transform;
            b.rt.anchorMin = b.rt.anchorMax = anchor;
            b.rt.anchoredPosition = at;
            b.rt.sizeDelta = new Vector2(radius * 2f, radius * 2f);
            b.back = go.GetComponent<Image>();
            b.back.sprite = disc;
            b.back.color = new Color(0.02f, 0.06f, 0.05f, 0.55f);
            var edge = new GameObject("Edge", typeof(RectTransform), typeof(Image));
            edge.transform.SetParent(b.rt, false);
            var ert = (RectTransform)edge.transform;
            ert.anchorMin = Vector2.zero; ert.anchorMax = Vector2.one; ert.offsetMin = ert.offsetMax = Vector2.zero;
            b.edge = edge.GetComponent<Image>();
            b.edge.sprite = ring;
            b.edge.color = new Color(0.47f, 0.95f, 0.6f, 0.8f);
            b.edge.raycastTarget = false;
            b.label = Label(b.rt, word, Mathf.RoundToInt(Mathf.Clamp(radius * 0.36f, 17f, 30f)), new Vector2(0f, 6f));
            b.key = Label(b.rt, KeyOf(button), Mathf.RoundToInt(Mathf.Clamp(radius * 0.24f, 13f, 20f)), new Vector2(0f, -radius * 0.42f));
            b.key.color = new Color(0.62f, 0.85f, 0.7f, 0.9f);
            var area = go.AddComponent<TouchArea>();
            area.down = e => { if (b.pointer == int.MinValue) { b.pointer = e.pointerId; b.held = true; } };
            area.up = e => { if (e.pointerId == b.pointer) { b.pointer = int.MinValue; b.held = false; } };
            buttons.Add(b);
            return b;
        }

        Text Label(Transform parent, string text, int size, Vector2 at)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.color = new Color(0.86f, 1f, 0.9f, 0.95f);
            t.raycastTarget = false;
            t.text = text;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(200f, size * 1.4f);
            return t;
        }

        // The pad's name for a button, under the button's own word (the prompts name the pad's buttons).
        static string KeyOf(GamepadButton b) => b switch
        {
            GamepadButton.South => "A", GamepadButton.West => "X", GamepadButton.North => "Y", GamepadButton.East => "B",
            GamepadButton.RightTrigger => "RT", GamepadButton.LeftTrigger => "LT", GamepadButton.LeftShoulder => "LB",
            GamepadButton.RightShoulder => "RB", GamepadButton.Start => "Start", GamepadButton.Select => "View",
            GamepadButton.DpadUp => "D-pad up", _ => "",
        };

        static Sprite Circle(int n, bool hollow)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = hollow ? "Touch ring" : "Touch disc", wrapMode = TextureWrapMode.Clamp };
            float r = n * 0.5f - 1f, inner = r - n * 0.07f;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = new Vector2(x + 0.5f - n * 0.5f, y + 0.5f - n * 0.5f).magnitude;
                    float a = Mathf.Clamp01(r - d + 0.5f);
                    if (hollow) a *= Mathf.Clamp01(d - inner + 0.5f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return UnityEngine.Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        Vector2 Local(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out var local);
            return local;
        }

        // ---------- each frame ----------

        Run.RunDirector runs => game != null ? game.Runs : null;

        // A counter, a console, the map, the elevator, a screen or STREAKFALL is up: BACK shows, and the walking buttons go.
        bool Screens() =>
            (runs != null && runs.MenuOpen) || (game.Map != null && game.Map.IsOpen) || game.ElevatorOpen ||
            (runs?.Console != null && runs.Console.IsOpen) || (runs?.Pipes != null && runs.Pipes.IsOpen);

        bool FreeRoam() => game.Started && game.InRealCity && runs != null && !runs.Session.InRun;
        bool ConsoleOpen() => (runs?.Console != null && runs.Console.IsOpen) || (runs?.Pipes != null && runs.Pipes.IsOpen);
        bool MapOpen() => game.Map != null && game.Map.IsOpen;
        // A screen worked by tapping it (a console, the map): the stick and the look drag step aside. (A kiosk's counter
        // keeps them: its lists up close take the stick, and a tap on a thing there works all the same.)
        bool TapScreen() => ConsoleOpen() || MapOpen();

        // USE's word now: the prompt's verb ("X  Enter ..." is ENTER), else USE.
        string UseWord()
        {
            string p = hud != null ? hud.PromptText : "";
            if (string.IsNullOrEmpty(p) || !p.StartsWith("X  ")) return "USE";
            string rest = p.Substring(3);
            if (rest.StartsWith("Pick up")) return "PICK UP";
            int cut = rest.IndexOfAny(new[] { ' ', ':' });
            string word = (cut > 0 ? rest.Substring(0, cut) : rest).ToUpperInvariant();
            return word.Length <= 10 ? word : "USE";
        }

        // HOLD's word and button, when the prompt says to hold one (the push and the shift on RT, a mast on X).
        string HoldWord()
        {
            string p = hud != null ? hud.PromptText : "";
            if (string.IsNullOrEmpty(p)) return null;
            if (p.StartsWith("Hold RT  SHIFT") || p.StartsWith("RT  SHIFT")) return "SHIFT";
            if (p.StartsWith("Hold RT")) return "PUSH";
            if (p.Contains("Hold RT") || p.Contains("holding RT")) return "PUSH"; // (the push's "Keep holding RT ...")
            if (p.StartsWith("Hold X")) return "SILENCE";
            return null;
        }

        GamepadButton HoldButton() => HoldWord() == "SILENCE" ? GamepadButton.West : GamepadButton.RightTrigger;

        void Update()
        {
            if (game == null) return;
            if (menu == null) menu = FindAnyObjectByType<MainMenu>();
            if (hud == null) hud = FindAnyObjectByType<GameHud>();
            // A touch brings them up; on a desktop's touch screen a key, or the mouse once the touch is over, puts them away.
            if (Buttons.LastTouch == GameClock.UnscaledTime) touchMode = true; // (a touch this frame)
            else if (!Phone && touchMode && Buttons.Current == Hands.KeyboardMouse && !anyHeld()) touchMode = false;
            bool want = (Phone || touchMode) && game.Started && !(menu != null && menu.IsOpen) && !OpeningFilm.Active && !CreditsRoll.Active;
            if (want != shown) SetShown(want);
            if (!shown) { Send(new GamepadState()); return; }

            // A phone's HUD out of the thumbs' way (GameHud, MiniMap, CommBox), again if the screen changes size.
            if (Phone && hud != null && (Screen.width != laidW || Screen.height != laidH)) PhoneHud();
            // A phone's menus for a thumb: their buttons taller and their words bigger (MainMenu.ForThumbs).
            if (Phone && !menuScaled && menu != null)
            {
                menuScaled = true;
                menu.ForThumbs();
            }
            // On a screen worked by tapping, the stick and the look drag step aside (their touches go to it).
            bool zones = !TapScreen();
            if (stickZone.gameObject.activeSelf != zones)
            {
                stickZone.gameObject.SetActive(zones);
                lookZone.gameObject.SetActive(zones);
                stickBase.gameObject.SetActive(zones);
                stickKnob.gameObject.SetActive(zones);
                stickPointer = lookPointer = int.MinValue;
            }

            // The stick: its base where the thumb came down (or resting bottom left), the knob as far as the thumb's gone.
            Vector2 half = root.rect.size * 0.5f;
            if (stickPointer != int.MinValue)
            {
                var off = Vector2.ClampMagnitude(stickAt - stickFrom, StickRadius);
                move = off / StickRadius;
                stickBase.anchoredPosition = stickFrom;
                stickKnob.anchoredPosition = stickFrom + off;
            }
            else
            {
                move = Vector2.zero;
                var rest = new Vector2(-half.x + StickRest.x, -half.y + StickRest.y);
                stickBase.anchoredPosition = stickKnob.anchoredPosition = rest;
            }

            var state = new GamepadState { leftStick = move };
            foreach (var b in buttons)
            {
                bool on = b.show();
                if (b.on != on) { b.on = on; b.rt.gameObject.SetActive(on); if (!on) { b.held = false; b.pointer = int.MinValue; } }
                if (!on) continue;
                if (b.text != null) { string w = b.text(); if (b.label.text != w) b.label.text = w; }
                var which = b.which != null ? b.which() : b.button;
                if (b.which != null) { string k = KeyOf(which); if (b.key.text != k) b.key.text = k; }
                b.back.color = b.held ? new Color(0.1f, 0.42f, 0.2f, 0.75f) : new Color(0.02f, 0.06f, 0.05f, 0.55f);
                if (!b.held) continue;
                if (which == GamepadButton.RightTrigger) state.rightTrigger = 1f;
                else if (which == GamepadButton.LeftTrigger) state.leftTrigger = 1f;
                else state = state.WithButton(which, true);
            }
            Send(state);
        }

        bool anyHeld()
        {
            if (stickPointer != int.MinValue || lookPointer != int.MinValue) return true;
            foreach (var b in buttons) if (b.held) return true;
            return false;
        }

        // The pad's state, queued when it changes (its first use adds the pad).
        void Send(GamepadState state)
        {
            if (pad == null)
            {
                if (!shown) return;
                pad = InputSystem.AddDevice<Gamepad>(PadName);
            }
            if (anySent && Same(state, sent)) return;
            sent = state;
            anySent = true;
            InputSystem.QueueStateEvent(pad, state);
        }

        static bool Same(GamepadState a, GamepadState b) =>
            a.buttons == b.buttons && a.leftStick == b.leftStick && a.rightStick == b.rightStick && a.leftTrigger == b.leftTrigger && a.rightTrigger == b.rightTrigger;

        void SetShown(bool on)
        {
            shown = on;
            foreach (Transform child in root) child.gameObject.SetActive(on);
            foreach (var b in buttons) { b.on = on; b.held = false; b.pointer = int.MinValue; }
            stickPointer = lookPointer = int.MinValue;
            move = Vector2.zero;
            look = Vector2.zero;
        }

        void OnApplicationFocus(bool focused)
        {
            if (focused) return;
            foreach (var b in buttons) { b.held = false; b.pointer = int.MinValue; }
            stickPointer = lookPointer = int.MinValue;
        }

        void OnDestroy()
        {
            if (pad != null) InputSystem.RemoveDevice(pad);
            if (Instance == this) Instance = null;
        }

        // ---------- for tests ----------

        /// <summary>For tests: the words on the buttons showing now, and USE's.</summary>
        public string ShowingButtons { get { var l = new List<string>(); foreach (var b in buttons) if (b.on) l.Add(b.label.text); return string.Join(", ", l); } }
        public string UseText => buttons.Count > 1 ? buttons[1].label.text : "";
        /// <summary>For tests: a button's middle on the screen (pixels from the bottom left), by its word as built.</summary>
        public Vector2 ScreenPointOf(string word)
        {
            foreach (var b in buttons)
                if (b.word == word) return RectTransformUtility.WorldToScreenPoint(null, b.rt.TransformPoint(b.rt.rect.center));
            return new Vector2(-1f, -1f);
        }
        /// <summary>For tests: a button's place on the screen (Rect.zero while it's hidden), by its word as built.</summary>
        public Rect ButtonScreenRect(string word)
        {
            foreach (var b in buttons) if (b.word == word) return b.on && b.rt.gameObject.activeInHierarchy ? GameHud.ScreenRect(b.rt) : Rect.zero;
            return Rect.zero;
        }
        /// <summary>For tests: the stick's resting place on the screen.</summary>
        public Rect StickRestRect => GameHud.ScreenRect(stickBase);
        /// <summary>For tests: the stick and the look drag are taking touches (not stepped aside for a screen).</summary>
        public bool ZonesShown => stickZone != null && stickZone.gameObject.activeSelf;
        /// <summary>For tests: the stick's move now.</summary>
        public Vector2 Move => move;
    }
}
