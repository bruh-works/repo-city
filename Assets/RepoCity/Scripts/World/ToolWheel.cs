using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// The tool circle at the bottom middle of the HUD (Nov 24 second batch): Revert and Patch. It shows only while one of
    /// them is any use (an Overwriter close by, or Integrity down with a Patch Module carried), and its middle opens it: a
    /// click on it while the pointer is free, Q, or the left trigger. Then the tools fan out around it, Patch on the left
    /// and Revert on the right (as the shoulder buttons are), each with its state (ready, recharging, how many), and a
    /// click on one uses it. F and R (and the shoulder buttons) use them straight away, open or not. While it's open the
    /// pointer is free for it (ThirdPersonCamera.LendPointer); Q again, Esc or B closes it, and Q gives the mouse back to
    /// the camera if it had it. Built in code, on the HUD's canvas; its circles are drawn into two small textures here.
    /// </summary>
    public class ToolWheel : MonoBehaviour
    {
        /// <summary>The middle circle's size, a tool's, and how far out the tools fan (reference pixels).</summary>
        public const float HubSize = 84f, OptionSize = 92f, Spread = 112f;
        /// <summary>The tools' angle above the horizontal, either side of the middle (degrees).</summary>
        public const float FanAngle = 22f;
        /// <summary>How long it stays up after its tools stop being any use (no flicker at the edge of the range).</summary>
        public const float Linger = 1.5f;

        static readonly Color Back = new Color(0.035f, 0.05f, 0.12f, 0.9f);
        static readonly Color HubRing = new Color(0.5f, 0.85f, 1f);
        static readonly Color RevertColor = new Color(0.55f, 0.85f, 1f);
        static readonly Color PatchColor = new Color(0.4f, 1f, 0.6f);
        static readonly Color Idle = new Color(0.45f, 0.5f, 0.6f);
        static readonly Color Ink = new Color(0.88f, 0.94f, 1f);

        /// <summary>A tool picked on the circle (a click on it).</summary>
        public Action onRevert, onPatch;

        sealed class Tool
        {
            public RectTransform rt;
            public Image back, ring, charge;
            public Text name, key, state;
            public bool exists, useful, ready;
        }

        RectTransform root, hub;
        Image hubBack, hubRing;
        Text hubLabel, hubKey;
        Tool patch, revert;
        float open01, lingerUntil, pulse;
        bool wanted, relock;

        /// <summary>On screen (its middle at least).</summary>
        public bool Shown { get; private set; }
        /// <summary>Its tools fanned out.</summary>
        public bool Open { get; private set; }
        /// <summary>For tests: what each tool shows ("" when it isn't on this run), and how many times each was picked here.</summary>
        public string RevertText => revert.exists ? $"{revert.name.text} {revert.key.text} {revert.state.text}" : "";
        public string PatchText => patch.exists ? $"{patch.name.text} {patch.key.text} {patch.state.text}" : "";
        public int Picked { get; private set; }
        /// <summary>Where its middle is, from the bottom of the canvas (GameHud moves it up over his comm box).</summary>
        public float HubY => root != null ? root.anchoredPosition.y : 0f;
        /// <summary>The top of what's showing, from the bottom of the canvas (the prompt goes above it).</summary>
        public float Top => !Shown ? 0f : HubY + Mathf.Max(HubSize * 0.5f, open01 * (Mathf.Sin(FanAngle * Mathf.Deg2Rad) * Spread + OptionSize * 0.5f));

        /// <summary>For tests: the middle's rectangle on the screen, in pixels from the bottom left.</summary>
        public Rect HubRect
        {
            get
            {
                var c = new Vector3[4];
                hub.GetWorldCorners(c);
                return new Rect(c[0].x, c[0].y, c[2].x - c[0].x, c[2].y - c[0].y);
            }
        }

        public static ToolWheel Create(Transform canvas, Font font)
        {
            var go = new GameObject("Tool circle", typeof(RectTransform));
            go.transform.SetParent(canvas, false);
            var wheel = go.AddComponent<ToolWheel>();
            wheel.Build(font);
            return wheel;
        }

        void Build(Font font)
        {
            root = (RectTransform)transform;
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(HubSize, HubSize);
            patch = MakeTool("Patch", "PATCH", "R", font);
            revert = MakeTool("Revert", "REVERT", "F", font);

            hub = NewRect("Middle", root, HubSize);
            hubBack = Circle(hub, Disc, Back);
            hubRing = Circle(hub, Ring, HubRing);
            hubLabel = Label(hub, font, "TOOLS", 15, Ink, new Vector2(0f, 8f), FontStyle.Bold);
            hubKey = Label(hub, font, "Q", 14, HubRing, new Vector2(0f, -13f), FontStyle.Bold);
            SetVisible(false);
        }

        Tool MakeTool(string name, string label, string key, Font font)
        {
            var t = new Tool { rt = NewRect(name, root, OptionSize) };
            t.back = Circle(t.rt, Disc, Back);
            t.charge = Circle(t.rt, Ring, new Color(1f, 1f, 1f, 0.18f));
            t.charge.type = Image.Type.Filled;
            t.charge.fillMethod = Image.FillMethod.Radial360;
            t.charge.fillOrigin = (int)Image.Origin360.Top;
            t.charge.fillClockwise = true;
            t.ring = Circle(t.rt, Ring, Idle);
            t.ring.type = Image.Type.Filled;
            t.ring.fillMethod = Image.FillMethod.Radial360;
            t.ring.fillOrigin = (int)Image.Origin360.Top;
            t.ring.fillClockwise = true;
            // Inside the circle, top down: its name, its key, its state (ready, recharging, how many).
            t.name = Label(t.rt, font, label, 13, Ink, new Vector2(0f, 22f), FontStyle.Bold);
            t.key = Label(t.rt, font, key, 26, Ink, new Vector2(0f, 1f), FontStyle.Bold);
            t.state = Label(t.rt, font, "", 13, Ink, new Vector2(0f, -22f), FontStyle.Bold);
            return t;
        }

        /// <summary>
        /// Each frame, from the run: whether the circle may show at all (play, outdoors, a run or an incident), and its tools:
        /// Revert (on this run or not, any use now, and its recharge left of how long), Patch (carried or not, any use now,
        /// and how many). It shows while either is any use, and a little longer.
        /// </summary>
        public void Set(bool allowed, bool revertOn, bool revertUseful, float revertWait, float revertCooldown,
                        bool patchOn, bool patchUseful, int patches)
        {
            revert.exists = revertOn;
            revert.useful = revertOn && revertUseful;
            revert.ready = revertOn && revertWait <= 0f;
            patch.exists = patchOn;
            patch.useful = patchOn && patchUseful && patches > 0;
            patch.ready = patches > 0;
            if (allowed && (revert.useful || patch.useful)) lingerUntil = GameClock.UnscaledTime + Linger;
            wanted = allowed && GameClock.UnscaledTime < lingerUntil && (revert.exists || patch.exists);

            revert.state.text = !revertOn ? "" : revert.ready ? "ready" : $"{Mathf.CeilToInt(revertWait)} s";
            revert.ring.fillAmount = !revertOn ? 0f : revert.ready ? 1f : 1f - Mathf.Clamp01(revertWait / Mathf.Max(revertCooldown, 0.01f));
            revert.ring.color = revert.ready ? (revert.useful ? RevertColor : Dim(RevertColor)) : Idle;
            patch.state.text = !patchOn ? "" : patches > 0 ? $"x{patches}" : "none";
            patch.ring.fillAmount = 1f;
            patch.ring.color = patch.useful ? PatchColor : patches > 0 ? Dim(PatchColor) : Idle;
            hubKey.text = Buttons.Tools; // (each name for the hands in use)
            patch.key.text = Buttons.Patch;
            revert.key.text = Buttons.Revert;
        }

        static Color Dim(Color c) => new Color(c.r * 0.6f, c.g * 0.6f, c.b * 0.6f, 1f);

        void Update()
        {
            if (Shown != wanted) SetVisible(wanted);
            if (!Shown)
            {
                if (Open) Close(false);
                open01 = 0f;
                return;
            }
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            var mouse = Pointer.current; // (the mouse, or a finger on a phone)
            bool free = Cursor.lockState != CursorLockMode.Locked;
            Vector2 at = mouse != null ? mouse.position.ReadValue() : new Vector2(-1f, -1f);
            bool overHub = free && mouse != null && RectTransformUtility.RectangleContainsScreenPoint(hub, at, null);
            Tool over = null;
            if (Open && free && mouse != null)
                foreach (var t in new[] { patch, revert })
                    if (t.exists && Over(t, at)) over = t;
            // The pointer is the circle's while it's open, or over its middle: a click there doesn't grab the mouse.
            if (Open || overHub || over != null) ThirdPersonCamera.LendPointer();
            bool click = mouse != null && mouse.press.wasPressedThisFrame;
            bool toggle = (kb != null && kb.qKey.wasPressedThisFrame) || (pad != null && pad.leftTrigger.wasPressedThisFrame) || (click && overHub);
            if (toggle)
            {
                if (Open) Close(kb != null && kb.qKey.wasPressedThisFrame);
                else OpenUp(!free);
            }
            else if (click && over != null) Pick(over);

            open01 = Mathf.MoveTowards(open01, Open ? 1f : 0f, GameClock.UnscaledDelta / 0.14f);
            pulse += GameClock.UnscaledDelta;
            Place(patch, -1f, over == patch);
            Place(revert, 1f, over == revert);
            // The middle breathes while a tool is any use and it's closed.
            float glow = Open ? 1f : 0.65f + 0.35f * Mathf.Sin(pulse * 4f);
            hubRing.color = new Color(HubRing.r, HubRing.g, HubRing.b, glow);
            hub.localScale = Vector3.one * (overHub ? 1.08f : 1f);
        }

        // A tool's place: out from the middle as the circle opens, on its side (-1 left, 1 right), a touch bigger under the pointer.
        void Place(Tool t, float side, bool hover)
        {
            bool on = t.exists && open01 > 0.001f;
            if (t.rt.gameObject.activeSelf != on) t.rt.gameObject.SetActive(on);
            if (!on) return;
            float a = FanAngle * Mathf.Deg2Rad;
            float ease = 1f - (1f - open01) * (1f - open01);
            t.rt.anchoredPosition = new Vector2(side * Mathf.Cos(a), Mathf.Sin(a)) * Spread * ease;
            t.rt.localScale = Vector3.one * (Mathf.Lerp(0.3f, 1f, ease) * (hover ? 1.08f : 1f));
            var c = t.back.color;
            c.a = Back.a * ease;
            t.back.color = c;
        }

        static bool Over(Tool t, Vector2 screen) => t.rt.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint(t.rt, screen, null);

        void OpenUp(bool hadMouse)
        {
            Open = true;
            relock = hadMouse;
            ThirdPersonCamera.LendPointer();
            GameSounds.Play("toggle", 0.5f);
        }

        /// <summary>Folds the tools back in; <paramref name="giveMouseBack"/>: the camera gets the mouse again if it had it.</summary>
        public void Close(bool giveMouseBack)
        {
            if (!Open) return;
            Open = false;
            if (giveMouseBack && relock) Cursor.lockState = CursorLockMode.Locked;
            relock = false;
        }

        void Pick(Tool t)
        {
            Picked++;
            if (t == revert) onRevert?.Invoke();
            else onPatch?.Invoke();
        }

        /// <summary>For tests: Q, as if pressed (opens or closes it while it shows); and a click on a tool (0 Patch, 1 Revert).</summary>
        public void TestToggle()
        {
            if (!Shown) return;
            if (Open) Close(false); else OpenUp(false);
        }
        public void TestPick(int tool)
        {
            var t = tool == 0 ? patch : revert;
            if (Open && t.exists) Pick(t);
        }

        void SetVisible(bool on)
        {
            Shown = on;
            hub.gameObject.SetActive(on);
            if (!on)
            {
                patch.rt.gameObject.SetActive(false);
                revert.rt.gameObject.SetActive(false);
            }
        }

        // ---------- building ----------

        static RectTransform NewRect(string name, Transform parent, float size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            return rt;
        }

        static Image Circle(RectTransform parent, Sprite sprite, Color color)
        {
            var go = new GameObject(sprite.name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return image;
        }

        static Text Label(RectTransform parent, Font font, string text, int size, Color color, Vector2 at, FontStyle style)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.text = text;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.7f);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(160f, size * 1.4f);
            return t;
        }

        static Sprite disc, ring;
        /// <summary>A filled circle and a ring (white; tinted by the Image), drawn once.</summary>
        public static Sprite Disc => disc != null ? disc : disc = MakeCircle("Disc", 0f);
        public static Sprite Ring => ring != null ? ring : ring = MakeCircle("Ring", 0.86f);

        static Sprite MakeCircle(string name, float inner)
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            float c = (n - 1) * 0.5f, r = n * 0.5f - 1f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = Mathf.Clamp01(r - d + 0.5f); // a pixel of soft edge outside
                    if (inner > 0f) a *= Mathf.Clamp01(d - inner * r + 0.5f); // and inside, for the ring
                    px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            sprite.name = name;
            return sprite;
        }
    }
}
