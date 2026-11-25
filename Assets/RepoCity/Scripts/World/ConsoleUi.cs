using UnityEngine;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// The parts the merge and link consoles are built from, in code: boxes, text, and frames around a tile (the cursor,
    /// the hint). Everything is centered on its spot and ignores the mouse (the consoles read the pointer themselves).
    /// </summary>
    public static class ConsoleUi
    {
        /// <summary>The band the consoles and the HUD's middle panel sit in: from just above Contribution Man's comm box
        /// along the bottom (CommBox) to just under the HUD's title and the compass at the top.</summary>
        public const float BandBottom = CommBox.Margin + CommBox.BoxHeight + 12f, BandTop = 90f;
        /// <summary>The middle of that band, from the middle of the screen, so the box never covers a console or a panel,
        /// and they never cover the title or the compass.</summary>
        public const float AboveComm = (BandBottom - BandTop) * 0.5f;

        /// <summary>
        /// Puts a console in the band between Contribution Man's comm box and the HUD's title, shrunk to fit where the band
        /// is shorter than the console (a little, at 1080 lines; more in a window wider than 16:9, which is shorter in the
        /// HUD's units), so its board and footer stay clear of the box and its top clear of the title.
        /// </summary>
        public static void FitAboveComm(RectTransform console)
        {
            if (!(console.parent is RectTransform canvas)) return;
            float room = canvas.rect.height - BandBottom - BandTop;
            float scale = Mathf.Clamp(room / Mathf.Max(1f, console.sizeDelta.y), 0.5f, 1f);
            if (!Mathf.Approximately(console.localScale.x, scale)) console.localScale = new Vector3(scale, scale, 1f);
            console.anchoredPosition = new Vector2(0f, AboveComm);
        }

        public static Image Box(Transform parent, string name, Vector2 at, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = size;
            return image;
        }

        /// <summary>
        /// Four bars around a tile. The sides fit between the top and bottom, so a see-through frame (the hint, pulsing)
        /// has no brighter corners where bars overlap.
        /// </summary>
        public static RectTransform Frame(Transform parent, string name, float edge, float bar, Color color, out Image[] bars)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var frame = (RectTransform)go.transform;
            frame.sizeDelta = new Vector2(edge, edge);
            bars = new[]
            {
                Box(frame, "Top", new Vector2(0f, edge * 0.5f), new Vector2(edge + bar, bar), color),
                Box(frame, "Bottom", new Vector2(0f, -edge * 0.5f), new Vector2(edge + bar, bar), color),
                Box(frame, "Left", new Vector2(-edge * 0.5f, 0f), new Vector2(bar, edge - bar), color),
                Box(frame, "Right", new Vector2(edge * 0.5f, 0f), new Vector2(bar, edge - bar), color),
            };
            return frame;
        }

        /// <summary>The hint's frame, pulsing: it brightens and grows a little, then fades back. Returns how far up the pulse is (0 to 1).</summary>
        public static float Pulse(RectTransform frame, Image[] bars, Color color)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(GameClock.UnscaledTime * 6f);
            color.a = Mathf.Lerp(0.35f, 1f, pulse);
            foreach (var bar in bars) bar.color = color;
            frame.localScale = Vector3.one * Mathf.Lerp(1f, 1.06f, pulse);
            return pulse;
        }

        /// <summary>One line of text, centered, as wide as it needs.</summary>
        public static Text Label(Transform parent, Font font, int size, Vector2 at, Color color)
        {
            var text = Words(parent, font, size, at, new Vector2(1200f, 60f), color, TextAnchor.MiddleCenter);
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return text;
        }

        /// <summary>Text in a box: it wraps at the box's width.</summary>
        public static Text Words(Transform parent, Font font, int size, Vector2 at, Vector2 box, Color color, TextAnchor align)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = align;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            go.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            var rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = box;
            return text;
        }
    }
}
