using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// Markers for the run's uplinks on the HUD: on screen, a diamond over the spot with its name and distance; off
    /// screen (or behind the camera), an arrow at the edge of the screen pointing the way. The gameplay plan named
    /// Hexloot-Games/hud-Indicator, which needs TextMeshPro, so this is our own, in uGUI like the rest of the HUD (the
    /// usual viewport projection, clamped to an inset rectangle). Built in code, under the HUD's fade.
    /// </summary>
    public class EdgeMarkers : MonoBehaviour
    {
        public struct Target
        {
            public Vector3 world;
            public Color color;
            public string label;
            /// <summary>0 to 1: dimmer for a closed uplink, flickering when the signal's almost gone.</summary>
            public float alpha;
        }

        /// <summary>Markers drawn last frame, and how many of them sat on the screen's edge.</summary>
        public int Shown { get; private set; }
        public int OnEdge { get; private set; }

        class Mark { public RectTransform rt; public Image icon; public Text label; }
        readonly List<Mark> marks = new List<Mark>();
        readonly List<Target> targets = new List<Target>();
        Canvas canvas;
        RectTransform layer;
        Sprite diamond, arrow;
        Font font;

        public static EdgeMarkers Create(GameHud hud)
        {
            var markers = hud.gameObject.AddComponent<EdgeMarkers>();
            markers.canvas = hud.GetComponent<Canvas>();
            var go = new GameObject("Edge markers", typeof(RectTransform));
            go.transform.SetParent(hud.transform, false);
            var fade = hud.transform.Find("Fade");
            if (fade != null) go.transform.SetSiblingIndex(fade.GetSiblingIndex());
            markers.layer = (RectTransform)go.transform;
            markers.layer.anchorMin = markers.layer.anchorMax = markers.layer.pivot = new Vector2(0.5f, 0.5f);
            markers.layer.sizeDelta = Vector2.zero;
            markers.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            markers.diamond = MakeSprite(false);
            markers.arrow = MakeSprite(true);
            return markers;
        }

        /// <summary>What to mark this frame (an empty list hides them all).</summary>
        public void Set(List<Target> list)
        {
            targets.Clear();
            if (list != null) targets.AddRange(list);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            Shown = OnEdge = 0;
            int used = 0;
            if (cam != null && canvas != null)
            {
                float scale = Mathf.Max(canvas.scaleFactor, 0.01f);
                var half = new Vector2(Screen.width, Screen.height) * 0.5f / scale;
                // The inset the edge arrows keep: clear of the compass at the top and the prompt at the bottom.
                var inner = new Rect(-half.x + 70f, -half.y + 170f, half.x * 2f - 140f, half.y * 2f - 170f - 190f);
                foreach (var t in targets)
                {
                    var sp = cam.WorldToScreenPoint(t.world + Vector3.up * 2.5f);
                    bool behind = sp.z < 0f;
                    var at = new Vector2(sp.x, sp.y) / scale - half;
                    if (behind) at = -at; // behind the camera the projection mirrors: point the other way
                    bool edge = behind || !inner.Contains(at);
                    float angle = 0f;
                    if (edge)
                    {
                        // Out from the inset's center along the way to the spot, until it meets the inset's edge.
                        var c = inner.center;
                        var d = at - c;
                        if (d.sqrMagnitude < 1f) d = Vector2.down; // right behind: point down, the way to turn around
                        float kx = Mathf.Abs(d.x) > 0.001f ? (inner.width * 0.5f) / Mathf.Abs(d.x) : float.MaxValue;
                        float ky = Mathf.Abs(d.y) > 0.001f ? (inner.height * 0.5f) / Mathf.Abs(d.y) : float.MaxValue;
                        at = c + d * Mathf.Min(kx, ky);
                        angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f; // the arrow sprite points up
                        OnEdge++;
                    }
                    var mark = Get(used++);
                    mark.rt.anchoredPosition = at;
                    mark.icon.sprite = edge ? arrow : diamond;
                    mark.icon.rectTransform.localEulerAngles = new Vector3(0f, 0f, angle);
                    mark.icon.rectTransform.sizeDelta = edge ? new Vector2(34f, 34f) : new Vector2(26f, 26f);
                    var color = t.color;
                    color.a = Mathf.Clamp01(t.alpha);
                    mark.icon.color = color;
                    var labelColor = Color.Lerp(t.color, Color.white, 0.45f);
                    labelColor.a = color.a;
                    mark.label.color = labelColor;
                    if (mark.label.text != t.label) GameFonts.Set(mark.label, t.label);
                    // The label sits on the inside of an edge arrow (growing inward from a side edge, slid clear of the
                    // corners on the top and bottom ones), and below a diamond.
                    var lrt = mark.label.rectTransform;
                    bool side = edge && (Mathf.Abs(at.x - inner.xMin) < 1f || Mathf.Abs(at.x - inner.xMax) < 1f);
                    if (side)
                    {
                        bool left = at.x < inner.center.x;
                        lrt.pivot = new Vector2(left ? 0f : 1f, 0.5f);
                        mark.label.alignment = left ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
                        lrt.anchoredPosition = new Vector2(left ? 28f : -28f, 0f);
                    }
                    else
                    {
                        lrt.pivot = new Vector2(0.5f, 0.5f);
                        mark.label.alignment = TextAnchor.MiddleCenter;
                        float x = Mathf.Clamp(at.x, -half.x + 170f, half.x - 170f) - at.x;
                        float y = !edge ? -34f : at.y > inner.center.y ? -40f : 40f;
                        lrt.anchoredPosition = new Vector2(x, y);
                    }
                    mark.rt.gameObject.SetActive(color.a > 0.02f);
                    if (color.a > 0.02f) Shown++;
                }
            }
            for (int i = used; i < marks.Count; i++) if (marks[i].rt.gameObject.activeSelf) marks[i].rt.gameObject.SetActive(false);
        }

        Mark Get(int i)
        {
            while (marks.Count <= i)
            {
                var go = new GameObject($"Marker {marks.Count + 1}", typeof(RectTransform));
                go.transform.SetParent(layer, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                var iconGo = new GameObject("Icon", typeof(RectTransform));
                iconGo.transform.SetParent(go.transform, false);
                var icon = iconGo.AddComponent<Image>();
                icon.raycastTarget = false;
                var labelGo = new GameObject("Label", typeof(RectTransform));
                labelGo.transform.SetParent(go.transform, false);
                var label = labelGo.AddComponent<Text>();
                label.font = font;
                label.fontSize = 20;
                label.alignment = TextAnchor.MiddleCenter;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                label.raycastTarget = false;
                labelGo.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
                label.rectTransform.sizeDelta = new Vector2(320f, 50f);
                marks.Add(new Mark { rt = rt, icon = icon, label = label });
            }
            return marks[i];
        }

        // A soft white diamond, or an arrowhead pointing up (the marker tints it).
        static Sprite MakeSprite(bool arrowhead)
        {
            const int n = 48;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = arrowhead ? "Edge arrow" : "Edge diamond", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float half = n * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = Mathf.Abs((x + 0.5f - half) / half), v = (y + 0.5f - half) / half; // u 0..1 across, v -1..1 up
                    float inside; // > 0 inside the shape, in the same units
                    if (arrowhead)
                    {
                        // A triangle with its tip at the top (v 0.9) and its base at v -0.8, minus a notch in the base.
                        float triangle = Mathf.Min((0.9f - v) / 1.7f * 0.8f - u, Mathf.Min(v + 0.8f, 0.9f - v));
                        float notch = Mathf.Min((-0.2f - v) / 0.6f * 0.5f - u, -0.2f - v);
                        inside = Mathf.Min(triangle, -notch);
                    }
                    else inside = 0.9f - (u + Mathf.Abs(v));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(inside * half + 0.5f)));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
