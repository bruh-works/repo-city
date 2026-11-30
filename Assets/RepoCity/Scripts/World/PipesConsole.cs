using System;
using System.Collections;
using RepoCity.Run;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// The link console on screen (mission 5): a 5 x 5 board of pipe tiles in the middle of the HUD, the source in the
    /// middle, the tiles connected to it lit, and Contribution Man talking the player through it in his comm box
    /// below. The pointer is the console's while it's open: hovering a tile moves the cursor there and a left click turns it
    /// a quarter clockwise (WASD or the arrows and E do the same). The tile under the cursor shows a faint copy of its
    /// pipes as they'd point after the turn. Right click, Z or Backspace takes the last turn back, quietly. H marks the
    /// tile to turn next on the shortest way to linked, from the board as it is (its background glows and a frame
    /// pulses round it); it stays marked until it faces the right way, then the next one is marked, so following the
    /// hints links it in the fewest turns. R starts over and Esc walks away; both of those make noise (the caller sends
    /// Overwriters). Built in code, in the HUD's canvas, under its fade, like the merge console.
    /// </summary>
    public class PipesConsole : MonoBehaviour
    {
        const int N = PipesBoard.Size;
        const float Cell = 92f, Gap = 8f, Arm = 22f, GhostArm = 9f;
        // When Contribution Man brings up the method (turns in this sitting), and when he offers the hint key: this many
        // turns without getting any closer to linked, or this many more than the shortest way from where he sat down.
        const int MethodAfter = 4, StuckAfter = 10, StuckExtra = 20;
        static readonly Color Back = new Color(0.03f, 0.09f, 0.07f), Dim = new Color(0.2f, 0.36f, 0.3f), Bright = new Color(0.45f, 1f, 0.72f);
        static readonly Color Source = new Color(1f, 0.83f, 0.35f), CursorColor = new Color(1f, 0.85f, 0.35f);
        /// <summary>The preview: the tile's pipes after a quarter turn, faint, over the tile.</summary>
        static readonly Color GhostColor = new Color(0.88f, 1f, 0.93f, 0.55f);
        /// <summary>The hinted tile's background at the top of its glow (dark enough that its dim pipes still stand out).</summary>
        static readonly Color HintBack = new Color(0.04f, 0.2f, 0.27f);

        public bool IsOpen { get; private set; }
        public PipesBoard Board { get; private set; }
        public Vector2Int Cursor { get; private set; }
        /// <summary>Starts over and walk-aways in this sitting (each one makes noise).</summary>
        public int Noises { get; private set; }
        /// <summary>Turns taken back in this sitting (quietly).</summary>
        public int Undos { get; private set; }
        /// <summary>Hints asked for in this sitting (solving it with none earns the no-hint bonus).</summary>
        public int Hints { get; private set; }
        /// <summary>The tile the hint marks now (null when there's no hint).</summary>
        public Vector2Int? Hint { get; private set; }
        /// <summary>The pipe ends the preview shows (Up | Right | Down | Left): the cursor's tile after a quarter turn.</summary>
        public int GhostBits { get; private set; }
        /// <summary>The last time the mouse moved or clicked, it was over a tile.</summary>
        public bool PointerOnBoard { get; private set; }
        public string Status => status != null ? status.text : "";
        /// <summary>The line Contribution Man is saying beside the console: its id in lines.json (pipes.help.*).</summary>
        public string HelperLine => helper?.Line;
        /// <summary>What his panel says.</summary>
        public string HelperText => helper != null ? helper.Saying : "";
        /// <summary>Whether he's said this line (pipes.help.*) in this sitting.</summary>
        public bool HasSaid(string id) => helper != null && helper.HasSaid(id);

        class Tile { public Image back, hub; public Image[] arms = new Image[4]; }
        GameObject root;
        RectTransform rootRect, cursorFrame, ghostFrame, hintFrame;
        Tile[] tiles;
        Tile ghost;
        Image[] hintBars;
        Text title, footer, status;
        HelperPanel helper;
        Vector2 lastPointer;
        int presses, best, sinceBest, startLeft, hintLeft;
        bool hinting;
        int[] aim; // the linked board the hints head for, so they keep to one way through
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

        public static PipesConsole Create(GameHud hud)
        {
            var console = hud.gameObject.AddComponent<PipesConsole>();
            console.Build(hud.transform);
            return console;
        }

        void Build(Transform canvas)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            root = new GameObject("Link console", typeof(RectTransform));
            root.transform.SetParent(canvas, false);
            var fade = canvas.Find("Fade");
            if (fade != null) root.transform.SetSiblingIndex(fade.GetSiblingIndex());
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
                ? $"D-pad or stick, then {Buttons.Confirm}:  turn a tile\n" +
                  $"{Buttons.Pick("", "LB", "L1")}:  take it back, quietly      {Buttons.Pick("", "RB", "R1")}:  a hint\n" +
                  $"{Buttons.Board}  start over      {Buttons.Back}  walk away      (both make noise)"
                : "Point and click, or WASD / arrows and E:  turn a tile\n" +
                  "Right click, Z or Backspace:  take it back, quietly      H:  a hint\n" +
                  "R  start over      Esc  walk away      (both make noise)");
            footer.rectTransform.sizeDelta = new Vector2(1200f, 100f);

            tiles = new Tile[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    var bg = ConsoleUi.Box(root.transform, $"Tile {x},{y}", CellCenter(x, y), new Vector2(Cell, Cell), Back);
                    bool source = x == PipesBoard.SourceCell.x && y == PipesBoard.SourceCell.y;
                    var tile = tiles[y * N + x] = Pipes(bg.transform, Arm, source ? Arm * 2.2f : Arm * 1.3f, Dim);
                    tile.back = bg;
                }
            // The preview: narrow, faint pipes over the cursor's tile, where they'd point after a turn.
            var g = new GameObject("Preview", typeof(RectTransform));
            g.transform.SetParent(root.transform, false);
            ghostFrame = (RectTransform)g.transform;
            ghostFrame.sizeDelta = new Vector2(Cell, Cell);
            ghost = Pipes(ghostFrame, GhostArm, GhostArm * 1.6f, GhostColor);

            // The hint: a cyan frame round the tile it marks, pulsing, wider than the cursor's on both sides, so it shows
            // past the cursor's when they're on the same tile (the cursor starts on the source, often the first hint).
            hintFrame = ConsoleUi.Frame(root.transform, "Hint", Cell + 12f, 14f, HelperPanel.Cyan, out hintBars);
            hintFrame.gameObject.SetActive(false);
            cursorFrame = ConsoleUi.Frame(root.transform, "Cursor", Cell + 10f, 6f, CursorColor, out _);

            // Contribution Man talks the player through it in his comm box (CommBox), below the console.
            helper = new HelperPanel("console.link", Fallback);
            root.SetActive(false);
        }

        // A tile's pipes: arms from the middle to each side (up, right, down, left), then the hub over them.
        static Tile Pipes(Transform parent, float arm, float hub, Color color)
        {
            var t = new Tile();
            t.arms[0] = ConsoleUi.Box(parent, "Up", new Vector2(0f, Cell * 0.25f), new Vector2(arm, Cell * 0.5f), color);
            t.arms[1] = ConsoleUi.Box(parent, "Right", new Vector2(Cell * 0.25f, 0f), new Vector2(Cell * 0.5f, arm), color);
            t.arms[2] = ConsoleUi.Box(parent, "Down", new Vector2(0f, -Cell * 0.25f), new Vector2(arm, Cell * 0.5f), color);
            t.arms[3] = ConsoleUi.Box(parent, "Left", new Vector2(-Cell * 0.25f, 0f), new Vector2(Cell * 0.5f, arm), color);
            t.hub = ConsoleUi.Box(parent, "Hub", Vector2.zero, new Vector2(hub, hub), color);
            return t;
        }

        static Vector2 CellCenter(int x, int y)
        {
            float step = Cell + Gap, half = (N - 1) * 0.5f;
            return new Vector2((x - half) * step, (half - y) * step);
        }

        /// <summary>The tile under a point on the screen (the mouse's), or null if it's beside the board.</summary>
        public Vector2Int? CellAt(Vector2 screen)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rootRect, screen, null, out var local)) return null;
            float step = Cell + Gap, half = (N - 1) * 0.5f;
            int x = Mathf.RoundToInt(local.x / step + half), y = Mathf.RoundToInt(half - local.y / step);
            if (x < 0 || y < 0 || x >= N || y >= N) return null;
            return new Vector2Int(x, y);
        }

        /// <summary>Where a tile's middle is on the screen, in pixels from the bottom left (tests).</summary>
        public Vector2 ScreenPointOf(int x, int y) => RectTransformUtility.WorldToScreenPoint(null, rootRect.TransformPoint(CellCenter(x, y)));

        /// <summary>For tests: turn this tile, start over, or walk away, as the keys would.</summary>
        public void TestPress(int x, int y) => testPress = new Vector2Int(x, y);
        public void TestReset() => testReset = true;
        public void TestQuit() => testQuit = true;
        /// <summary>For tests: the mouse moved over this tile (from its point on the screen), or clicked it.</summary>
        public void TestHover(int x, int y) { testPointer = ScreenPointOf(x, y); testClick = false; }
        public void TestClick(int x, int y) { testPointer = ScreenPointOf(x, y); testClick = true; }
        /// <summary>For tests: a right click, Z (take a turn back), or H.</summary>
        public void TestRightClick() => testRightClick = true;
        public void TestUndo() => testUndo = true;
        public void TestHint() => testHint = true;

        /// <summary>
        /// One sitting at the console: until every tile is linked (done(true)) or he walks away (done(false)). Each start
        /// over or walk-away calls <paramref name="noise"/> first. If <paramref name="keepOpen"/> turns false (the run
        /// ended under him), it closes quietly with done(false).
        /// </summary>
        public IEnumerator Play(PipesBoard board, string heading, Action noise, Action<bool> done, Func<bool> keepOpen = null, string intro = null)
        {
            Board = board;
            Cursor = PipesBoard.SourceCell;
            Noises = Undos = Hints = 0;
            presses = sinceBest = 0;
            best = startLeft = board.TurnsLeft;
            Hint = null;
            hinting = false;
            aim = null;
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
            helper.Say("pipes.help.rule");
            Draw(intro ?? "Turn the tiles until every pipe meets another and all of them reach the middle.");
            yield return null; // the E that sat him down doesn't also turn a tile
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

                // The mouse: over a tile, the cursor goes there; a left click turns it, a right click takes one back.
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
                    best = board.TurnsLeft;
                    sinceBest = 0;
                    Draw("Started over. That was loud.");
                }
                else if (undo)
                {
                    // Quiet: no noise, nothing sent. The cursor goes to the tile turned back.
                    var back = board.Undo();
                    if (back.HasValue)
                    {
                        Undos++;
                        Cursor = back.Value;
                        GameSounds.Play("toggle", 0.25f);
                        if (hinting) ShowHint();
                        Coach(false, "pipes.help.undo");
                        Draw(hinting ? HintStatus : $"Taken back, quietly.   {Count(board)}");
                    }
                    else Draw("Nothing to take back.");
                }
                else if (hintKey)
                {
                    // Quiet, but it costs the no-hint bonus: the tile to turn next on the shortest way from here.
                    Hints++;
                    hinting = true;
                    ShowHint();
                    helper.Say("pipes.help.hint");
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
                ghostFrame.gameObject.SetActive(false);
                Draw($"LINKED in {board.Moves} turn{(board.Moves == 1 ? "" : "s")}");
                GameSounds.Play("merge");
                for (float t = 0f; t < 0.9f; t += GameClock.UnscaledDelta)
                {
                    ThirdPersonCamera.LendPointer();
                    yield return null;
                }
                ghostFrame.gameObject.SetActive(true);
            }
            root.SetActive(false);
            IsOpen = false;
            helper.End(); // he signs off with the console
            done?.Invoke(solved);
        }

        static string Count(PipesBoard board) => $"{board.LitCount} of {N * N} linked   {board.Moves} turn{(board.Moves == 1 ? "" : "s")}";

        string HintStatus => $"{hintLeft} turn{(hintLeft == 1 ? "" : "s")} from linked";

        // The hint: the next tile to turn on the shortest way to linked from here (keeping to the way it was heading).
        void ShowHint()
        {
            aim = Board.Nearest(aim);
            var path = Board.Shortest(aim);
            hintLeft = path.Count;
            Hint = hintLeft > 0 ? path[0] : (Vector2Int?)null;
        }

        // After a turn or a take-back: how close it is now, and whether Contribution Man has something to add. Each line
        // once a sitting: the one asked for first (the first take-back's); then, unless the player is following the
        // hints (no tips over those), offering the hint key, an island, the method.
        void Coach(bool turned, string first = null)
        {
            int left = Board.TurnsLeft;
            if (left < best) { best = left; sinceBest = 0; }
            else if (turned) sinceBest++;
            if (first != null && helper.Say(first)) return;
            if (hinting) return;
            if ((sinceBest >= StuckAfter || presses >= startLeft + StuckExtra) && helper.Say("pipes.help.stuck")) return;
            if (Board.HasIsland && helper.Say("pipes.help.island")) return;
            if (presses >= MethodAfter) helper.Say("pipes.help.method");
        }

        static string Fallback(string id) => id switch
        {
            "pipes.help.rule" => "Each click turns a tile a quarter, clockwise. Link every tile back to the gold relay in the middle. Do it without a hint and it pays more.",
            "pipes.help.method" => "Start at the edges. Nothing can point off the board, so an edge tile only fits a way or two. Then work inward.",
            "pipes.help.island" => "Those dark tiles only link to each other: an island. One of them has to turn.",
            "pipes.help.stuck" => "Press H and I'll point at the next tile to turn. It's quiet, but you lose the no-hint bonus.",
            "pipes.help.hint" => "That one. Keep turning it until the frame moves on.",
            "pipes.help.undo" => "Taking a turn back is quiet. Starting over isn't.",
            _ => "",
        };

        void Draw(string line)
        {
            var board = Board;
            if (board == null) return;
            ConsoleUi.FitAboveComm(rootRect); // the screen may have changed size
            hintFrame.gameObject.SetActive(Hint.HasValue);
            float glow = 0f;
            if (Hint.HasValue)
            {
                hintFrame.anchoredPosition = CellCenter(Hint.Value.x, Hint.Value.y);
                glow = ConsoleUi.Pulse(hintFrame, hintBars, HelperPanel.Cyan);
            }
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    var t = tiles[y * N + x];
                    int bits = board[x, y];
                    bool lit = board.Lit(x, y);
                    var color = lit ? Bright : Dim;
                    for (int k = 0; k < 4; k++)
                    {
                        t.arms[k].enabled = (bits & (1 << k)) != 0;
                        t.arms[k].color = color;
                    }
                    bool source = x == PipesBoard.SourceCell.x && y == PipesBoard.SourceCell.y;
                    t.hub.color = source ? Source : color;
                    // The hinted tile glows behind its pipes, so the hint shows even with the cursor on it.
                    t.back.color = Hint.HasValue && Hint.Value.x == x && Hint.Value.y == y ? Color.Lerp(Back, HintBack, glow) : Back;
                }
            cursorFrame.anchoredPosition = CellCenter(Cursor.x, Cursor.y);
            // The preview: the cursor's tile after a quarter turn.
            GhostBits = PipesBoard.Turn(board[Cursor.x, Cursor.y]);
            ghostFrame.anchoredPosition = CellCenter(Cursor.x, Cursor.y);
            for (int k = 0; k < 4; k++) ghost.arms[k].enabled = (GhostBits & (1 << k)) != 0;
            if (line != null) GameFonts.Set(status, line);
        }
    }
}
