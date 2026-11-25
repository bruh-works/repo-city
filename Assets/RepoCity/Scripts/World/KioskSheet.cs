using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// What a counter item shows up close (the Nov 24 second batch, item 4): a sheet in the world, held up over the counter
    /// in front of the item. Paper (pale, dark ink) for notes and the Ledger, or a lit screen (dark, glowing ink) for the
    /// Relay's receiver. It shows a list with the one picked out, or one note in full. In the scene, not on the screen:
    /// the focus blur leaves it sharp and softens what's around it.
    /// </summary>
    public class KioskSheet : MonoBehaviour
    {
        /// <summary>The sheet's size in canvas pixels (1 pixel = <see cref="Scale"/> metres): a page, portrait.</summary>
        public const float Width = 840f, Height = 1060f, Pad = 54f, Scale = 0.0005f;
        public enum Look { Paper, Screen }

        Canvas canvas;
        Image back, edge;
        Text title, body;
        readonly List<string> rows = new List<string>();

        /// <summary>For tests: its title and what it says (its list, or its note).</summary>
        public string TitleText => title.text;
        public string BodyText => body.text;
        public bool Shown => canvas != null && canvas.enabled;

        public static KioskSheet Create(Transform parent, Look look, Color accent)
        {
            var go = new GameObject("Sheet", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var sheet = go.AddComponent<KioskSheet>();
            sheet.Build(look, accent);
            return sheet;
        }

        void Build(Look look, Color accent)
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            gameObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
            var rt = (RectTransform)transform;
            rt.sizeDelta = new Vector2(Width, Height);
            rt.localScale = Vector3.one * Scale;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            bool paper = look == Look.Paper;
            var a = new Color(Mathf.Clamp01(accent.r), Mathf.Clamp01(accent.g), Mathf.Clamp01(accent.b));
            if (!paper) Fill(rt, new Color(0.09f, 0.09f, 0.11f, 1f), -30f); // the display's casing
            edge = Fill(rt, paper ? new Color(a.r * 0.5f, a.g * 0.5f, a.b * 0.5f, 1f) : new Color(a.r, a.g, a.b, 1f), -6f);
            back = Fill(rt, paper ? new Color(0.93f, 0.95f, 0.97f, 1f) : new Color(0.02f, 0.04f, 0.07f, 1f), 0f);
            var ink = paper ? new Color(0.08f, 0.11f, 0.18f) : new Color(0.72f, 0.92f, 1f);
            title = Label(rt, font, 40, paper ? new Color(a.r * 0.45f, a.g * 0.45f, a.b * 0.55f) : a, new Vector2(Pad, -Pad), FontStyle.Bold);
            body = Label(rt, font, 30, ink, new Vector2(Pad, -Pad - 70f), FontStyle.Normal);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.supportRichText = true;
            body.lineSpacing = 1.12f;
            body.rectTransform.sizeDelta = new Vector2(Width - 2f * Pad, Height - 2f * Pad - 70f);
            canvas.enabled = false;
        }

        static Image Fill(RectTransform parent, Color color, float grow)
        {
            var go = new GameObject("Fill", typeof(RectTransform));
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

        static Text Label(RectTransform parent, Font font, int size, Color color, Vector2 at, FontStyle style)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = TextAnchor.UpperLeft;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(Width - 2f * Pad, size * 1.5f);
            return t;
        }

        /// <summary>Held up in the world here, facing <paramref name="toward"/> (the camera's side).</summary>
        public void Place(Vector3 at, Vector3 toward)
        {
            transform.position = at;
            var away = at - toward;
            if (away.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up); // square to the eye
        }

        /// <summary>Its rectangle and half its height (metres), for the focus blur and the bubble over it.</summary>
        public RectTransform Rect => (RectTransform)transform;
        public float HalfHeight => Height * Scale * 0.5f;

        /// <summary>A list: its rows, the one picked out marked; a window of it around the pick when it's long.</summary>
        public void ShowList(string heading, IList<string> items, int picked, string empty = "", int window = 13)
        {
            canvas.enabled = true;
            title.text = heading;
            if (items == null || items.Count == 0) { body.text = empty; return; }
            int from = Mathf.Clamp(picked - window / 2, 0, Mathf.Max(0, items.Count - window));
            var sb = new System.Text.StringBuilder();
            for (int i = from; i < items.Count && i < from + window; i++)
                sb.Append(i == picked ? "<b>>  " : "    ").Append(items[i]).Append(i == picked ? "</b>" : "").Append('\n');
            body.text = sb.ToString().TrimEnd('\n');
        }

        /// <summary>One note in full.</summary>
        public void ShowNote(string heading, string text)
        {
            canvas.enabled = true;
            title.text = heading;
            body.text = text;
        }

        public void Hide() => canvas.enabled = false;

        /// <summary>For tests and the focus: its middle and its corners on the screen (pixels from the bottom left).</summary>
        public Rect ScreenRect(Camera cam)
        {
            var c = new Vector3[4];
            ((RectTransform)transform).GetWorldCorners(c);
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var p in c)
            {
                var s = cam.WorldToScreenPoint(p);
                x0 = Mathf.Min(x0, s.x); y0 = Mathf.Min(y0, s.y); x1 = Mathf.Max(x1, s.x); y1 = Mathf.Max(y1, s.y);
            }
            return new Rect(x0, y0, x1 - x0, y1 - y0);
        }
    }
}
