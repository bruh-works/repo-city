using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// A phone's SKIP button (Nov 30, the user's phone test: the tap that turned the opening film's sound on skipped it).
    /// On a touch screen a bare tap on the opening film or the end credits no longer skips them; a tap on this does. It
    /// sits in the bottom right corner, a thumb's size, inside the safe area like the rest of the game (the page keeps the
    /// game clear of the notch and the home bar), in the touch controls' colours. Keys, clicks and pads skip as before.
    /// </summary>
    public class TouchSkip : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        /// <summary>Its size, and its gap from the bottom right corner, in reference units (1920 x 1080 canvases): at
        /// least 44 points tall on the smallest iPhone held sideways (Apple's least for a tap), about 52 on a 6.1-inch one.</summary>
        public static readonly Vector2 Size = new Vector2(270f, 130f), Margin = new Vector2(36f, 34f);
        static readonly Color Rest = new Color(0.02f, 0.06f, 0.05f, 0.62f), Held = new Color(0.1f, 0.42f, 0.2f, 0.8f);
        static Sprite pill, pillEdge;
        const int PillPixels = 128;
        // (the disc's corners, 63 pixels, drawn as half the button's height: its ends are half circles)
        static float EndsFit => (PillPixels * 0.5f - 1f) / (Size.y * 0.5f);

        Action skip;
        Image back;
        /// <summary>For tests: taps it has taken.</summary>
        public int Taps { get; private set; }
        public bool Shown => gameObject.activeInHierarchy;
        /// <summary>For tests: its middle on the screen (it's on an overlay canvas).</summary>
        public Vector2 ScreenPoint
        {
            get { var rt = (RectTransform)transform; return RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center)); }
        }

        /// <summary>A SKIP button in the bottom right of <paramref name="parent"/> (a full-screen overlay canvas's root),
        /// hidden until shown; a tap on it calls <paramref name="onSkip"/>. The canvas needs a GraphicRaycaster.</summary>
        public static TouchSkip Make(Transform parent, Action onSkip)
        {
            if (pill == null) { pill = Pill(false); pillEdge = Pill(true); }
            var go = new GameObject("Skip button", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-Margin.x, Margin.y);
            rt.sizeDelta = Size;
            var b = go.AddComponent<TouchSkip>();
            b.skip = onSkip;
            b.back = go.GetComponent<Image>();
            b.back.sprite = pill;
            b.back.type = Image.Type.Sliced;
            b.back.pixelsPerUnitMultiplier = EndsFit;
            b.back.color = Rest;

            var edge = new GameObject("Edge", typeof(RectTransform), typeof(Image));
            edge.transform.SetParent(rt, false);
            var ert = (RectTransform)edge.transform;
            ert.anchorMin = Vector2.zero; ert.anchorMax = Vector2.one; ert.offsetMin = ert.offsetMax = Vector2.zero;
            var ei = edge.GetComponent<Image>();
            ei.sprite = pillEdge;
            ei.type = Image.Type.Sliced;
            ei.pixelsPerUnitMultiplier = EndsFit;
            ei.color = new Color(0.47f, 0.95f, 0.6f, 0.85f);
            ei.raycastTarget = false;

            var label = new GameObject("Text", typeof(RectTransform));
            label.transform.SetParent(rt, false);
            var t = label.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = 42;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.color = new Color(0.86f, 1f, 0.9f, 0.95f);
            t.raycastTarget = false;
            t.text = "SKIP";
            var lrt = t.rectTransform;
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = lrt.offsetMax = Vector2.zero;
            go.SetActive(false);
            return b;
        }

        public void Show(bool on) { if (gameObject.activeSelf != on) gameObject.SetActive(on); }

        public void OnPointerDown(PointerEventData e) => back.color = Held;
        public void OnPointerUp(PointerEventData e) => back.color = Rest;
        public void OnPointerClick(PointerEventData e) { Taps++; skip?.Invoke(); }

        // A disc (or its ring), cut in nine so it stretches into a pill: its round ends shrink to fit the button's height.
        static Sprite Pill(bool hollow)
        {
            const int n = PillPixels;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = hollow ? "Skip edge" : "Skip back", wrapMode = TextureWrapMode.Clamp };
            float r = n * 0.5f - 1f, inner = r - 9f;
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
            const float half = n * 0.5f - 1f;
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                                 new Vector4(half, half, half, half));
        }
    }
}
