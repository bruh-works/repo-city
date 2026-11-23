using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    /// <summary>
    /// Mission 5's repair puzzle, the dependency link: rotating pipes on a 5 x 5 board, after the rules of Net from Simon
    /// Tatham's Portable Puzzle Collection (MIT; mirrored at ghewgill/puzzles), whose design this follows; the code is our
    /// own. Each tile has pipe ends on some of its four sides; pressing it turns it a quarter clockwise. It's linked when
    /// every pipe end meets another and every tile connects back to the source in the middle. The layouts are hand-made
    /// (the gameplay plan: no generator): a solved network and how far each tile is turned out of place.
    /// </summary>
    public sealed class PipesBoard
    {
        public const int Size = 5;
        public const int Up = 1, Right = 2, Down = 4, Left = 8;
        public static readonly Vector2Int SourceCell = new Vector2Int(2, 2);

        // Each layout: the solved tiles (hex digits of the side bits, a row per word) and the quarter turns that scramble them.
        static readonly (string solved, string turns)[] Layouts =
        {
            ("2C6C4 6D53D 55169 51694 3ABA9", "21121 22110 22332 13323 33332"),
            ("6AAAC 3C6A9 6912C 3C2ED 2BA91", "31101 32002 31111 12110 21303"),
            ("46AE8 5783C 792A9 56C2C 393A9", "10110 32123 13311 23323 13123"),
            ("686C4 7A955 3C295 452ED 3BA91", "11132 03113 01202 20111 01122"),
        };

        public static int LayoutCount => Layouts.Length;

        readonly int[] tiles = new int[Size * Size];
        readonly int[] start = new int[Size * Size];
        readonly int[] turns = new int[Size * Size];
        readonly bool[] lit = new bool[Size * Size];

        public int Layout { get; }
        public int Moves { get; private set; }

        public PipesBoard(int layout)
        {
            Layout = Mathf.Abs(layout) % Layouts.Length;
            var (solved, scramble) = Layouts[Layout];
            var rows = solved.Split(' ');
            var turnRows = scramble.Split(' ');
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int t = System.Convert.ToInt32(rows[y][x].ToString(), 16);
                    int r = turnRows[y][x] - '0';
                    for (int k = 0; k < r; k++) t = Turn(t);
                    tiles[y * Size + x] = start[y * Size + x] = t;
                    turns[y * Size + x] = r;
                }
            Moves = 0;
            Light();
        }

        /// <summary>A tile's pipe ends (Up | Right | Down | Left).</summary>
        public int this[int x, int y] => tiles[y * Size + x];
        /// <summary>Connected back to the source right now.</summary>
        public bool Lit(int x, int y) => lit[y * Size + x];
        public int LitCount { get { int n = 0; foreach (bool b in lit) if (b) n++; return n; } }

        /// <summary>A quarter turn clockwise: up to right, right to down, down to left, left to up.</summary>
        public static int Turn(int t) => ((t << 1) | (t >> 3)) & 15;

        public void Press(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return;
            tiles[y * Size + x] = Turn(tiles[y * Size + x]);
            Moves++;
            Light();
        }

        public void Reset()
        {
            System.Array.Copy(start, tiles, tiles.Length);
            Moves = 0;
            Light();
        }

        /// <summary>Every pipe end meets another (none into the frame), and every tile is lit.</summary>
        public bool Solved
        {
            get
            {
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        int t = this[x, y];
                        if ((t & Up) != 0 && (y == 0 || (this[x, y - 1] & Down) == 0)) return false;
                        if ((t & Down) != 0 && (y == Size - 1 || (this[x, y + 1] & Up) == 0)) return false;
                        if ((t & Left) != 0 && (x == 0 || (this[x - 1, y] & Right) == 0)) return false;
                        if ((t & Right) != 0 && (x == Size - 1 || (this[x + 1, y] & Left) == 0)) return false;
                    }
                return LitCount == tiles.Length;
            }
        }

        /// <summary>For tests: the presses that put each tile back (a tile turned r quarters needs 4 - r more).</summary>
        public List<Vector2Int> Solution
        {
            get
            {
                var list = new List<Vector2Int>();
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                        for (int k = 0; k < (4 - turns[y * Size + x]) % 4; k++) list.Add(new Vector2Int(x, y));
                return list;
            }
        }

        // Which tiles connect back to the source through pipe ends that meet.
        void Light()
        {
            System.Array.Clear(lit, 0, lit.Length);
            var stack = new Stack<Vector2Int>();
            stack.Push(SourceCell);
            lit[SourceCell.y * Size + SourceCell.x] = true;
            while (stack.Count > 0)
            {
                var c = stack.Pop();
                int t = this[c.x, c.y];
                Step(c, t, Up, 0, -1, Down, stack);
                Step(c, t, Down, 0, 1, Up, stack);
                Step(c, t, Left, -1, 0, Right, stack);
                Step(c, t, Right, 1, 0, Left, stack);
            }
        }

        void Step(Vector2Int c, int t, int side, int dx, int dy, int back, Stack<Vector2Int> stack)
        {
            if ((t & side) == 0) return;
            int nx = c.x + dx, ny = c.y + dy;
            if (nx < 0 || ny < 0 || nx >= Size || ny >= Size) return;
            int i = ny * Size + nx;
            if (lit[i] || (tiles[i] & back) == 0) return;
            lit[i] = true;
            stack.Push(new Vector2Int(nx, ny));
        }
    }
}
