using UnityEngine;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// A keeper's words, in the world (the Nov 24 second batch, item 4): a small panel in the kiosk's colours over its
    /// counter, turned to the camera, where what they say types out (and their voice plays, KioskVoice). No screen panel:
    /// it's in the scene, lit and blurred with it. Empty hides it.
    /// </summary>
    public class SpeechBubble : MonoBehaviour
    {
        /// <summary>How fast the words type out (characters a second), and the bubble's text size and width (canvas pixels;
        /// the canvas is 1 mm a pixel).</summary>
        public const float CharsPerSecond = 40f;
        public const int FontSize = 34;
        public const float Width = 760f, Pad = 22f, Scale = 0.001f;

        Canvas canvas;
        Image back, edge;
        Text name, words;
        string full = "";
        float shown, startedAt;

        /// <summary>What it says in full, and whether it's all typed out.</summary>
        public string Text => full;
        public bool Done => shown >= full.Length;
        public bool Showing => canvas != null && canvas.enabled && full.Length > 0;

        public static SpeechBubble Create(Transform parent, Vector3 localPos, string speaker, Color ink, Color body)
        {
            var go = new GameObject("Speech bubble", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var bubble = go.AddComponent<SpeechBubble>();
            bubble.Build(speaker, ink, body);
            return bubble;
        }

        void Build(string speaker, Color ink, Color body)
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

            edge = Panel(rt, new Color(ink.r, ink.g, ink.b, 0.85f), -3f);
            back = Panel(rt, new Color(body.r * 0.6f + 0.02f, body.g * 0.6f + 0.03f, body.b * 0.6f + 0.06f, 0.94f), 0f);
            name = Label(rt, font, speaker.ToUpperInvariant(), 24, ink, new Vector2(Pad, -Pad), FontStyle.Bold);
            words = Label(rt, font, "", FontSize, new Color(0.92f, 0.96f, 1f), new Vector2(Pad, -Pad - 34f), FontStyle.Normal);
            words.horizontalOverflow = HorizontalWrapMode.Wrap;
            words.rectTransform.sizeDelta = new Vector2(Width - 2f * Pad, 160f);
            canvas.enabled = false;
        }

        static Image Panel(RectTransform parent, Color color, float grow)
        {
            var go = new GameObject("Panel", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(grow, grow);
            rt.offsetMax = new Vector2(-grow, -grow);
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

        /// <summary>Says this (types it out from the start). Empty hides the bubble.</summary>
        public void Say(string text)
        {
            full = text ?? "";
            shown = 0f;
            startedAt = Time.unscaledTime;
            words.text = "";
            canvas.enabled = full.Length > 0;
            Fit();
        }

        /// <summary>The rest of it at once (a key while it types).</summary>
        public void Finish() => shown = full.Length;

        /// <summary>Its size: metres a canvas pixel (smaller up close).</summary>
        public void SetScale(float scale) => transform.localScale = Vector3.one * scale;

        /// <summary>Its rectangle, for the focus blur to keep sharp.</summary>
        public RectTransform Rect => (RectTransform)transform;

        // As tall as the words need.
        void Fit()
        {
            words.text = full;
            float h = Mathf.Ceil(words.preferredHeight);
            words.text = "";
            var rt = (RectTransform)transform;
            rt.sizeDelta = new Vector2(Width, Pad * 2f + 34f + h);
        }

        void LateUpdate()
        {
            if (!Showing) return;
            if (shown < full.Length)
            {
                shown = Mathf.Min(full.Length, shown + Time.unscaledDeltaTime * CharsPerSecond);
                words.text = full.Substring(0, Mathf.FloorToInt(shown));
            }
            // Square to the camera, so it reads without leaning.
            var cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;
        }
    }
}
