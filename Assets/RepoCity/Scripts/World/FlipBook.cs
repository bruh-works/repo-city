using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// A book read page by page, up close (the Nov 24 second batch, item 4): the Archive's bound Assessment 35-014. Two
    /// pages open side by side on the counter; turning one sweeps the right page over the spine to the left (a rigid
    /// page turning, its back showing the next page), like an e-book reader's. Pages not recovered yet are blank but
    /// for a note saying so. In the scene, built on a world-space canvas like the sheets (KioskSheet).
    /// </summary>
    public class FlipBook : MonoBehaviour
    {
        /// <summary>A page's size in canvas pixels (1 pixel = <see cref="Scale"/> metres), and how long a turn takes.</summary>
        public const float PageWidth = 620f, PageHeight = 860f, Pad = 44f, Scale = 0.0005f, TurnSeconds = 0.45f;

        readonly List<(string title, string text)> pages = new List<(string, string)>();
        Page left, right, turning, turningBack;
        RectTransform turner;
        int spread; // the left page's index (even)
        bool turningNow;

        /// <summary>The pages on show now (left, right; -1 none), how many there are, and whether a page is turning.</summary>
        public int LeftPage => spread;
        public int RightPage => spread + 1 < pages.Count ? spread + 1 : -1;
        public int Count => pages.Count;
        public bool Turning => turningNow;
        /// <summary>Its rectangle and half its height (metres), for the focus blur and the bubble over it.</summary>
        public RectTransform Rect => (RectTransform)transform;
        public float HalfHeight => (PageHeight + 40f) * Scale * 0.5f;
        /// <summary>For tests: what the left and right pages say.</summary>
        public string LeftText => left.Text;
        public string RightText => right.Text;

        sealed class Page
        {
            public RectTransform rt;
            public Text title, body;
            public string Text => title.text + "\n" + body.text;
            public void Show((string title, string text) page) { title.text = page.title; body.text = page.text; }
            public void Blank() { title.text = ""; body.text = ""; }
        }

        public static FlipBook Create(Transform parent, Color cover)
        {
            var go = new GameObject("Book", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var book = go.AddComponent<FlipBook>();
            book.Build(cover);
            return book;
        }

        void Build(Color cover)
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            gameObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
            var rt = (RectTransform)transform;
            rt.sizeDelta = new Vector2(PageWidth * 2f + 40f, PageHeight + 40f);
            rt.localScale = Vector3.one * Scale;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var c = new Color(Mathf.Clamp01(cover.r) * 0.45f, Mathf.Clamp01(cover.g) * 0.45f, Mathf.Clamp01(cover.b) * 0.5f, 1f);
            Fill(rt, "Cover", c, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            // (each page's middle, either side of the spine with a little gap)
            left = MakePage(rt, font, new Vector2(-(PageWidth * 0.5f + 10f), 0f));
            right = MakePage(rt, font, new Vector2(PageWidth * 0.5f + 10f, 0f));
            // The turning page: hinged on the spine (the middle), its front the old right page, its back the next left one.
            var hinge = new GameObject("Turning page", typeof(RectTransform));
            hinge.transform.SetParent(rt, false);
            turner = (RectTransform)hinge.transform;
            turner.sizeDelta = Vector2.zero;
            turner.anchoredPosition = Vector2.zero;
            // (both faces in the same place on the hinge, the back turned round: once the hinge has gone over, it reads)
            turning = MakePage(turner, font, new Vector2(PageWidth * 0.5f + 10f, 0f));
            turningBack = MakePage(turner, font, new Vector2(PageWidth * 0.5f + 10f, 0f));
            turningBack.rt.localRotation = Quaternion.Euler(0f, 180f, 0f);
            hinge.SetActive(false);
            var spine = Fill(rt, "Spine", c * 0.7f, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(-3f, 20f), new Vector2(3f, -20f));
            spine.transform.SetAsLastSibling();
        }

        static Image Fill(RectTransform parent, string name, Color color, Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offMin;
            rt.offsetMax = offMax;
            return image;
        }

        Page MakePage(RectTransform parent, Font font, Vector2 center)
        {
            var go = new GameObject("Page", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var paper = go.AddComponent<Image>();
            paper.color = new Color(0.94f, 0.94f, 0.9f, 1f);
            paper.raycastTarget = false;
            var rt = paper.rectTransform;
            rt.sizeDelta = new Vector2(PageWidth, PageHeight);
            rt.anchoredPosition = center;
            var p = new Page { rt = rt };
            p.title = Text(rt, font, 34, new Color(0.15f, 0.2f, 0.32f), FontStyle.Bold, new Vector2(Pad, -Pad), 50f);
            p.body = Text(rt, font, 25, new Color(0.1f, 0.12f, 0.16f), FontStyle.Normal, new Vector2(Pad, -Pad - 64f), PageHeight - 2f * Pad - 64f);
            p.body.horizontalOverflow = HorizontalWrapMode.Wrap;
            p.body.lineSpacing = 1.1f;
            p.body.supportRichText = true;
            return p;
        }

        static Text Text(RectTransform parent, Font font, int size, Color color, FontStyle style, Vector2 at, float height)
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
            rt.sizeDelta = new Vector2(PageWidth - 2f * Pad, height);
            return t;
        }

        /// <summary>The book's pages, in order (a page not recovered yet comes as its blank's words), opened at <paramref name="at"/>.</summary>
        public void SetPages(IList<(string title, string text)> list, int at = 0)
        {
            pages.Clear();
            if (list != null) pages.AddRange(list);
            spread = Mathf.Clamp(at - at % 2, 0, Mathf.Max(0, pages.Count - 1 - (pages.Count - 1) % 2));
            ShowSpread();
        }

        void ShowSpread()
        {
            if (spread < pages.Count) left.Show(pages[spread]); else left.Blank();
            if (spread + 1 < pages.Count) right.Show(pages[spread + 1]); else right.Blank();
        }

        /// <summary>Turns a page forward (+1) or back (-1). False at either end, or while one's turning.</summary>
        public bool Turn(int dir)
        {
            int next = spread + 2 * System.Math.Sign(dir);
            if (turningNow || dir == 0 || next < 0 || next >= pages.Count) return false;
            StartCoroutine(TurnPage(next, dir > 0));
            return true;
        }

        IEnumerator TurnPage(int next, bool forward)
        {
            turningNow = true;
            // Forward: the right page lifts and goes over to the left, showing the next left page on its back; the next
            // right page is under it. Back: the reverse, from the left.
            var oldSpread = spread;
            spread = next;
            if (forward)
            {
                turning.Show(oldSpread + 1 < pages.Count ? pages[oldSpread + 1] : ("", ""));
                turningBack.Show(pages[next]);
                if (next + 1 < pages.Count) right.Show(pages[next + 1]); else right.Blank();
            }
            else
            {
                turning.Show(pages[next + 1 < pages.Count ? next + 1 : next]);
                turningBack.Show(pages[oldSpread]);
                left.Show(pages[next]);
            }
            turner.gameObject.SetActive(true);
            for (float t = 0f; t < TurnSeconds; t += GameClock.UnscaledDelta)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / TurnSeconds);
                float angle = forward ? Mathf.Lerp(0f, -180f, k) : Mathf.Lerp(-180f, 0f, k);
                turner.localRotation = Quaternion.Euler(0f, angle, 0f);
                // The face that's toward the reader shows: the front for the first half, then its back.
                bool front = Mathf.Abs(angle) < 90f;
                turning.rt.gameObject.SetActive(front);
                turningBack.rt.gameObject.SetActive(!front);
                yield return null;
            }
            turner.gameObject.SetActive(false);
            ShowSpread();
            turningNow = false;
        }
    }
}
