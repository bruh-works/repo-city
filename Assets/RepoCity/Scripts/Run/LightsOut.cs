using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    /// <summary>
    /// Mission 3's repair puzzle, the merge conflict: Lights Out on a 5 x 5 board. Pressing a light flips it and the
    /// four next to it; every light the same, all on or all off, is a clean merge. The rules follow Firnox/LightsOut
    /// (Unlicense), whose design this follows; the code is our own. The layouts are hand-made (the gameplay plan: 3 to 4
    /// per puzzle, no generator): each is a few presses on a dark board, so pressing the same lights again solves it.
    /// Presses can be taken back one at a time (Undo), and Shortest finds the fewest presses to a clean merge from the
    /// board as it is now, for the console's hints.
    /// </summary>
    public sealed class LightsOutBoard
    {
        public const int Size = 5;

        /// <summary>The hand-made layouts, as the presses that make them from a dark board (x, y; y = 0 is the top row).</summary>
        public static readonly Vector2Int[][] Layouts =
        {
            new[] { new Vector2Int(1, 1), new Vector2Int(3, 1), new Vector2Int(2, 3) },
            new[] { new Vector2Int(0, 0), new Vector2Int(2, 2), new Vector2Int(4, 4) },
            new[] { new Vector2Int(2, 1), new Vector2Int(1, 3), new Vector2Int(3, 3) },
            new[] { new Vector2Int(0, 2), new Vector2Int(2, 0), new Vector2Int(2, 4), new Vector2Int(4, 2) },
        };

        readonly bool[] lit = new bool[Size * Size];
        readonly bool[] start = new bool[Size * Size];
        readonly Stack<int> history = new Stack<int>();

        /// <summary>The layout it was made from, or -1 for a board made from rows of lights (FromRows).</summary>
        public int Layout { get; }
        public int Moves { get; private set; }
        public int Lit { get { int n = 0; foreach (bool b in lit) if (b) n++; return n; } }
        /// <summary>All on or all off: a clean merge.</summary>
        public bool Solved => Lit == 0 || Lit == lit.Length;
        /// <summary>A press to take back.</summary>
        public bool CanUndo => history.Count > 0;

        public LightsOutBoard(int layout)
        {
            Layout = Mathf.Abs(layout) % Layouts.Length;
            foreach (var p in Layouts[Layout]) Flip(p.x, p.y);
            System.Array.Copy(lit, start, lit.Length);
            Moves = 0;
        }

        LightsOutBoard(bool[] lights)
        {
            Layout = -1;
            System.Array.Copy(lights, lit, lit.Length);
            System.Array.Copy(lit, start, lit.Length);
        }

        /// <summary>
        /// A board from rows of lights, top row first, 1 for on: "11000 11110 11111 11101 11011". For tests.
        /// </summary>
        public static LightsOutBoard FromRows(string rows)
        {
            var parts = rows.Split(' ');
            var lights = new bool[Size * Size];
            for (int y = 0; y < Size && y < parts.Length; y++)
                for (int x = 0; x < Size && x < parts[y].Length; x++)
                    lights[y * Size + x] = parts[y][x] == '1';
            return new LightsOutBoard(lights);
        }

        public bool this[int x, int y] => lit[y * Size + x];

        /// <summary>A press: this light and its four neighbors flip.</summary>
        public void Press(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return;
            Flip(x, y);
            Moves++;
            history.Push(y * Size + x);
        }

        /// <summary>Takes back the last press (the same press again: a press undoes itself). Null if there's none.</summary>
        public Vector2Int? Undo()
        {
            if (history.Count == 0) return null;
            int i = history.Pop();
            Flip(i % Size, i / Size);
            Moves--;
            return new Vector2Int(i % Size, i / Size);
        }

        /// <summary>Back to the layout as it started.</summary>
        public void Reset()
        {
            System.Array.Copy(start, lit, lit.Length);
            Moves = 0;
            history.Clear();
        }

        /// <summary>
        /// The lights a press here flips: this one and the ones touching it (up, down, left, right) that are on the
        /// board. Three at a corner, four on an edge, five in the middle.
        /// </summary>
        public static List<Vector2Int> Flips(int x, int y)
        {
            var list = new List<Vector2Int>(5);
            foreach (var (dx, dy) in Plus)
            {
                int px = x + dx, py = y + dy;
                if (px >= 0 && py >= 0 && px < Size && py < Size) list.Add(new Vector2Int(px, py));
            }
            return list;
        }

        static readonly (int, int)[] Plus = { (0, 0), (0, -1), (-1, 0), (1, 0), (0, 1) };

        /// <summary>
        /// The fewest presses that make a clean merge from the board as it is now, top row first: the shortest way to
        /// all off and the shortest to all on, whichever needs fewer (all off when they tie). Every board this game
        /// deals can be solved; null only for one that can't.
        /// </summary>
        public List<Vector2Int> Shortest() => Shortest(lit, out _);

        /// <summary>As Shortest, and which way it ends: all on (true) or all off.</summary>
        public List<Vector2Int> Shortest(out bool allOn) => Shortest(lit, out allOn);

        /// <summary>How many presses Shortest needs (0 when it's solved).</summary>
        public int PressesLeft => Shortest()?.Count ?? -1;

        // On a 5 x 5 board, the top row's presses decide the rest: going down a row at a time, each light that isn't
        // what's wanted yet can only be fixed by pressing the one right under it (the presses below can't reach it).
        // So each of the 32 ways to press the top row leads to exactly one try, and a try works if the bottom row comes
        // out right. Four of the 32 work for each ending; the fewest presses of those is the shortest.
        static List<Vector2Int> Shortest(bool[] board, out bool allOn)
        {
            List<Vector2Int> best = null;
            allOn = false;
            var work = new bool[Size * Size];
            foreach (bool want in new[] { false, true })
                for (int top = 0; top < 1 << Size; top++)
                {
                    System.Array.Copy(board, work, work.Length);
                    var presses = new List<Vector2Int>();
                    for (int x = 0; x < Size; x++)
                        if ((top & (1 << x)) != 0) { FlipIn(work, x, 0); presses.Add(new Vector2Int(x, 0)); }
                    for (int y = 1; y < Size; y++)
                        for (int x = 0; x < Size; x++)
                            if (work[(y - 1) * Size + x] != want) { FlipIn(work, x, y); presses.Add(new Vector2Int(x, y)); }
                    bool ok = true;
                    for (int x = 0; x < Size && ok; x++) ok = work[(Size - 1) * Size + x] == want;
                    if (ok && (best == null || presses.Count < best.Count)) { best = presses; allOn = want; }
                }
            return best;
        }

        static void FlipIn(bool[] board, int x, int y)
        {
            foreach (var (dx, dy) in Plus)
            {
                int px = x + dx, py = y + dy;
                if (px >= 0 && py >= 0 && px < Size && py < Size) board[py * Size + px] = !board[py * Size + px];
            }
        }

        /// <summary>For tests: the presses that solve this layout (the ones that made it; the shortest for FromRows).</summary>
        public IReadOnlyList<Vector2Int> Solution => Layout >= 0 ? Layouts[Layout] : (IReadOnlyList<Vector2Int>)Shortest() ?? new List<Vector2Int>();

        void Flip(int x, int y)
        {
            Toggle(x, y);
            Toggle(x + 1, y);
            Toggle(x - 1, y);
            Toggle(x, y + 1);
            Toggle(x, y - 1);
        }

        void Toggle(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return;
            lit[y * Size + x] = !lit[y * Size + x];
        }
    }
}
