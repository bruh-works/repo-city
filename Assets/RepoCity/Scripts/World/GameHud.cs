using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>On-screen text and the black fade used when going in and out of buildings. Built in code.</summary>
    public class GameHud : MonoBehaviour
    {
        Text prompt, title, toast, help, menu, footnote, location, run;

        /// <summary>The run panel at the top left (clock, stage, Integrity, objective). Empty text hides it.</summary>
        public void SetRun(string text, Color color)
        {
            if (run.text != text) GameFonts.Set(run, text);
            run.color = color;
        }
        public string RunText => run.text;

        Image screenBack;
        Text screen;

        /// <summary>A panel in the middle of the screen (the commit log, a full-memory choice). Empty text hides it.</summary>
        public void SetScreen(string text)
        {
            if (screen.text != text)
            {
                GameFonts.Set(screen, text ?? "");
                if (!string.IsNullOrEmpty(text)) Log(Screens, text);
            }
            bool on = !string.IsNullOrEmpty(text);
            screen.enabled = on;
            screenBack.enabled = on;
            if (on) toast.text = ""; // nothing shows through the panel
        }
        public string ScreenText => screen.text;

        /// <summary>The middle panel's rectangle on the screen, in pixels from the bottom left (tests: it clears the comm box).</summary>
        public Rect PanelRect
        {
            get
            {
                var c = new Vector3[4];
                screenBack.rectTransform.GetWorldCorners(c);
                return new Rect(c[0].x, c[0].y, c[2].x - c[0].x, c[2].y - c[0].y);
            }
        }

        /// <summary>Small text at the bottom right: the map credit while Repo Man is in a real city.</summary>
        public void SetFootnote(string text) => GameFonts.Set(footnote, text);

        /// <summary>Where Repo Man is, above the footnote: the street he's on in a real city, and the city.</summary>
        public void SetLocation(string text) => GameFonts.Set(location, text);
        public string LocationText => location.text;
        /// <summary>The font the location line is drawn in (Repo City Han for a Chinese street name).</summary>
        public Font LocationFont => location.font;

        /// <summary>A list shown in the middle of the screen (the elevator panel). Empty text hides it.</summary>
        public void SetMenu(string text)
        {
            GameFonts.Set(menu, text ?? "");
            bool on = !string.IsNullOrEmpty(text);
            menuBack.enabled = on && InfoShown;
            if (on) FitMenu();
        }
        public string MenuText => menu.text;
        Image fade, menuBack;

        /// <summary>The elevator panel's padding inside its frame, and its least gap from the screen's sides (reference
        /// pixels).</summary>
        public const float MenuPad = 28f, MenuSide = 40f;

        // The panel: its text's own size, padded; placed and shrunk to fit (MenuLayout).
        void FitMenu()
        {
            var size = new Vector2(menu.preferredWidth + 2f * MenuPad, menu.preferredHeight + 2f * MenuPad);
            var rt = menuBack.rectTransform;
            rt.sizeDelta = size;
            rt.anchoredPosition = MenuLayout(((RectTransform)transform).rect.size, size, out float scale);
            if (!Mathf.Approximately(rt.localScale.x, scale)) rt.localScale = new Vector3(scale, scale, 1f);
        }

        /// <summary>
        /// Where the elevator panel goes on a HUD canvas this size (reference units, which follow the window: narrower than
        /// 1920 in a narrow window, shorter than 1080 in a wide one): centered across, and in the middle of the room between
        /// what's along the bottom (Contribution Man's comm box, the minimap, his face) and the title at the top; shrunk
        /// (<paramref name="scale"/>) where the room is smaller than the panel. Returns its center from the canvas's middle.
        /// </summary>
        public static Vector2 MenuLayout(Vector2 canvas, Vector2 size, out float scale)
        {
            float bottom = MenuBottom, top = canvas.y - ConsoleUi.BandTop;
            float roomH = Mathf.Max(top - bottom, 1f), roomW = Mathf.Max(canvas.x - 2f * MenuSide, 1f);
            scale = Mathf.Min(1f, Mathf.Min(roomW / Mathf.Max(size.x, 1f), roomH / Mathf.Max(size.y, 1f)));
            return new Vector2(0f, (bottom + top) * 0.5f - canvas.y * 0.5f);
        }

        /// <summary>The lowest the elevator panel goes (reference units from the bottom): over the comm box, the minimap and
        /// his face.</summary>
        public static float MenuBottom => Mathf.Max(ConsoleUi.BandBottom, Mathf.Max(MiniMap.Margin + MiniMap.Size, CommBox.AvatarLift)) + 12f;

        /// <summary>For tests: the elevator panel's rectangle on the screen, in pixels from the bottom left (empty when it's
        /// hidden).</summary>
        public Rect MenuRect
        {
            get
            {
                if (!menuBack.enabled) return Rect.zero;
                var c = new Vector3[4];
                menuBack.rectTransform.GetWorldCorners(c);
                return new Rect(c[0].x, c[0].y, c[2].x - c[0].x, c[2].y - c[0].y);
            }
        }
        float toastUntil;

        public static GameHud Create()
        {
            var go = new GameObject("HUD");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var hud = go.AddComponent<GameHud>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            hud.title = MakeText(go.transform, font, 34, TextAnchor.UpperCenter, new Vector2(0.5f, 1f), new Vector2(0, -40), new Color(0.75f, 1f, 0.8f));
            hud.prompt = MakeText(go.transform, font, 30, TextAnchor.LowerCenter, new Vector2(0.5f, 0f), new Vector2(0, 120), Color.white);
            // Notices: one line at the top right, just under the compass and clear of the title under it and of the middle
            // of the screen. A long one is drawn smaller (down to 15), never on a second line (OneLine joins and cuts).
            hud.toast = MakeText(go.transform, font, 26, TextAnchor.UpperRight, new Vector2(1f, 1f), new Vector2(-30f, -98f), new Color(0.45f, 1f, 0.55f));
            hud.toast.rectTransform.sizeDelta = new Vector2(NoticeWidth, 32f);
            hud.toast.horizontalOverflow = HorizontalWrapMode.Wrap;
            hud.toast.verticalOverflow = VerticalWrapMode.Truncate;
            hud.toast.resizeTextForBestFit = true;
            hud.toast.resizeTextMinSize = 15;
            hud.toast.resizeTextMaxSize = 26;
            // The controls line starts past the minimap in the bottom-left corner.
            hud.help = MakeText(go.transform, font, 20, TextAnchor.LowerLeft, new Vector2(0f, 0f), new Vector2(MiniMap.Side + MiniMap.Size + 18f, 24), new Color(0.55f, 0.65f, 0.7f));
            hud.help.text = "WASD move   Shift sprint/boost   Ctrl walk   Space jump   E interact   H hoverboard   M map   L logbook   Mouse look (click to capture, Esc to release)";
            // The elevator panel: a framed box in the console colors, its list inside from the top left.
            var menuGo = new GameObject("Menu panel", typeof(RectTransform));
            menuGo.transform.SetParent(go.transform, false);
            hud.menuBack = menuGo.AddComponent<Image>();
            hud.menuBack.color = new Color(0.01f, 0.03f, 0.02f, 0.94f);
            hud.menuBack.raycastTarget = false;
            var mrt = hud.menuBack.rectTransform;
            mrt.anchorMin = mrt.anchorMax = mrt.pivot = new Vector2(0.5f, 0.5f);
            var frame = menuGo.AddComponent<Outline>();
            frame.effectColor = new Color(0.2f, 1f, 0.6f, 0.8f); // the consoles' glowing edge
            frame.effectDistance = new Vector2(3f, -3f);
            hud.menuBack.enabled = false;
            hud.menu = MakeText(menuGo.transform, font, 30, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(MenuPad, -MenuPad), new Color(0.75f, 1f, 0.8f));
            hud.footnote = MakeText(go.transform, font, 18, TextAnchor.LowerRight, new Vector2(1f, 0f), new Vector2(-30, 24), new Color(0.55f, 0.65f, 0.7f));
            hud.location = MakeText(go.transform, font, 32, TextAnchor.LowerRight, new Vector2(1f, 0f), new Vector2(-30, 54), new Color(0.75f, 1f, 0.8f));
            hud.run = MakeText(go.transform, font, 28, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(30, -24), new Color(0.62f, 1f, 0.7f));
            hud.run.verticalOverflow = VerticalWrapMode.Overflow;

            var backGo = new GameObject("Screen panel");
            backGo.transform.SetParent(go.transform, false);
            hud.screenBack = backGo.AddComponent<Image>();
            hud.screenBack.color = new Color(0.01f, 0.03f, 0.02f, 0.97f);
            hud.screenBack.raycastTarget = false;
            var brt = hud.screenBack.rectTransform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(1240, 700);
            // Above the middle of the screen, in the band over Contribution Man's comm box, so the box never covers it.
            brt.anchoredPosition = new Vector2(0f, ConsoleUi.AboveComm);
            hud.screen = MakeText(go.transform, font, 28, TextAnchor.UpperLeft, new Vector2(0.5f, 0.5f), new Vector2(0f, ConsoleUi.AboveComm), new Color(0.7f, 1f, 0.76f));
            hud.screen.rectTransform.sizeDelta = new Vector2(1160, 640);
            hud.screen.horizontalOverflow = HorizontalWrapMode.Wrap;
            hud.screen.verticalOverflow = VerticalWrapMode.Overflow;
            hud.screenBack.enabled = hud.screen.enabled = false;
            hud.menu.horizontalOverflow = HorizontalWrapMode.Overflow;
            hud.menu.verticalOverflow = VerticalWrapMode.Overflow;

            var fadeGo = new GameObject("Fade");
            fadeGo.transform.SetParent(go.transform, false);
            hud.fade = fadeGo.AddComponent<Image>();
            hud.fade.color = new Color(0f, 0f, 0f, 0f);
            hud.fade.raycastTarget = false;
            var rt = hud.fade.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            return hud;
        }

        static Text MakeText(Transform parent, Font font, int size, TextAnchor anchor, Vector2 pivot, Vector2 offset, Color color)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            var rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = pivot;
            rt.anchoredPosition = offset;
            rt.sizeDelta = new Vector2(1600, 200);
            return text;
        }

        /// <summary>Whether the in-game text is showing (not under the title screen, the pause menu or the film).</summary>
        public bool InfoShown { get; private set; } = true;

        /// <summary>The controls line's rectangle on the screen, in pixels from the bottom left (tests: it clears the minimap).</summary>
        public Rect HelpRect
        {
            get
            {
                var rt = help.rectTransform;
                var c = new Vector3[4];
                rt.GetWorldCorners(c);
                float scale = rt.lossyScale.x;
                return new Rect(c[0].x, c[0].y, help.preferredWidth * scale, help.preferredHeight * scale);
            }
        }

        /// <summary>Shows or hides the in-game text (prompt, title, toast, control hints); the fade stays.</summary>
        public void ShowInfo(bool visible)
        {
            InfoShown = visible;
            foreach (var t in new[] { prompt, title, toast, help, menu, footnote, location, run }) t.enabled = visible;
            menuBack.enabled = visible && menu.text.Length > 0;
        }

        public void SetPrompt(string text) => GameFonts.Set(prompt, text);
        public void SetTitle(string text) => GameFonts.Set(title, text);

        /// <summary>How far below the top of the screen the title sits (it moves down while the compass shows).</summary>
        public void SetTitleTop(float y)
        {
            var rt = title.rectTransform;
            if (!Mathf.Approximately(rt.anchoredPosition.y, y)) rt.anchoredPosition = new Vector2(0f, y);
        }

        /// <summary>A notice: one line at the top right (a longer one's lines are joined and it's cut short; the whole of
        /// anything long goes into the Logbook instead).</summary>
        public void Toast(string text, float seconds = 2.5f)
        {
            text = OneLine(text);
            GameFonts.Set(toast, text);
            toastUntil = Time.unscaledTime + seconds;
            if (!string.IsNullOrEmpty(text)) Log(Toasts, text);
        }

        /// <summary>For tests: the last thousand toasts and middle panels shown, so a sweep can check that none of them
        /// carried Contribution Man's words (his go through his comm box, CommBox).</summary>
        public readonly List<string> Toasts = new List<string>(), Screens = new List<string>();

        /// <summary>How long a notice can run, in characters, and how wide it can be (reference pixels).</summary>
        public const int NoticeLength = 96;
        public const float NoticeWidth = 900f;

        /// <summary>For tests: the notice showing now ("" none) and its rectangle on the screen, in pixels from the bottom
        /// left (the text's own width, right-aligned in its box).</summary>
        public string NoticeText => toast.text;
        public Rect NoticeRect
        {
            get
            {
                var c = new Vector3[4];
                toast.rectTransform.GetWorldCorners(c);
                float scale = toast.rectTransform.lossyScale.x, w = Mathf.Min(toast.preferredWidth * scale, c[2].x - c[0].x);
                return new Rect(c[2].x - w, c[0].y, w, c[2].y - c[0].y);
            }
        }

        /// <summary>A piece of text cut to at most <paramref name="max"/> characters ("..." where it's cut).</summary>
        public static string Clip(string text, int max) =>
            string.IsNullOrEmpty(text) || text.Length <= max ? text ?? "" : text.Substring(0, max - 3).TrimEnd() + "...";

        /// <summary>Text as a notice shows it: no markup, its lines joined, cut to <see cref="NoticeLength"/>.</summary>
        public static string OneLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var t = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", "").Replace("\r", "");
            t = System.Text.RegularExpressions.Regex.Replace(t, @"\s*\n\s*", "   ").Trim();
            return t.Length <= NoticeLength ? t : t.Substring(0, NoticeLength - 3).TrimEnd() + "...";
        }

        static void Log(List<string> log, string text)
        {
            if (log.Count >= 1000) log.RemoveAt(0);
            log.Add(text);
        }

        float commLift = -1f;

        /// <summary>
        /// While Contribution Man's comm box is up (0 gone .. 1 all the way in): the prompt moves up over the box, the
        /// controls line under it fades out, and the street and map credit in the corner move up over his face.
        /// </summary>
        public void LiftForComm(float amount)
        {
            if (Mathf.Approximately(commLift, amount)) return;
            commLift = amount;
            prompt.rectTransform.anchoredPosition = new Vector2(0f, Mathf.Lerp(120f, CommBox.Margin + CommBox.BoxHeight + 40f, amount));
            location.rectTransform.anchoredPosition = new Vector2(-30f, 54f + CommBox.AvatarLift * amount);
            footnote.rectTransform.anchoredPosition = new Vector2(-30f, 24f + CommBox.AvatarLift * amount);
            var c = help.color;
            c.a = 1f - amount;
            help.color = c;
        }

        /// <summary>0 = clear, 1 = black.</summary>
        public float Fade
        {
            get => fade.color.a;
            set => fade.color = new Color(0f, 0f, 0f, Mathf.Clamp01(value));
        }

        void Update()
        {
            if (toast.text.Length > 0 && Time.unscaledTime > toastUntil) toast.text = "";
        }
    }
}
