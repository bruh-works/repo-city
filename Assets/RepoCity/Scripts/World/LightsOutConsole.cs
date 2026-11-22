using System;
using System.Collections;
using RepoCity.Run;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// The merge console on screen (mission 3): a 5 x 5 board of lights in the middle of the HUD, a cursor, and what the
    /// keys do. WASD or the arrows move, E presses a light, R starts over and Esc walks away; both of those make noise
    /// (the caller sends Overwriters). Built in code, in the HUD's canvas, under its fade.
    /// </summary>
    public class LightsOutConsole : MonoBehaviour
    {
        const float Cell = 92f, Gap = 14f;
        static readonly Color Off = new Color(0.04f, 0.13f, 0.1f), On = new Color(0.45f, 1f, 0.72f);
        static readonly Color CursorColor = new Color(1f, 0.85f, 0.35f);

        public bool IsOpen { get; private set; }
        public LightsOutBoard Board { get; private set; }
        public Vector2Int Cursor { get; private set; }
        /// <summary>Starts over and walk-aways in this sitting (each one makes noise).</summary>
        public int Noises { get; private set; }

        GameObject root;
        Image[] cells;
        RectTransform cursorFrame;
        Text title, footer, status;
        Vector2Int? testPress;
        bool testReset, testQuit;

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
            var rt = (RectTransform)root.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            float board = LightsOutBoard.Size * Cell + (LightsOutBoard.Size - 1) * Gap;
            rt.sizeDelta = new Vector2(board + 340f, board + 330f);

            var back = Box(root.transform, "Back", Vector2.zero, rt.sizeDelta, new Color(0.01f, 0.03f, 0.02f, 0.96f));
            Box(back.transform, "Edge", new Vector2(0f, rt.sizeDelta.y * 0.5f - 3f), new Vector2(rt.sizeDelta.x, 6f), new Color(0.2f, 1f, 0.6f, 0.8f));

            title = Label(root.transform, font, 34, new Vector2(0f, board * 0.5f + 92f), new Color(0.75f, 1f, 0.8f));
            status = Label(root.transform, font, 26, new Vector2(0f, board * 0.5f + 44f), new Color(0.55f, 0.85f, 0.65f));
            footer = Label(root.transform, font, 24, new Vector2(0f, -board * 0.5f - 82f), new Color(0.55f, 0.7f, 0.65f));
            footer.text = "WASD / arrows  move      E  press\nR  start over      Esc  walk away      (both make noise)";
            footer.rectTransform.sizeDelta = new Vector2(1200f, 70f);

            cells = new Image[LightsOutBoard.Size * LightsOutBoard.Size];
            for (int y = 0; y < LightsOutBoard.Size; y++)
                for (int x = 0; x < LightsOutBoard.Size; x++)
                    cells[y * LightsOutBoard.Size + x] = Box(root.transform, $"Light {x},{y}", CellCenter(x, y), new Vector2(Cell, Cell), Off);

            // The cursor: four bars around the selected light.
            var frame = new GameObject("Cursor", typeof(RectTransform));
            frame.transform.SetParent(root.transform, false);
            cursorFrame = (RectTransform)frame.transform;
            cursorFrame.sizeDelta = new Vector2(Cell + 16f, Cell + 16f);
            float edge = Cell + 16f, bar = 6f;
            Box(frame.transform, "Top", new Vector2(0f, edge * 0.5f), new Vector2(edge + bar, bar), CursorColor);
            Box(frame.transform, "Bottom", new Vector2(0f, -edge * 0.5f), new Vector2(edge + bar, bar), CursorColor);
            Box(frame.transform, "Left", new Vector2(-edge * 0.5f, 0f), new Vector2(bar, edge + bar), CursorColor);
            Box(frame.transform, "Right", new Vector2(edge * 0.5f, 0f), new Vector2(bar, edge + bar), CursorColor);
            root.SetActive(false);
        }

        static Vector2 CellCenter(int x, int y)
        {
            float step = Cell + Gap, half = (LightsOutBoard.Size - 1) * 0.5f;
            return new Vector2((x - half) * step, (half - y) * step);
        }

        static Image Box(Transform parent, string name, Vector2 at, Vector2 size, Color color)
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

        static Text Label(Transform parent, Font font, int size, Vector2 at, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            go.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            var rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(1200f, 60f);
            return text;
        }

        /// <summary>For tests: press this light, start over, or walk away, as the keys would.</summary>
        public void TestPress(int x, int y) => testPress = new Vector2Int(x, y);
        public void TestReset() => testReset = true;
        public void TestQuit() => testQuit = true;

        /// <summary>
        /// One sitting at the console: until every light matches (done(true)) or he walks away (done(false)). Each start
        /// over or walk-away calls <paramref name="noise"/> first. If <paramref name="keepOpen"/> turns false (the run
        /// ended under him), it closes quietly with done(false).
        /// </summary>
        public IEnumerator Play(LightsOutBoard board, string heading, Action noise, Action<bool> done, Func<bool> keepOpen = null)
        {
            Board = board;
            Cursor = new Vector2Int(LightsOutBoard.Size / 2, LightsOutBoard.Size / 2);
            Noises = 0;
            testPress = null;
            testReset = testQuit = false;
            IsOpen = true;
            root.SetActive(true);
            GameFonts.Set(title, heading);
            Draw("Make every light match: all on, or all off.");
            yield return null; // the E that sat him down doesn't also press a light
            bool solved = false;
            while (keepOpen == null || keepOpen())
            {
                var kb = Keyboard.current;
                var pad = Gamepad.current;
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
                    if (pad.dpad.left.wasPressedThisFrame) dx--;
                    if (pad.dpad.right.wasPressedThisFrame) dx++;
                    if (pad.dpad.up.wasPressedThisFrame) dy--;
                    if (pad.dpad.down.wasPressedThisFrame) dy++;
                }
                if (dx != 0 || dy != 0)
                    Cursor = new Vector2Int(Mathf.Clamp(Cursor.x + dx, 0, LightsOutBoard.Size - 1), Mathf.Clamp(Cursor.y + dy, 0, LightsOutBoard.Size - 1));
                bool press = (kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) ||
                             (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame));
                bool reset = testReset || (kb != null && kb.rKey.wasPressedThisFrame) || (pad != null && pad.buttonNorth.wasPressedThisFrame);
                bool quit = testQuit || (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame)) || (pad != null && pad.buttonEast.wasPressedThisFrame);
                if (testPress.HasValue) { Cursor = testPress.Value; press = true; testPress = null; }
                testReset = testQuit = false;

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
                    Draw("Started over. That was loud.");
                }
                else if (press)
                {
                    board.Press(Cursor.x, Cursor.y);
                    GameSounds.Play("toggle", 0.6f);
                    if (board.Solved) { solved = true; break; }
                    Draw($"{board.Lit} of {LightsOutBoard.Size * LightsOutBoard.Size} lit   {board.Moves} move{(board.Moves == 1 ? "" : "s")}");
                }
                else Draw(null);
                yield return null;
            }
            if (solved)
            {
                Draw($"CLEAN MERGE in {board.Moves} move{(board.Moves == 1 ? "" : "s")}");
                GameSounds.Play("merge");
                for (float t = 0f; t < 0.9f; t += Time.unscaledDeltaTime) yield return null; // the board, solved, for a moment
            }
            root.SetActive(false);
            IsOpen = false;
            done?.Invoke(solved);
        }

        void Draw(string line)
        {
            var board = Board;
            if (board == null) return;
            for (int y = 0; y < LightsOutBoard.Size; y++)
                for (int x = 0; x < LightsOutBoard.Size; x++)
                    cells[y * LightsOutBoard.Size + x].color = board[x, y] ? On : Off;
            cursorFrame.anchoredPosition = CellCenter(Cursor.x, Cursor.y);
            if (line != null) GameFonts.Set(status, line);
        }
    }
}
