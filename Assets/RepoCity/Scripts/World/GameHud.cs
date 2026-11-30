using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// On-screen text and the black fade used when going in and out of buildings. Built in code. During a run (the Nov 24
    /// second batch): the run box at the top left (what this is and where, over the objective and the memory carried),
    /// the time left to extract in big bold figures at the top middle, the Window and Integrity bars at the bottom left
    /// beside the minimap (in its corner when it's hidden), and the tool circle at the bottom middle (ToolWheel). The
    /// controls are on the pause menu's Controls page, not on screen.
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        Text prompt, title, toast, menu, footnote, location;

        // ---------- the run box (top left) ----------

        /// <summary>The run box's place and size (reference pixels): its gap from the top left, its padding, the accent
        /// stripe down its left, and how wide its text may run.</summary>
        public const float BoxSide = 24f, BoxPad = 14f, AccentWidth = 6f, BoxMinWidth = 360f, BoxMaxWidth = 680f;
        /// <summary>The HUD's boxes: a deep blue, apart from the city's greens; their text, and the place in a run's header.</summary>
        public static readonly Color BoxColor = new Color(0.035f, 0.05f, 0.12f, 0.86f);
        public static readonly Color BoxInk = new Color(0.86f, 0.92f, 1f);
        public static readonly Color PlaceInk = new Color(0.55f, 0.8f, 1f);

        Image runBox, runAccent, runRule;
        Text runHeader, runBody;
        string runHeaderText = "", runBodyText = "";

        /// <summary>
        /// The run box at the top left: a header row (what this is, and where: a mission and its city and country) over
        /// the body (the objective, the memory carried, alerts and tips). Both empty hide it. The accent stripe is the run's
        /// state (calm, warning, danger).
        /// </summary>
        public void SetRunBox(string header, string body, Color accent)
        {
            header ??= "";
            body ??= "";
            if (header != runHeaderText || body != runBodyText)
            {
                runHeaderText = header;
                runBodyText = body;
                GameFonts.Set(runHeader, header);
                GameFonts.Set(runBody, body);
                FitRunBox();
            }
            if (runAccent.color != accent)
            {
                runAccent.color = accent;
                runRule.color = new Color(accent.r, accent.g, accent.b, 0.35f);
            }
        }

        /// <summary>What the run box says, without its markup: the header's line, then the body's.</summary>
        public string RunText => Plain(runHeaderText.Length == 0 ? runBodyText : runBodyText.Length == 0 ? runHeaderText : runHeaderText + "\n" + runBodyText);
        public string RunHeader => Plain(runHeaderText);

        /// <summary>For tests: the run box's rectangle on the screen, in pixels from the bottom left (empty when it's hidden).</summary>
        public Rect RunBoxRect => runBox.gameObject.activeSelf && runBox.enabled ? ScreenRect(runBox.rectTransform) : Rect.zero;
        public Color RunBoxColor => runBox.color;

        // Its size from its text: as wide as the longest line (within limits; longer ones wrap), as tall as both parts.
        void FitRunBox()
        {
            bool any = runHeaderText.Length > 0 || runBodyText.Length > 0;
            if (runBox.gameObject.activeSelf != any) runBox.gameObject.SetActive(any);
            if (!any) return;
            runHeader.horizontalOverflow = runBody.horizontalOverflow = HorizontalWrapMode.Overflow;
            float wide = Mathf.Max(runHeaderText.Length > 0 ? runHeader.preferredWidth : 0f, runBodyText.Length > 0 ? runBody.preferredWidth : 0f);
            float inner = Mathf.Clamp(Mathf.Ceil(wide) + 2f, BoxMinWidth, BoxMaxWidth);
            runHeader.horizontalOverflow = runBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            var hr = runHeader.rectTransform;
            var br = runBody.rectTransform;
            hr.sizeDelta = br.sizeDelta = new Vector2(inner, 10f);
            float hh = runHeaderText.Length > 0 ? Mathf.Ceil(runHeader.preferredHeight) : 0f;
            float bh = runBodyText.Length > 0 ? Mathf.Ceil(runBody.preferredHeight) : 0f;
            float gap = hh > 0f && bh > 0f ? 12f : 0f;
            float left = AccentWidth + BoxPad;
            hr.anchoredPosition = new Vector2(left, -BoxPad);
            hr.sizeDelta = new Vector2(inner, hh);
            br.anchoredPosition = new Vector2(left, -(BoxPad + hh + gap));
            br.sizeDelta = new Vector2(inner, bh);
            runRule.enabled = gap > 0f;
            var rr = runRule.rectTransform;
            rr.anchoredPosition = new Vector2(left, -(BoxPad + hh + gap * 0.5f));
            rr.sizeDelta = new Vector2(inner, 1f);
            runBox.rectTransform.sizeDelta = new Vector2(left + inner + BoxPad, BoxPad + hh + gap + bh + BoxPad);
        }

        // ---------- the clock (top middle) ----------

        /// <summary>The clock's label and figures (reference pixels): sizes, and the height of the two together.</summary>
        public const int ClockSize = 64, ClockLabelSize = 17;
        public const float ClockHeight = 96f;
        /// <summary>The plate behind the clock (in the HUD's blue, so the figures read over the city's signs).</summary>
        public const float ClockPlateWidth = 300f, ClockPlateHeight = ClockHeight + 14f;
        Text clock, clockLabel;
        Image clockPlate;
        float clockTop = -24f;

        /// <summary>The time left to extract, in big bold figures at the top middle, with its label over it. Empty hides it.</summary>
        public void SetClock(string time, string label, Color color)
        {
            time ??= "";
            if (clock.text != time) clock.text = time;
            if (clockLabel.text != (label ?? "")) clockLabel.text = label ?? "";
            clock.color = color;
            bool on = time.Length > 0 && InfoShown;
            if (clock.enabled != on) clock.enabled = clockLabel.enabled = clockPlate.enabled = on;
        }
        /// <summary>For tests: the plate behind the clock's label and figures (pixels from the bottom left).</summary>
        public Rect ClockPlateRect => clockPlate.enabled ? ScreenRect(clockPlate.rectTransform) : Rect.zero;
        public string ClockText => clock.text;
        public bool ClockShown => clock.enabled && clock.text.Length > 0;
        /// <summary>For tests: the figures are bold, and their rectangle on the screen (pixels from the bottom left).</summary>
        public bool ClockBold => clock.fontStyle == FontStyle.Bold;
        public int ClockFontSize => clock.fontSize;
        public Rect ClockRect
        {
            get
            {
                var r = ScreenRect(clock.rectTransform);
                float scale = clock.rectTransform.lossyScale.x, w = clock.preferredWidth * scale;
                return new Rect(r.center.x - w * 0.5f, r.yMax - clock.preferredHeight * scale, w, clock.preferredHeight * scale);
            }
        }

        /// <summary>How far below the top of the screen the clock starts (under the compass while it shows).</summary>
        public void SetClockTop(float y)
        {
            if (Mathf.Approximately(clockTop, y)) return;
            clockTop = y;
            clockPlate.rectTransform.anchoredPosition = new Vector2(0f, y + 8f);
            clockLabel.rectTransform.anchoredPosition = new Vector2(0f, y);
            clock.rectTransform.anchoredPosition = new Vector2(0f, y - ClockLabelSize - 6f);
            if (shiftPlate != null) shiftPlate.rectTransform.anchoredPosition = new Vector2(0f, ShiftPlateTop);
        }

        // ---------- the SHIFT bar (right under the clock, in an uplink's ring and through the push) ----------

        /// <summary>The SHIFT bar's plate (reference pixels): as wide as the clock's, its gap under it, its padding, height
        /// and bar.</summary>
        public const float ShiftGap = 6f, ShiftPad = 12f, ShiftPlateHeight = 52f, ShiftBarThickness = 12f;
        /// <summary>The bar's fill: the HUD's green, #39D353.</summary>
        public static readonly Color ShiftGreen = new Color32(0x39, 0xD3, 0x53, 0xFF);
        /// <summary>How long the full bar flashes (seconds).</summary>
        public const float ShiftFlash = 0.9f;
        Image shiftPlate, shiftFill;
        Outline shiftEdge;
        Text shiftLabel, shiftSeconds;
        bool shiftOn, shiftWasFull;
        float shiftFlashAt = -100f;
        float ShiftPlateTop => clockTop + 8f - ClockPlateHeight - ShiftGap;
        static readonly Color ShiftEdgeColor = new Color(0.4f, 0.6f, 1f, 0.28f);

        /// <summary>
        /// The SHIFT bar under the clock: "HOLD SHIFT" over a dim track that fills green while Shift is held, the push's
        /// seconds left at its right (none before the push). Full, it flashes green and reads "SHIFTED".
        /// </summary>
        public void SetShiftBar(bool show, float fill, bool full, int seconds)
        {
            shiftOn = show;
            bool on = show && InfoShown;
            if (shiftPlate.gameObject.activeSelf != on) shiftPlate.gameObject.SetActive(on);
            if (!show) { shiftWasFull = false; return; }
            if (full && !shiftWasFull) shiftFlashAt = GameClock.UnscaledTime;
            shiftWasFull = full;
            float w = Mathf.Round((ClockPlateWidth - 2f * ShiftPad) * Mathf.Clamp01(full ? 1f : fill));
            var frt = shiftFill.rectTransform;
            if (!Mathf.Approximately(frt.sizeDelta.x, w)) frt.sizeDelta = new Vector2(w, ShiftBarThickness);
            string label = full ? "<b>SHIFTED</b>" : "<b>HOLD SHIFT</b>";
            if (shiftLabel.text != label) shiftLabel.text = label;
            string secs = seconds >= 0 ? $"{seconds} s" : "";
            if (shiftSeconds.text != secs) shiftSeconds.text = secs;
            shiftLabel.color = full ? ShiftGreen : BoxInk;
            ShiftFlashing(full);
        }

        // The full bar's flash: the fill and the plate's edge pulse bright green, then settle.
        void ShiftFlashing(bool full)
        {
            float t = GameClock.UnscaledTime - shiftFlashAt;
            bool flashing = full && t < ShiftFlash;
            float pulse = flashing ? 0.5f + 0.5f * Mathf.Cos(t * Mathf.PI * 2f / 0.3f) : 0f;
            shiftFill.color = Color.Lerp(ShiftGreen, new Color(0.85f, 1f, 0.88f), pulse);
            shiftEdge.effectColor = full ? Color.Lerp(new Color(ShiftGreen.r, ShiftGreen.g, ShiftGreen.b, 0.55f), new Color(0.75f, 1f, 0.8f, 1f), pulse) : ShiftEdgeColor;
            shiftEdge.effectDistance = flashing ? new Vector2(3f, -3f) : new Vector2(1.5f, -1.5f);
        }

        /// <summary>For tests: the SHIFT bar's plate on the screen (pixels from the bottom left), its words, and how full it's drawn.</summary>
        public bool ShiftBarShown => shiftPlate.gameObject.activeSelf;
        public Rect ShiftBarRect => shiftPlate.gameObject.activeSelf ? ScreenRect(shiftPlate.rectTransform) : Rect.zero;
        public string ShiftBarText => Plain(shiftLabel.text + "   " + shiftSeconds.text).Trim();
        public float ShiftBarDrawn => shiftFill.rectTransform.sizeDelta.x / (ClockPlateWidth - 2f * ShiftPad);
        public Color ShiftBarColor => shiftFill.color;

        void BuildShiftBar(Transform parent, Font font)
        {
            shiftPlate = Panel(parent, "SHIFT bar", new Color(BoxColor.r, BoxColor.g, BoxColor.b, 0.96f), new Vector2(0.5f, 1f));
            var prt = shiftPlate.rectTransform;
            prt.sizeDelta = new Vector2(ClockPlateWidth, ShiftPlateHeight);
            prt.anchoredPosition = new Vector2(0f, ShiftPlateTop);
            shiftEdge = shiftPlate.gameObject.AddComponent<Outline>();
            shiftEdge.effectColor = ShiftEdgeColor;
            shiftEdge.effectDistance = new Vector2(1.5f, -1.5f);
            float inner = ClockPlateWidth - 2f * ShiftPad;
            shiftLabel = BoxText(prt, font, 17, BoxInk);
            shiftLabel.rectTransform.anchoredPosition = new Vector2(ShiftPad, -7f);
            shiftLabel.rectTransform.sizeDelta = new Vector2(inner, 22f);
            shiftSeconds = BoxText(prt, font, 17, new Color(0.75f, 0.85f, 1f, 0.9f));
            var srt = shiftSeconds.rectTransform;
            srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(1f, 1f);
            srt.anchoredPosition = new Vector2(-ShiftPad, -7f);
            srt.sizeDelta = new Vector2(inner, 22f);
            shiftSeconds.alignment = TextAnchor.UpperRight;
            var track = Panel(prt, "Track", new Color(0f, 0f, 0f, 0.6f), new Vector2(0f, 0f)); // the HUD's dim track
            var trt = track.rectTransform;
            trt.anchoredPosition = new Vector2(ShiftPad, 10f);
            trt.sizeDelta = new Vector2(inner, ShiftBarThickness);
            shiftFill = Panel(trt, "Fill", ShiftGreen, new Vector2(0f, 0.5f));
            shiftFill.rectTransform.anchorMin = shiftFill.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            shiftFill.rectTransform.sizeDelta = new Vector2(0f, ShiftBarThickness);
            shiftPlate.gameObject.SetActive(false);
        }

        // ---------- the bars (bottom left) ----------

        /// <summary>The bars' block (reference pixels): its padding, a bar's length and thickness, a row's height, and how
        /// high it sits: over Contribution Man's comm box, beside the minimap.</summary>
        public const float BarsPad = 8f, BarLength = 320f, BarThickness = 10f, BarRow = 34f;
        public const float BarsBottom = CommBox.Margin + CommBox.BoxHeight + 10f;
        /// <summary>Where the bars start from the left: beside the minimap, or in its corner while it's hidden.</summary>
        public const float BarsBesideMap = MiniMap.Side + MiniMap.Size + 16f, BarsInCorner = MiniMap.Side;

        RectTransform bars;
        Image windowFill, integrityFill, integrityLag;
        Text windowLabel, integrityLabel;
        readonly List<Image> windowTicks = new List<Image>();
        float barsX = BarsBesideMap, barsTarget = BarsBesideMap, lag = 1f, integrityShown = 1f;
        bool barsOn;

        static readonly Color[] StageColors =
        {
            new Color(0.3f, 0.85f, 0.8f), new Color(0.95f, 0.85f, 0.35f), new Color(1f, 0.6f, 0.25f), new Color(1f, 0.32f, 0.3f),
        };

        /// <summary>
        /// The Window and Integrity bars, during a run: the window left (its stages marked where they change, coloured by
        /// the stage it's in, named beside its label) and Integrity (green, amber under 60, red under 30, with a pale
        /// trail where it just fell). They sit beside the minimap, and slide into its corner while it's hidden.
        /// </summary>
        public void SetBars(bool show, float window, int stage, string stageName, IReadOnlyList<float> stageStarts,
                            float integrity, int integrityValue, bool mapShown)
        {
            barsOn = show;
            bool on = show && InfoShown;
            if (bars.gameObject.activeSelf != on) bars.gameObject.SetActive(on);
            barsTarget = mapShown ? BarsBesideMap : BarsInCorner;
            if (!show) { lag = integrityShown = 1f; return; }
            window = Mathf.Clamp01(window);
            integrity = Mathf.Clamp01(integrity);
            stage = Mathf.Clamp(stage, 0, StageColors.Length - 1);
            Fill(windowFill, window);
            windowFill.color = StageColors[stage];
            string wl = $"<b>WINDOW</b>   {stageName}";
            if (windowLabel.text != wl) windowLabel.text = wl;
            // The stage changes, along the bar (it empties from the right): where the remaining time crosses each one.
            for (int i = 0; i < windowTicks.Count; i++)
            {
                float at = stageStarts != null && i + 1 < stageStarts.Count ? 1f - stageStarts[i + 1] : -1f;
                windowTicks[i].enabled = at > 0f && at < 1f;
                if (at > 0f) windowTicks[i].rectTransform.anchoredPosition = new Vector2(at * BarLength, 0f);
            }
            if (integrity < integrityShown) lag = Mathf.Max(lag, integrityShown); // the trail starts where it was
            integrityShown = integrity;
            Fill(integrityFill, integrity);
            integrityFill.color = integrityValue <= 30 ? StageColors[3] : integrityValue <= 60 ? StageColors[2] : new Color(0.35f, 0.95f, 0.5f);
            string il = $"<b>INTEGRITY</b>   {integrityValue}";
            if (integrityLabel.text != il) integrityLabel.text = il;
        }

        static void Fill(Image fill, float amount)
        {
            var rt = fill.rectTransform;
            float w = Mathf.Round(BarLength * amount);
            if (!Mathf.Approximately(rt.sizeDelta.x, w)) rt.sizeDelta = new Vector2(w, BarThickness);
        }

        /// <summary>For tests: the bars' block on the screen (pixels from the bottom left), and how full each bar is.</summary>
        public Rect BarsRect => bars.gameObject.activeSelf ? ScreenRect(bars) : Rect.zero;
        public bool BarsShown => bars.gameObject.activeSelf;
        public float WindowFill => windowFill.rectTransform.sizeDelta.x / BarLength;
        public float IntegrityFill => integrityFill.rectTransform.sizeDelta.x / BarLength;
        public string BarsText => Plain(windowLabel.text + "\n" + integrityLabel.text);
        /// <summary>For tests: where the bars are headed from the left (reference pixels), and where they are.</summary>
        public float BarsTarget => barsTarget;
        public float BarsX => barsX;

        // ---------- the tool circle (bottom middle) ----------

        /// <summary>Revert and Patch, at the bottom middle, while one's any use (ToolWheel).</summary>
        public ToolWheel Wheel { get; private set; }

        // ---------- the rest ----------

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
        public Rect PanelRect => ScreenRect(screenBack.rectTransform);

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
            // (in a run, under the clock's plate: inside a building it's at the top with the building's name)
            float topMargin = ClockShown ? Mathf.Max(ConsoleUi.BandTop, -clockTop - 8f + ClockPlateHeight + 12f) : ConsoleUi.BandTop;
            rt.anchoredPosition = MenuLayout(((RectTransform)transform).rect.size, size, out float scale, topMargin);
            if (!Mathf.Approximately(rt.localScale.x, scale)) rt.localScale = new Vector3(scale, scale, 1f);
        }

        /// <summary>
        /// Where the elevator panel goes on a HUD canvas this size (reference units, which follow the window: narrower than
        /// 1920 in a narrow window, shorter than 1080 in a wide one): centered across, and in the middle of the room between
        /// what's along the bottom (Contribution Man's comm box, the minimap, his face) and the title at the top; shrunk
        /// (<paramref name="scale"/>) where the room is smaller than the panel. Returns its center from the canvas's middle.
        /// <paramref name="topMargin"/>: how far down from the top it may start (lower in a run, under the clock).
        /// </summary>
        public static Vector2 MenuLayout(Vector2 canvas, Vector2 size, out float scale, float topMargin = ConsoleUi.BandTop)
        {
            float bottom = MenuBottom, top = canvas.y - topMargin;
            float roomH = Mathf.Max(top - bottom, 1f), roomW = Mathf.Max(canvas.x - 2f * MenuSide, 1f);
            scale = Mathf.Min(1f, Mathf.Min(roomW / Mathf.Max(size.x, 1f), roomH / Mathf.Max(size.y, 1f)));
            return new Vector2(0f, (bottom + top) * 0.5f - canvas.y * 0.5f);
        }

        /// <summary>The lowest the elevator panel goes (reference units from the bottom): over the comm box, the minimap and
        /// his face.</summary>
        public static float MenuBottom => Mathf.Max(ConsoleUi.BandBottom, Mathf.Max(MiniMap.Margin + MiniMap.Size, CommBox.AvatarLift)) + 12f;

        /// <summary>For tests: the elevator panel's rectangle on the screen, in pixels from the bottom left (empty when it's
        /// hidden).</summary>
        public Rect MenuRect => menuBack.enabled ? ScreenRect(menuBack.rectTransform) : Rect.zero;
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
            hud.BuildRunBox(go.transform, font);
            hud.BuildClock(go.transform, font);
            hud.BuildShiftBar(go.transform, font);
            hud.BuildBars(go.transform, font);
            hud.Wheel = ToolWheel.Create(go.transform, font);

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
            hud.LayoutBottom();
            return hud;
        }

        void BuildRunBox(Transform parent, Font font)
        {
            runBox = Panel(parent, "Run box", BoxColor, new Vector2(0f, 1f));
            runBox.rectTransform.anchoredPosition = new Vector2(BoxSide, -BoxSide);
            var edge = runBox.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(0.4f, 0.6f, 1f, 0.28f);
            edge.effectDistance = new Vector2(1.5f, -1.5f);
            runAccent = Panel(runBox.rectTransform, "Accent", Color.white, new Vector2(0f, 1f));
            var art = runAccent.rectTransform;
            art.anchorMin = new Vector2(0f, 0f);
            art.anchorMax = new Vector2(0f, 1f);
            art.pivot = new Vector2(0f, 0.5f);
            art.anchoredPosition = Vector2.zero;
            art.sizeDelta = new Vector2(AccentWidth, 0f);
            runRule = Panel(runBox.rectTransform, "Rule", Color.white, new Vector2(0f, 1f));
            runHeader = BoxText(runBox.rectTransform, font, 26, BoxInk);
            runBody = BoxText(runBox.rectTransform, font, 23, BoxInk);
            runBody.lineSpacing = 1.08f;
            runBox.gameObject.SetActive(false);
        }

        void BuildClock(Transform parent, Font font)
        {
            clockPlate = Panel(parent, "Clock plate", new Color(BoxColor.r, BoxColor.g, BoxColor.b, 0.96f), new Vector2(0.5f, 1f));
            clockPlate.rectTransform.sizeDelta = new Vector2(ClockPlateWidth, ClockPlateHeight);
            clockPlate.rectTransform.anchoredPosition = new Vector2(0f, clockTop + 8f);
            var edge = clockPlate.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(0.4f, 0.6f, 1f, 0.28f);
            edge.effectDistance = new Vector2(1.5f, -1.5f);
            clockPlate.enabled = false;
            clockLabel = MakeText(parent, font, ClockLabelSize, TextAnchor.UpperCenter, new Vector2(0.5f, 1f), new Vector2(0f, clockTop), new Color(0.75f, 0.85f, 1f, 0.9f));
            clockLabel.fontStyle = FontStyle.Bold;
            clockLabel.rectTransform.sizeDelta = new Vector2(600f, ClockLabelSize * 1.5f);
            clock = MakeText(parent, font, ClockSize, TextAnchor.UpperCenter, new Vector2(0.5f, 1f), new Vector2(0f, clockTop - ClockLabelSize - 6f), Color.white);
            clock.fontStyle = FontStyle.Bold;
            clock.rectTransform.sizeDelta = new Vector2(600f, ClockSize * 1.3f);
            var shadow = clock.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            shadow.effectDistance = new Vector2(3f, -3f);
            clock.enabled = clockLabel.enabled = false;
        }

        void BuildBars(Transform parent, Font font)
        {
            var back = Panel(parent, "Bars", BoxColor, Vector2.zero);
            bars = back.rectTransform;
            bars.sizeDelta = new Vector2(BarLength + 2f * BarsPad, 2f * BarRow + 2f * BarsPad - 4f);
            bars.anchoredPosition = new Vector2(barsX, BarsBottom);
            var edge = back.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(0.4f, 0.6f, 1f, 0.28f);
            edge.effectDistance = new Vector2(1.5f, -1.5f);
            // Top row: the window; bottom row: Integrity. Each: its label over its bar.
            windowFill = Bar(bars, font, BarsPad + BarRow, out windowLabel, out _);
            for (int i = 0; i < 3; i++)
            {
                var tick = Panel(windowFill.rectTransform.parent, "Stage change", new Color(0.02f, 0.03f, 0.06f, 0.95f), new Vector2(0.5f, 0.5f));
                var trt = tick.rectTransform;
                trt.anchorMin = trt.anchorMax = new Vector2(0f, 0.5f);
                trt.sizeDelta = new Vector2(2f, BarThickness + 6f);
                windowTicks.Add(tick);
            }
            integrityFill = Bar(bars, font, BarsPad, out integrityLabel, out integrityLag);
            bars.gameObject.SetActive(false);
        }

        // A row: its label, and a bar under it (a dark track, a fill from the left, and behind it a pale trail).
        Image Bar(RectTransform parent, Font font, float bottom, out Text label, out Image trail)
        {
            label = MakeText(parent, font, 15, TextAnchor.LowerLeft, Vector2.zero, new Vector2(BarsPad, bottom + BarThickness + 3f), new Color(0.78f, 0.86f, 1f));
            label.rectTransform.sizeDelta = new Vector2(BarLength, 20f);
            var track = Panel(parent, "Track", new Color(0f, 0f, 0f, 0.6f), Vector2.zero);
            var trt = track.rectTransform;
            trt.anchoredPosition = new Vector2(BarsPad, bottom);
            trt.sizeDelta = new Vector2(BarLength, BarThickness);
            trail = Panel(trt, "Trail", new Color(1f, 1f, 1f, 0.5f), new Vector2(0f, 0.5f));
            trail.rectTransform.anchorMin = trail.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            trail.rectTransform.sizeDelta = new Vector2(0f, BarThickness);
            var fill = Panel(trt, "Fill", Color.white, new Vector2(0f, 0.5f));
            fill.rectTransform.anchorMin = fill.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            fill.rectTransform.sizeDelta = new Vector2(BarLength, BarThickness);
            return fill;
        }

        static Image Panel(Transform parent, string name, Color color, Vector2 pivot)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = pivot;
            return image;
        }

        static Text BoxText(RectTransform parent, Font font, int size, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAnchor.UpperLeft;
            text.supportRichText = true;
            text.raycastTarget = false;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.55f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            var rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            return text;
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

        /// <summary>Where a piece of a screen-space canvas is on the screen (pixels from the bottom left).</summary>
        public static Rect ScreenRect(RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            return new Rect(c[0].x, c[0].y, c[2].x - c[0].x, c[2].y - c[0].y);
        }

        static string Plain(string text) => string.IsNullOrEmpty(text) ? "" : System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", "");

        /// <summary>Whether the in-game text is showing (not under the title screen, the pause menu or the film).</summary>
        public bool InfoShown { get; private set; } = true;

        /// <summary>Shows or hides the in-game text (prompt, title, toast, the run box, clock, bars and tools); the fade stays.</summary>
        public void ShowInfo(bool visible)
        {
            InfoShown = visible;
            foreach (var t in new[] { prompt, title, toast, menu, footnote, location }) t.enabled = visible;
            menuBack.enabled = visible && menu.text.Length > 0;
            runBox.enabled = runAccent.enabled = runHeader.enabled = runBody.enabled = visible;
            runRule.enabled = visible && runHeaderText.Length > 0 && runBodyText.Length > 0;
            clock.enabled = clockLabel.enabled = clockPlate.enabled = visible && clock.text.Length > 0;
            bool barsVisible = visible && barsOn;
            if (bars.gameObject.activeSelf != barsVisible) bars.gameObject.SetActive(barsVisible);
            bool shiftVisible = visible && shiftOn;
            if (shiftPlate.gameObject.activeSelf != shiftVisible) shiftPlate.gameObject.SetActive(shiftVisible);
            if (Wheel != null) Wheel.gameObject.SetActive(visible);
        }

        public void SetPrompt(string text) => GameFonts.Set(prompt, text);
        public string PromptText => prompt.text;
        public void SetTitle(string text) => GameFonts.Set(title, text);
        public string TitleText => title.text;
        /// <summary>For tests: the title's text on the screen (pixels from the bottom left).</summary>
        public Rect TitleRect
        {
            get
            {
                var r = ScreenRect(title.rectTransform);
                float s = title.rectTransform.lossyScale.y, h = title.preferredHeight * s, w = title.preferredWidth * s;
                return new Rect(r.center.x - w * 0.5f, r.yMax - h, w, h);
            }
        }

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
            toastUntil = GameClock.UnscaledTime + seconds;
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

        /// <summary>For tests: every piece of text showing on the HUD now (to check what isn't there any more).</summary>
        public string AllText
        {
            get
            {
                var sb = new System.Text.StringBuilder();
                foreach (var t in GetComponentsInChildren<Text>()) if (t.enabled && t.text.Length > 0) sb.Append(t.text).Append('\n');
                return sb.ToString();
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
        bool wheelWas;

        /// <summary>A phone's layout (TouchControls.Phone): set by PhoneLayout, with how far the right thumb's buttons reach in
        /// from the right edge (this canvas's reference pixels).</summary>
        public bool PhoneLaid { get; private set; }
        float phoneButtons;
        /// <summary>The prompt's and the tool circle's middle, across: the middle of the screen, or on a phone the middle of
        /// what the right thumb's buttons leave.</summary>
        float BottomMiddle => PhoneLaid ? -phoneButtons * 0.5f : 0f;

        /// <summary>A phone's HUD, out of the thumbs' way (TouchControls): <paramref name="buttons"/> is how far the right
        /// thumb's buttons reach in from the right edge, in this canvas's reference pixels.</summary>
        public void PhoneLayout(float buttons)
        {
            PhoneLaid = true;
            phoneButtons = buttons;
            foreach (var t in new[] { location, footnote })
            {
                var rt = t.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
                t.alignment = TextAnchor.UpperRight;
            }
            float under = PhoneMinimapTop + MiniMap.Size + 12f;
            location.rectTransform.anchoredPosition = new Vector2(-30f, -under);
            footnote.rectTransform.anchoredPosition = new Vector2(-30f, -under - 44f);
            commLift = -1f; // (laid out again)
            LayoutBottom();
        }
        /// <summary>For tests: the prompt's words on the screen (as wide as they're drawn).</summary>
        public Rect PromptScreenRect
        {
            get
            {
                var r = ScreenRect(prompt.rectTransform);
                var canvas = GetComponent<Canvas>();
                float k = canvas != null ? canvas.scaleFactor : 1f;
                float w = prompt.preferredWidth * k, h = prompt.preferredHeight * k;
                return new Rect(r.center.x - w * 0.5f, r.yMin, w, h);
            }
        }
        /// <summary>A phone's minimap: its top this far under the screen's top (under the touch controls' MAP and PAUSE).</summary>
        public const float PhoneMinimapTop = 150f;

        /// <summary>
        /// While Contribution Man's comm box is up (0 gone .. 1 all the way in): the prompt and the tool circle move up over
        /// the box, and the street and map credit in the corner move up over his face.
        /// </summary>
        public void LiftForComm(float amount)
        {
            if (Mathf.Approximately(commLift, amount)) return;
            commLift = amount;
            if (!PhoneLaid) // (on a phone they're at the top right, out of his way)
            {
                location.rectTransform.anchoredPosition = new Vector2(-30f, 54f + CommBox.AvatarLift * amount);
                footnote.rectTransform.anchoredPosition = new Vector2(-30f, 24f + CommBox.AvatarLift * amount);
            }
            LayoutBottom();
        }

        /// <summary>The tool circle's middle, from the bottom (reference pixels): low with the comm box gone, over it while it's up.</summary>
        public const float WheelLow = CommBox.Margin + ToolWheel.HubSize * 0.5f + 8f, WheelHigh = CommBox.Margin + CommBox.BoxHeight + 14f + ToolWheel.HubSize * 0.5f;

        // The bottom middle: the tool circle, and the prompt over the comm box and over the circle while they show.
        void LayoutBottom()
        {
            float lift = Mathf.Clamp01(commLift);
            if (Wheel != null)
            {
                var wrt = (RectTransform)Wheel.transform;
                float y = Mathf.Lerp(WheelLow, WheelHigh, lift);
                if (!Mathf.Approximately(wrt.anchoredPosition.y, y) || !Mathf.Approximately(wrt.anchoredPosition.x, BottomMiddle))
                    wrt.anchoredPosition = new Vector2(BottomMiddle, y);
            }
            float py = Mathf.Lerp(120f, CommBox.Margin + CommBox.BoxHeight + 40f, lift);
            if (Wheel != null && Wheel.Shown) py = Mathf.Max(py, Wheel.Top + 14f);
            var prt = prompt.rectTransform;
            if (!Mathf.Approximately(prt.anchoredPosition.y, py) || !Mathf.Approximately(prt.anchoredPosition.x, BottomMiddle))
                prt.anchoredPosition = new Vector2(BottomMiddle, py);
        }

        /// <summary>For tests: the prompt's bottom, from the bottom of the canvas (reference pixels).</summary>
        public float PromptY => prompt.rectTransform.anchoredPosition.y;

        /// <summary>0 = clear, 1 = black.</summary>
        public float Fade
        {
            get => fade.color.a;
            set => fade.color = new Color(0f, 0f, 0f, Mathf.Clamp01(value));
        }

        void Update()
        {
            if (toast.text.Length > 0 && GameClock.UnscaledTime > toastUntil) toast.text = "";
            // The bars slide beside the minimap or into its corner; Integrity's trail catches up with it.
            if (!Mathf.Approximately(barsX, barsTarget))
            {
                barsX = Mathf.MoveTowards(barsX, barsTarget, GameClock.UnscaledDelta * 1800f);
                bars.anchoredPosition = new Vector2(barsX, BarsBottom);
            }
            if (lag > integrityShown)
            {
                lag = Mathf.MoveTowards(lag, integrityShown, GameClock.UnscaledDelta * 0.35f);
                var trt = integrityLag.rectTransform;
                trt.sizeDelta = new Vector2(Mathf.Round(BarLength * lag), BarThickness);
            }
            else if (integrityLag.rectTransform.sizeDelta.x > 0f) integrityLag.rectTransform.sizeDelta = new Vector2(0f, BarThickness);
            // The prompt keeps over the tool circle as it shows, opens and folds.
            if (Wheel != null && (Wheel.Shown || wheelWas)) LayoutBottom();
            wheelWas = Wheel != null && Wheel.Shown;
        }
    }
}
