using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    /// <summary>
    /// Mission 3's repair puzzle, the merge conflict: Lights Out on a 5 x 5 board. Pressing a light flips it and the
    /// four next to it; every light the same, all on or all off, is a clean merge. The rules follow Firnox/LightsOut
    /// (Unlicense), whose design this follows; the code is our own. The layouts are hand-made (the gameplay plan: 3 to 4
    /// per puzzle, no generator): each is a few presses on a dark board, so pressing the same lights again solves it.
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

        public int Layout { get; }
        public int Moves { get; private set; }
        public int Lit { get { int n = 0; foreach (bool b in lit) if (b) n++; return n; } }
        /// <summary>All on or all off: a clean merge.</summary>
        public bool Solved => Lit == 0 || Lit == lit.Length;

        public LightsOutBoard(int layout)
        {
            Layout = Mathf.Abs(layout) % Layouts.Length;
            foreach (var p in Layouts[Layout]) Flip(p.x, p.y);
            System.Array.Copy(lit, start, lit.Length);
            Moves = 0;
        }

        public bool this[int x, int y] => lit[y * Size + x];

        /// <summary>A press: this light and its four neighbors flip.</summary>
        public void Press(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return;
            Flip(x, y);
            Moves++;
        }

        /// <summary>Back to the layout as it started.</summary>
        public void Reset()
        {
            System.Array.Copy(start, lit, lit.Length);
            Moves = 0;
        }

        /// <summary>For tests: the presses that solve this layout (the ones that made it).</summary>
        public IReadOnlyList<Vector2Int> Solution => Layouts[Layout];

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
