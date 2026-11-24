using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    /// <summary>
    /// Mission 5's repair puzzle, the dependency link: rotating pipes on a 5 x 5 board, after the rules of Net from Simon
    /// Tatham's Portable Puzzle Collection (MIT; mirrored at ghewgill/puzzles), whose design this follows; the code is our
    /// own. Each tile has pipe ends on some of its four sides; pressing it turns it a quarter clockwise. It's linked when
    /// every pipe end meets another and every tile connects back to the source in the middle. The layouts are hand-made
    /// (the gameplay plan: no generator): a solved network and how far each tile is turned out of place. Each layout
    /// links exactly one way (the smoke test searches them all), so the hint's way is the layout's own.
    /// </summary>
    public sealed class PipesBoard
    {
        public const int Size = 5;
        public const int Up = 1, Right = 2, Down = 4, Left = 8;
        public static readonly Vector2Int SourceCell = new Vector2Int(2, 2);
        // Each side: its bit, the step to the neighbor there, and the neighbor's side that faces back.
        static readonly (int side, int dx, int dy, int back)[] Sides = { (Up, 0, -1, Down), (Right, 1, 0, Left), (Down, 0, 1, Up), (Left, -1, 0, Right) };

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
        readonly Stack<int> history = new Stack<int>();

        public int Layout { get; }
        public int Moves { get; private set; }
        /// <summary>A turn to take back.</summary>
        public bool CanUndo => history.Count > 0;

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
            history.Push(y * Size + x);
            Light();
        }

        /// <summary>Takes back the last turn (three more quarter turns put it where it was). Null if there's none.</summary>
        public Vector2Int? Undo()
        {
            if (history.Count == 0) return null;
            int i = history.Pop();
            for (int k = 0; k < 3; k++) tiles[i] = Turn(tiles[i]);
            Moves--;
            Light();
            return new Vector2Int(i % Size, i / Size);
        }

        public void Reset()
        {
            System.Array.Copy(start, tiles, tiles.Length);
            Moves = 0;
            history.Clear();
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

        /// <summary>Quarter turns clockwise from one set of pipe ends to another: 0 to 3, or -1 if no turning gets there.</summary>
        public static int TurnsBetween(int from, int to)
        {
            for (int k = 0; k < 4; k++, from = Turn(from))
                if (from == to) return k;
            return -1;
        }

        /// <summary>
        /// The linked board the fewest turns from this one, as each tile's pipe ends: any arrangement that links, not only
        /// the layout's own, and a straight pipe turned half round counts as the same pipe. Ties go to
        /// <paramref name="prefer"/> (the last hint's), so the hints keep to one way through. Null if nothing links.
        /// </summary>
        public int[] Nearest(int[] prefer = null)
        {
            int[] best = null;
            int bestCost = int.MaxValue;
            Place(0, 0, new int[Size * Size], ref best, ref bestCost);
            if (best != null && prefer != null && prefer.Length == best.Length && Cost(prefer) == bestCost && Connected(prefer)) return prefer;
            return best;
        }

        /// <summary>
        /// The fewest turns from here to a linked board (<paramref name="target"/>, or the nearest), outward from the
        /// source: the tiles in the order the link reaches them, each tile's turns together. Empty once it's linked.
        /// </summary>
        public List<Vector2Int> Shortest(int[] target = null)
        {
            var list = new List<Vector2Int>();
            target ??= Nearest();
            if (target == null) return list;
            int source = SourceCell.y * Size + SourceCell.x;
            var seen = new bool[Size * Size];
            var queue = new Queue<int>();
            seen[source] = true;
            queue.Enqueue(source);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % Size, y = i / Size;
                for (int k = TurnsBetween(tiles[i], target[i]); k > 0; k--) list.Add(new Vector2Int(x, y));
                foreach (var (side, dx, dy, back) in Sides)
                {
                    int nx = x + dx, ny = y + dy;
                    if ((target[i] & side) == 0 || nx < 0 || ny < 0 || nx >= Size || ny >= Size) continue;
                    int n = ny * Size + nx;
                    if (seen[n] || (target[n] & back) == 0) continue;
                    seen[n] = true;
                    queue.Enqueue(n);
                }
            }
            return list;
        }

        /// <summary>How many turns the nearest linked board is from here.</summary>
        public int TurnsLeft => Shortest().Count;

        /// <summary>
        /// Dark tiles that link only to each other, with no pipe end left open: an island. It can never reach the source,
        /// so one of its tiles has to turn. The smallest is two dead ends facing each other.
        /// </summary>
        public bool HasIsland
        {
            get
            {
                var seen = new bool[Size * Size];
                var stack = new Stack<int>();
                for (int start = 0; start < seen.Length; start++)
                {
                    if (seen[start] || lit[start]) continue;
                    bool closed = true;
                    int count = 0;
                    seen[start] = true;
                    stack.Push(start);
                    while (stack.Count > 0)
                    {
                        int i = stack.Pop(), x = i % Size, y = i / Size;
                        count++;
                        foreach (var (side, dx, dy, back) in Sides)
                        {
                            if ((tiles[i] & side) == 0) continue;
                            int nx = x + dx, ny = y + dy;
                            int n = ny * Size + nx;
                            if (nx < 0 || ny < 0 || nx >= Size || ny >= Size || (tiles[n] & back) == 0) { closed = false; continue; }
                            if (!seen[n]) { seen[n] = true; stack.Push(n); }
                        }
                    }
                    if (closed && count > 1) return true;
                }
                return false;
            }
        }

        // The search: row by row, each tile in each way it can face (fewest turns first) that meets the tiles placed above
        // it and to its left and points nowhere off the board. A full board that links every tile to the source is a
        // candidate; the cheapest found first stays. Each layout's search visits under 40 placements.
        void Place(int i, int cost, int[] work, ref int[] best, ref int bestCost)
        {
            if (cost >= bestCost) return;
            if (i == work.Length)
            {
                if (Connected(work)) { best = (int[])work.Clone(); bestCost = cost; }
                return;
            }
            int x = i % Size, y = i / Size, t = tiles[i];
            for (int k = 0; k < 4; k++, t = Turn(t))
            {
                if (TurnsBetween(tiles[i], t) != k) continue; // fewer turns face it this way already (a straight pipe, a cross)
                if ((y == 0 && (t & Up) != 0) || (y == Size - 1 && (t & Down) != 0) || (x == 0 && (t & Left) != 0) || (x == Size - 1 && (t & Right) != 0)) continue;
                if (x > 0 && ((t & Left) != 0) != ((work[i - 1] & Right) != 0)) continue;
                if (y > 0 && ((t & Up) != 0) != ((work[i - Size] & Down) != 0)) continue;
                work[i] = t;
                Place(i + 1, cost + k, work, ref best, ref bestCost);
            }
        }

        // Turns from this board to an arrangement of its tiles (int.MaxValue if a tile can't face that way).
        int Cost(int[] target)
        {
            int cost = 0;
            for (int i = 0; i < tiles.Length; i++)
            {
                int k = TurnsBetween(tiles[i], target[i]);
                if (k < 0) return int.MaxValue;
                cost += k;
            }
            return cost;
        }

        // Every pipe end in an arrangement meets another (none off the board), and every tile reaches the source.
        static bool Connected(int[] t)
        {
            for (int i = 0; i < t.Length; i++)
                foreach (var (side, dx, dy, back) in Sides)
                {
                    if ((t[i] & side) == 0) continue;
                    int nx = i % Size + dx, ny = i / Size + dy;
                    if (nx < 0 || ny < 0 || nx >= Size || ny >= Size || (t[ny * Size + nx] & back) == 0) return false;
                }
            var seen = new bool[t.Length];
            var stack = new Stack<int>();
            int source = SourceCell.y * Size + SourceCell.x, reached = 1;
            seen[source] = true;
            stack.Push(source);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                foreach (var (side, dx, dy, _) in Sides)
                {
                    if ((t[i] & side) == 0) continue;
                    int n = (i / Size + dy) * Size + i % Size + dx; // ends all meet, so it's on the board
                    if (seen[n]) continue;
                    seen[n] = true;
                    reached++;
                    stack.Push(n);
                }
            }
            return reached == t.Length;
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
