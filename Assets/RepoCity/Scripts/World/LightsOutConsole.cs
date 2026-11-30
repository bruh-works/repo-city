using System;
using System.Collections;
using System.Collections.Generic;
using RepoCity.Run;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// The merge console on screen (mission 3): a 5 x 5 board of lights in the middle of the HUD, a cursor, and
    /// Contribution Man talking the player through it in his comm box below. The pointer is the console's while
    /// it's open: hovering a light moves the cursor there and a left click presses it (WASD or the arrows and E do the
    /// same). Whichever light the cursor is on shows what a press would do: an outline on each light it would flip, in
    /// the color that light would turn (bright if it would come on, dim if it would go off). Right click, Z or Backspace
    /// takes the last press back, quietly. H marks one light of the shortest way to a clean merge from the board as it
    /// is; pressing it marks the next, so following the hints solves it in the fewest presses (a sitting solved with no
    /// hint earns the caller's no-hint bonus). R starts over and Esc walks away; both of those make noise (the caller
    /// sends Overwriters). Built in code, in the HUD's canvas, under its fade.
    /// </summary>
    public class LightsOutConsole : MonoBehaviour
    {
        const int N = LightsOutBoard.Size;
        const float Cell = 92f, Gap = 14f, Line = 8f;
        // When Contribution Man brings up the method (presses in this sitting), and when he offers the hint key: this
        // many presses without getting any closer to a clean merge, or this many in all.
        const int MethodAfter = 3, StuckAfter = 10, StuckTotal = 25;
        static readonly Color Off = new Color(0.04f, 0.13f, 0.1f), On = new Color(0.45f, 1f, 0.72f);
        static readonly Color CursorColor = new Color(1f, 0.85f, 0.35f);
        /// <summary>The preview's outline on a light a press would turn on (bright), and on one it would turn off (dim).</summary>
        public static readonly Color WillOn = new Color(0.62f, 1f, 0.8f), WillOff = new Color(0.1f, 0.32f, 0.24f);

        public bool IsOpen { get; private set; }
        public LightsOutBoard Board { get; private set; }
        public Vector2Int Cursor { get; private set; }
        /// <summary>Starts over and walk-aways in this sitting (each one makes noise).</summary>
        public int Noises { get; private set; }
        /// <summary>Presses taken back in this sitting (quietly).</summary>
        public int Undos { get; private set; }
        /// <summary>Hints asked for in this sitting (solving it with none earns the no-hint bonus).</summary>
        public int Hints { get; private set; }
        /// <summary>The light the hint marks now (null when there's no hint).</summary>
        public Vector2Int? Hint { get; private set; }
        /// <summary>The line Contribution Man is saying beside the console: its id in lines.json (m3.help.*).</summary>
        public string HelperLine => helper?.Line;
        /// <summary>What his panel says, and the status line under the title.</summary>
        public string HelperText => helper != null ? helper.Saying : "";
        public string Status => status != null ? status.text : "";
        /// <summary>The last time the mouse moved or clicked, it was over a light.</summary>
        public bool PointerOnBoard { get; private set; }
        /// <summary>Whether he's said this line (m3.help.*) in this sitting.</summary>
        public bool HasSaid(string id) => helper != null && helper.HasSaid(id);

        GameObject root;
        RectTransform rootRect, cursorFrame, hintFrame;
        Image[] cells, hintBars;
        Image[][] outlines; // each light's preview outline: four bars just inside its edge
        Text title, footer, status;
        HelperPanel helper;
        Vector2 lastPointer;
        int presses, best, sinceBest, hintLeft;
        bool hinting, showPreview;
        Vector2Int? testPress;
        Vector2? testPointer;
        bool testReset, testQuit, testClick, testRightClick, testUndo, testHint;

        /// <summary>The console's rectangle on the screen, in pixels from the bottom left (x, y, w, h).</summary>
        public Rect ScreenRect
        {
            get
            {
                var c = new Vector3[4];
                rootRect.GetWorldCorners(c);
                return new Rect(c[0].x, c[0].y, c[2].x - c[0].x, c[2].y - c[0].y);
            }
        }

        public static LightsOutConsole Create(GameHud hud)
        {
            var console = hud.gameObject.AddComponent<LightsOutConsole>();
            console.Build(hud.transform);
            return console;
        }

        void Build(Transform canvas)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            root = new GameObject("Merge console", typeof(RectTransform));
            root.transform.SetParent(canvas, false);
            var fade = canvas.Find("Fade");
            if (fade != null) root.transform.SetSiblingIndex(fade.GetSiblingIndex()); // under the fade
            var rt = rootRect = (RectTransform)root.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            float board = N * Cell + (N - 1) * Gap;
            rt.sizeDelta = new Vector2(board + 340f, board + 330f);
            ConsoleUi.FitAboveComm(rt); // in the middle of the band above his comm box

            var back = ConsoleUi.Box(root.transform, "Back", Vector2.zero, rt.sizeDelta, new Color(0.01f, 0.03f, 0.02f, 0.96f));
            ConsoleUi.Box(back.transform, "Edge", new Vector2(0f, rt.sizeDelta.y * 0.5f - 3f), new Vector2(rt.sizeDelta.x, 6f), new Color(0.2f, 1f, 0.6f, 0.8f));

            title = ConsoleUi.Label(root.transform, font, 34, new Vector2(0f, board * 0.5f + 92f), new Color(0.75f, 1f, 0.8f));
            status = ConsoleUi.Label(root.transform, font, 26, new Vector2(0f, board * 0.5f + 44f), new Color(0.55f, 0.85f, 0.65f));
            footer = ConsoleUi.Label(root.transform, font, 22, new Vector2(0f, -board * 0.5f - 88f), new Color(0.55f, 0.7f, 0.65f));
            ButtonText.Bind(footer, () => Buttons.Pad
                ? $"D-pad or stick, then {Buttons.Confirm}:  press a light\n" +
                  $"{Buttons.Pick("", "LB", "L1")}:  take it back, quietly      {Buttons.Pick("", "RB", "R1")}:  a hint\n" +
                  $"{Buttons.Board}  start over      {Buttons.Back}  walk away      (both make noise)"
                : "Point and click, or WASD / arrows and E:  press a light\n" +
                  "Right click, Z or Backspace:  take it back, quietly      H:  a hint\n" +
                  "R  start over      Esc  walk away      (both make noise)");
            footer.rectTransform.sizeDelta = new Vector2(1200f, 100f);

            cells = new Image[N * N];
            outlines = new Image[N * N][];
            float inset = (Cell - Line) * 0.5f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    var cell = ConsoleUi.Box(root.transform, $"Light {x},{y}", CellCenter(x, y), new Vector2(Cell, Cell), Off);
                    cells[y * N + x] = cell;
                    outlines[y * N + x] = new[]
                    {
                        ConsoleUi.Box(cell.transform, "Outline top", new Vector2(0f, inset), new Vector2(Cell, Line), WillOn),
                        ConsoleUi.Box(cell.transform, "Outline bottom", new Vector2(0f, -inset), new Vector2(Cell, Line), WillOn),
                        ConsoleUi.Box(cell.transform, "Outline left", new Vector2(-inset, 0f), new Vector2(Line, Cell - 2f * Line), WillOn),
                        ConsoleUi.Box(cell.transform, "Outline right", new Vector2(inset, 0f), new Vector2(Line, Cell - 2f * Line), WillOn),
                    };
                    foreach (var bar in outlines[y * N + x]) bar.enabled = false;
                }

            // The hint: a thick cyan frame around the light it marks, pulsing; under the cursor's.
            hintFrame = ConsoleUi.Frame(root.transform, "Hint", Cell + 16f, 10f, HelperPanel.Cyan, out hintBars);
            hintFrame.gameObject.SetActive(false);
            // The cursor: four bars around the selected light.
            cursorFrame = ConsoleUi.Frame(root.transform, "Cursor", Cell + 16f, 6f, CursorColor, out _);

            // Contribution Man talks the player through it in his comm box (CommBox), below the console.
            helper = new HelperPanel("console.merge", Fallback);
            root.SetActive(false);
        }

        static Vector2 CellCenter(int x, int y)
        {
            float step = Cell + Gap, half = (N - 1) * 0.5f;
            return new Vector2((x - half) * step, (half - y) * step);
        }

        /// <summary>The light under a point on the screen (the mouse's), or null if it's beside the board.</summary>
        public Vector2Int? CellAt(Vector2 screen)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rootRect, screen, null, out var local)) return null;
            float step = Cell + Gap, half = (N - 1) * 0.5f;
            int x = Mathf.RoundToInt(local.x / step + half), y = Mathf.RoundToInt(half - local.y / step);
            if (x < 0 || y < 0 || x >= N || y >= N) return null;
            return new Vector2Int(x, y);
        }

        /// <summary>Where a light's middle is on the screen, in pixels from the bottom left (tests and the browser tour).</summary>
        public Vector2 ScreenPointOf(int x, int y) => RectTransformUtility.WorldToScreenPoint(null, rootRect.TransformPoint(CellCenter(x, y)));

        /// <summary>For tests: press this light, start over, or walk away, as the keys would.</summary>
        public void TestPress(int x, int y) => testPress = new Vector2Int(x, y);
        public void TestReset() => testReset = true;
        public void TestQuit() => testQuit = true;
        /// <summary>For tests: the mouse moved over this light (from its point on the screen), or clicked it.</summary>
        public void TestHover(int x, int y) { testPointer = ScreenPointOf(x, y); testClick = false; }
        public void TestClick(int x, int y) { testPointer = ScreenPointOf(x, y); testClick = true; }
        /// <summary>For tests: a right click (take a press back), Z, or H.</summary>
        public void TestRightClick() => testRightClick = true;
        public void TestUndo() => testUndo = true;
        public void TestHint() => testHint = true;
        /// <summary>For tests: whether this light's preview outline shows, and its color.</summary>
        public bool OutlineShown(int x, int y, out Color color)
        {
            var bar = outlines[y * N + x][0];
            color = bar.color;
            return bar.enabled;
        }

        /// <summary>
        /// One sitting at the console: until every light matches (done(true)) or he walks away (done(false)). Each start
        /// over or walk-away calls <paramref name="noise"/> first. If <paramref name="keepOpen"/> turns false (the run
        /// ended under him), it closes quietly with done(false).
        /// </summary>
        public IEnumerator Play(LightsOutBoard board, string heading, Action noise, Action<bool> done, Func<bool> keepOpen = null)
        {
            Board = board;
            Cursor = new Vector2Int(N / 2, N / 2);
            Noises = Undos = Hints = 0;
            presses = sinceBest = 0;
            best = board.PressesLeft;
            Hint = null;
            hinting = false;
            showPreview = true;
            helper.Clear();
            testPress = null;
            testPointer = null;
            testReset = testQuit = testClick = testRightClick = testUndo = testHint = false;
            IsOpen = true;
            root.SetActive(true);
            ThirdPersonCamera.LendPointer();
            var mouse = Mouse.current;
            lastPointer = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            PointerOnBoard = false;
            GameFonts.Set(title, heading);
            helper.Say("m3.help.rule");
            Draw("Make every light match: all on, or all off.");
            yield return null; // the E that sat him down doesn't also press a light
            bool solved = false;
            while (keepOpen == null || keepOpen())
            {
                ThirdPersonCamera.LendPointer();
                var kb = Keyboard.current;
                var pad = Gamepad.current;
                mouse = Mouse.current;
                int dx = 0, dy = 0;
                if (kb != null)
                {
                    if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) dx--;
                    if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) dx++;
                    if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) dy--;
                    if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) dy++;
                }
                if (pad != null)
                {
                    if (Buttons.NavLeft) dx--; // (the d-pad or the stick, repeating)
                    if (Buttons.NavRight) dx++;
                    if (Buttons.NavUp) dy--;
                    if (Buttons.NavDown) dy++;
                }
                if (dx != 0 || dy != 0)
                    Cursor = new Vector2Int(Mathf.Clamp(Cursor.x + dx, 0, N - 1), Mathf.Clamp(Cursor.y + dy, 0, N - 1));

                // The mouse: over a light, the cursor goes there; a left click presses it, a right click takes one back.
                bool click = false, rightClick = testRightClick;
                Vector2? pointer = null;
                if (testPointer.HasValue) { pointer = testPointer; click = testClick; }
                else if (UnityEngine.InputSystem.Pointer.current != null) // (the mouse, or a finger on a phone)
                {
                    var finger = UnityEngine.InputSystem.Pointer.current;
                    var at = finger.position.ReadValue();
                    bool moved = (at - lastPointer).sqrMagnitude > 1f;
                    lastPointer = at;
                    bool left = finger.press.wasPressedThisFrame;
                    rightClick |= mouse != null && mouse.rightButton.wasPressedThisFrame;
                    if (moved || left) { pointer = at; click = left; }
                }
                if (pointer.HasValue)
                {
                    var over = CellAt(pointer.Value);
                    PointerOnBoard = over.HasValue;
                    if (over.HasValue) Cursor = over.Value;
                    else click = false; // a click beside the board does nothing
                }

                bool press = click || (kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) ||
                             (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame));
                bool undo = rightClick || testUndo || (kb != null && (kb.zKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)) ||
                            (pad != null && pad.leftShoulder.wasPressedThisFrame);
                bool hintKey = testHint || (kb != null && kb.hKey.wasPressedThisFrame) || (pad != null && pad.rightShoulder.wasPressedThisFrame);
                bool reset = testReset || (kb != null && kb.rKey.wasPressedThisFrame) || (pad != null && pad.buttonNorth.wasPressedThisFrame);
                bool quit = testQuit || (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame)) || (pad != null && pad.buttonEast.wasPressedThisFrame);
                if (testPress.HasValue) { Cursor = testPress.Value; press = true; testPress = null; }
                testPointer = null;
                testReset = testQuit = testClick = testRightClick = testUndo = testHint = false;

                if (quit)
                {
                    Noises++;
                    noise?.Invoke();
                    break;
                }
                if (reset)
                {
                    board.Reset();
                    Noises++;
                    noise?.Invoke();
                    Hint = null;
                    hinting = false;
                    best = board.PressesLeft;
                    sinceBest = 0;
                    Draw("Started over. That was loud.");
                }
                else if (undo)
                {
                    // Quiet: no noise, nothing sent. The cursor goes to the light taken back, so the outline shows
                    // what just flipped back.
                    var back = board.Undo();
                    if (back.HasValue)
                    {
                        Undos++;
                        Cursor = back.Value;
                        GameSounds.Play("toggle", 0.25f);
                        if (hinting) ShowHint();
                        Coach(false, "m3.help.undo");
                        Draw(hinting ? HintStatus : $"Taken back, quietly.   {Count(board)}");
                    }
                    else Draw("Nothing to take back.");
                }
                else if (hintKey)
                {
                    // Quiet, but it costs the no-hint bonus: one light of the shortest way from here, pulsing. Press it
                    // and the next shows.
                    Hints++;
                    hinting = true;
                    ShowHint();
                    helper.Say("m3.help.hint");
                    Draw(HintStatus);
                }
                else if (press)
                {
                    bool followed = hinting && Hint.HasValue && Hint.Value == Cursor;
                    board.Press(Cursor.x, Cursor.y);
                    presses++;
                    GameSounds.Play("toggle", 0.6f);
                    if (board.Solved) { solved = true; break; }
                    if (followed) ShowHint();
                    else { hinting = false; Hint = null; }
                    Coach(true);
                    Draw(hinting ? HintStatus : Count(board));
                }
                else Draw(null);
                yield return null;
            }
            if (solved)
            {
                Hint = null;
                hinting = false;
                showPreview = false;
                Draw($"CLEAN MERGE in {board.Moves} move{(board.Moves == 1 ? "" : "s")}");
                GameSounds.Play("merge");
                for (float t = 0f; t < 0.9f; t += GameClock.UnscaledDelta) // the board, solved, for a moment
                {
                    ThirdPersonCamera.LendPointer();
                    Draw(null);
                    yield return null;
                }
            }
            root.SetActive(false);
            IsOpen = false;
            helper.End(); // he signs off with the console
            done?.Invoke(solved);
        }

        static string Count(LightsOutBoard board) => $"{board.Lit} of {N * N} lit   {board.Moves} move{(board.Moves == 1 ? "" : "s")}";

        string HintStatus => $"{hintLeft} press{(hintLeft == 1 ? "" : "es")} from a clean merge";

        // The hint: the first light of the shortest way to a clean merge from here.
        void ShowHint()
        {
            var path = Board.Shortest();
            hintLeft = path?.Count ?? 0;
            Hint = hintLeft > 0 ? path[0] : (Vector2Int?)null;
        }

        // After a press or a take-back: how close it is now, and whether Contribution Man has something to add. Each
        // line once a sitting: the one asked for first (the first take-back's); then, unless the player is following
        // the hints, offering the hint key, the bottom row, the method.
        void Coach(bool pressed, string first = null)
        {
            int left = Board.PressesLeft;
            if (left < best) { best = left; sinceBest = 0; }
            else if (pressed) sinceBest++;
            if (first != null && helper.Say(first)) return;
            if (hinting) return; // following the hints: no tips over them
            if ((sinceBest >= StuckAfter || presses >= StuckTotal) && helper.Say("m3.help.stuck")) return;
            if (TopRowsMatch() && helper.Say("m3.help.bottom")) return;
            if (presses >= MethodAfter) helper.Say("m3.help.method");
        }

        // Every row but the bottom one is all off (or all on): the method's done its part.
        bool TopRowsMatch()
        {
            bool first = Board[0, 0];
            for (int y = 0; y < N - 1; y++)
                for (int x = 0; x < N; x++)
                    if (Board[x, y] != first) return false;
            return !Board.Solved;
        }

        // Contribution Man's wording if lines.json doesn't have the line.
        static string Fallback(string id) => id switch
        {
            "m3.help.rule" => "Each press flips that light and the ones touching it. The outline shows what will flip. Do it without a hint and it pays more.",
            "m3.help.method" => "Work from the top row down. Whenever a light is on, press the one right under it.",
            "m3.help.bottom" => "The top rows are clean. The bottom row's the knot: press H and I'll show you where.",
            "m3.help.stuck" => "Press H and I'll point at a light from the shortest way out. It's quiet, but you lose the no-hint bonus.",
            "m3.help.hint" => "That one. I point, you press.",
            "m3.help.undo" => "Taking one back is quiet. Starting over isn't.",
            _ => "",
        };

        void Draw(string line)
        {
            var board = Board;
            if (board == null) return;
            ConsoleUi.FitAboveComm(rootRect); // the screen may have changed size
            var flips = showPreview ? LightsOutBoard.Flips(Cursor.x, Cursor.y) : null;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    bool on = board[x, y];
                    cells[y * N + x].color = on ? On : Off;
                    // The preview: what a press on the cursor's light would flip, outlined in the color each would turn.
                    bool shown = flips != null && flips.Contains(new Vector2Int(x, y));
                    foreach (var bar in outlines[y * N + x])
                    {
                        bar.enabled = shown;
                        if (shown) bar.color = on ? WillOff : WillOn;
                    }
                }
            cursorFrame.anchoredPosition = CellCenter(Cursor.x, Cursor.y);
            hintFrame.gameObject.SetActive(Hint.HasValue);
            if (Hint.HasValue)
            {
                hintFrame.anchoredPosition = CellCenter(Hint.Value.x, Hint.Value.y);
                ConsoleUi.Pulse(hintFrame, hintBars, HelperPanel.Cyan);
            }
            if (line != null) GameFonts.Set(status, line);
        }
    }
}
