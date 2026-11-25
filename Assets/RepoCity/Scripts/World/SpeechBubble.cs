using UnityEngine;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// A keeper's words, in the world (the Nov 24 second batch, item 4; restyled Nov 25, since nothing at the counters
    /// should read as a see-through screen panel): a speech balloon of opaque paper with a thick outline in the kiosk's
    /// colour, the keeper's name on a tab at its top, and a tail down to them at the counter. Turned to the camera, it
    /// types out what they say (their voice plays, KioskKeeper); it's in the scene, lit and blurred with it. Empty hides it.
    /// </summary>
    public class SpeechBubble : MonoBehaviour
    {
        /// <summary>How fast the words type out (characters a second), and the balloon's text size and widths (canvas
        /// pixels): at the counter, and up close (beside what's open, so narrower).</summary>
        public const float CharsPerSecond = 40f;
        public const int FontSize = 40;
        public const float Width = 760f, CloseWidth = 600f;
        public const float Pad = 28f, Scale = 0.001f, Outline = 8f, Radius = 30f, TabHeight = 50f;
        /// <summary>Paper a touch darker than white (it shouldn't bloom), and the ink on it.</summary>
        public static readonly Color Paper = new Color(0.9f, 0.88f, 0.82f), Ink = new Color(0.09f, 0.1f, 0.14f);

        Canvas canvas;
        RectTransform tailEdge, tailFill, tab;
        Text name, words;
        string full = "";
        float shown, width = Width;
        static Sprite round;

        /// <summary>What it says in full, and whether it's all typed out.</summary>
        public string Text => full;
        public bool Done => shown >= full.Length;
        public bool Showing => canvas != null && canvas.enabled && full.Length > 0;
        public bool TailShown => tailFill != null && tailFill.gameObject.activeSelf;

        public static SpeechBubble Create(Transform parent, Vector3 localPos, string speaker, Color ink, Color body)
        {
            var go = new GameObject("Speech bubble", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var bubble = go.AddComponent<SpeechBubble>();
            bubble.Build(speaker, ink);
            return bubble;
        }

        void Build(string speaker, Color ink)
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 3f; // crisp text up close
            var rt = (RectTransform)transform;
            rt.pivot = new Vector2(0.5f, 0f); // placed by its bottom's middle; it grows upward
            rt.sizeDelta = new Vector2(Width, 200f);
            rt.localScale = Vector3.one * Scale;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var accent = new Color(Mathf.Clamp01(ink.r), Mathf.Clamp01(ink.g), Mathf.Clamp01(ink.b), 1f);
            var line = new Color(accent.r * 0.62f, accent.g * 0.62f, accent.b * 0.62f, 1f);

            // Back to front: the outline, the tail's outline, the paper, the tail's paper (which opens the outline where
            // the tail joins), the name tab, the words.
            Rounded(rt, line, -Outline, Radius + Outline);
            tailEdge = Tail(rt, line, 52f + Outline * 2.2f);
            Rounded(rt, Paper, 0f, Radius);
            tailFill = Tail(rt, Paper, 52f);

            tab = new GameObject("Name tab", typeof(RectTransform)).GetComponent<RectTransform>();
            tab.SetParent(rt, false);
            tab.anchorMin = tab.anchorMax = new Vector2(0f, 1f);
            tab.pivot = new Vector2(0f, 0.5f);
            tab.anchoredPosition = new Vector2(Pad - 8f, 0f); // across the top edge
            var tabEdge = Rounded(tab, line, -4f, 18f + 4f);
            var tabFace = Rounded(tab, accent, 0f, 18f);
            name = Label(tab, font, speaker.ToUpperInvariant(), 28, Ink, new Vector2(16f, -8f), FontStyle.Bold);
            tab.sizeDelta = new Vector2(Mathf.Ceil(name.preferredWidth) + 32f, TabHeight);

            words = Label(rt, font, "", FontSize, Ink, new Vector2(Pad, -(TabHeight * 0.5f + 12f)), FontStyle.Normal);
            words.horizontalOverflow = HorizontalWrapMode.Wrap;
            words.lineSpacing = 1.05f;
            SetWidth(Width);
            canvas.enabled = false;
        }

        // A rounded panel filling its parent (grown by <grow> on every side), its corners this many canvas pixels round.
        static Image Rounded(RectTransform parent, Color color, float grow, float radius)
        {
            var go = new GameObject("Panel", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.sprite = RoundSprite();
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = Radius / Mathf.Max(1f, radius);
            image.color = color;
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(grow, grow);
            rt.offsetMax = new Vector2(-grow, -grow);
            return image;
        }

        // The tail: a long diamond centred on the bottom edge, near the left, its lower half the point.
        static RectTransform Tail(RectTransform parent, Color color, float side)
        {
            var holder = new GameObject("Tail", typeof(RectTransform)).GetComponent<RectTransform>();
            holder.SetParent(parent, false);
            holder.anchorMin = holder.anchorMax = Vector2.zero;
            holder.sizeDelta = Vector2.zero;
            holder.anchoredPosition = new Vector2(Pad + 84f, 0f);
            holder.localScale = new Vector3(0.7f, 1.55f, 1f);
            var go = new GameObject("Point", typeof(RectTransform));
            go.transform.SetParent(holder, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            image.rectTransform.sizeDelta = new Vector2(side, side);
            image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            return holder;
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
            t.alignment = TextAnchor.UpperLeft;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(Width - 2f * Pad, size * 1.4f);
            return t;
        }

        // A rounded square (white, soft-edged), sliced so its corners keep their size.
        static Sprite RoundSprite()
        {
            if (round != null) return round;
            const int n = 64;
            const float r = Radius;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(r - (x + 0.5f), (x + 0.5f) - (n - r)));
                    float dy = Mathf.Max(0f, Mathf.Max(r - (y + 0.5f), (y + 0.5f) - (n - r)));
                    float a = Mathf.Clamp01(r + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            tex.Apply();
            round = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
            return round;
        }

        /// <summary>Says this (types it out from the start). Empty hides the balloon.</summary>
        public void Say(string text)
        {
            full = text ?? "";
            shown = 0f;
            words.text = "";
            canvas.enabled = full.Length > 0;
            Fit();
        }

        /// <summary>The rest of it at once (a key while it types).</summary>
        public void Finish() => shown = full.Length;

        /// <summary>Its size: metres a canvas pixel (smaller up close).</summary>
        public void SetScale(float scale) => transform.localScale = Vector3.one * scale;

        /// <summary>Its width in canvas pixels (the words wrap to it).</summary>
        public void SetWidth(float w)
        {
            width = w;
            words.rectTransform.sizeDelta = new Vector2(width - 2f * Pad, words.rectTransform.sizeDelta.y);
            Fit();
        }

        /// <summary>The tail down to the keeper: at the counter; up close they're out of the shot.</summary>
        public void SetTail(bool on)
        {
            tailEdge.gameObject.SetActive(on);
            tailFill.gameObject.SetActive(on);
        }

        /// <summary>Its rectangle (the paper; the tail hangs under it), for placing it and for the focus blur.</summary>
        public RectTransform Rect => (RectTransform)transform;

        /// <summary>How far the tail reaches under the paper (canvas pixels).</summary>
        public float TailReach => TailShown ? (52f + Outline * 2.2f) * 0.7071f * 1.55f : 0f;

        // As tall as the words need: the tab's half over the top, the words, the padding.
        void Fit()
        {
            words.text = full;
            float h = Mathf.Ceil(words.preferredHeight);
            words.text = full.Substring(0, Mathf.Min(full.Length, Mathf.FloorToInt(shown)));
            var rt = (RectTransform)transform;
            rt.sizeDelta = new Vector2(width, TabHeight * 0.5f + 12f + h + Pad);
        }

        void LateUpdate()
        {
            if (!Showing) return;
            if (shown < full.Length)
            {
                shown = Mathf.Min(full.Length, shown + GameClock.UnscaledDelta * CharsPerSecond);
                words.text = full.Substring(0, Mathf.FloorToInt(shown));
            }
            // Square to the camera, so it reads without leaning.
            var cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;
        }
    }
}
