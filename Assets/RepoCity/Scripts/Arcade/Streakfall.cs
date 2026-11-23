using System;
using System.Collections.Generic;

namespace RepoCity.Arcade
{
    /// <summary>
    /// STREAKFALL, the plaza arcade's falling-commit machine (the planning folder's concept-art/concept-art.md, pieces 1
    /// and 2; our own game and code). The well is the contribution graph on its side: 7 days wide (Sun to Sat) and 13
    /// weeks tall, one quarter, this week at the bottom. Each piece is a commit: 1 to 5 cells of mixed greens, bigger
    /// the longer its message, and the messages are the city's real open issues. A full row is a full week: it flashes,
    /// scores its greens and ships into the 53-week year graph above, which shifts one column left. SHIFT stashes a
    /// commit (one swap a drop). The level is the graph's "Less to More" legend: a step every 7 weeks shipped.
    /// Plain C#: StreakfallMachine draws it and reads the keys.
    /// </summary>
    public class Streakfall
    {
        public const int Width = 7, Height = 13, Spare = 4, YearWeeks = 53, LevelEvery = 7, Levels = 5, YearGoal = 52;
        public const int YearBonus = 1337; // the jam's 13:37
        public const float SoftDropSeconds = 0.05f, LockSeconds = 0.45f, ClearSeconds = 0.3f;
        static readonly float[] Gravity = { 0.85f, 0.68f, 0.52f, 0.4f, 0.3f };
        static readonly float[] Together = { 0f, 1f, 1.5f, 2f, 3f }; // rows shipped at once: 1, 2, 3, 4+

        public struct Cell
        {
            public int x, y;
            public Cell(int x, int y) { this.x = x; this.y = y; }
        }

        public class Commit
        {
            public string hash, message;
            public Cell[] cells;   // from (0,0) up and right
            public byte[] shades;  // a green per cell, 1 (light) to 4 (dark)
            public int Size => cells.Length;
        }

        // The shapes, by cell count (our own picks; any of four turns is used).
        static readonly Cell[][][] Shapes =
        {
            new[] { C((0, 0)) },
            new[] { C((0, 0), (1, 0)) },
            new[] { C((0, 0), (1, 0), (2, 0)), C((0, 0), (1, 0), (0, 1)) },
            new[] { C((0, 0), (1, 0), (2, 0), (3, 0)), C((0, 0), (1, 0), (0, 1), (1, 1)), C((0, 0), (1, 0), (2, 0), (1, 1)),
                    C((0, 0), (1, 0), (2, 0), (2, 1)), C((0, 0), (1, 0), (1, 1), (2, 1)) },
            new[] { C((0, 0), (1, 0), (2, 0), (0, 1), (1, 1)), C((0, 0), (2, 0), (0, 1), (1, 1), (2, 1)), C((0, 0), (1, 0), (2, 0), (3, 0), (0, 1)),
                    C((0, 0), (1, 0), (2, 0), (1, 1), (1, 2)), C((0, 0), (1, 0), (2, 0), (0, 1), (0, 2)), C((0, 0), (1, 0), (1, 1), (2, 1), (3, 1)),
                    C((1, 0), (0, 1), (1, 1), (2, 1), (1, 2)) },
        };

        static Cell[] C(params (int x, int y)[] cells)
        {
            var list = new Cell[cells.Length];
            for (int i = 0; i < cells.Length; i++) list[i] = new Cell(cells[i].x, cells[i].y);
            return list;
        }

        /// <summary>The well: 0 empty, else a green (1-4). Rows above Height are where a commit comes in.</summary>
        public readonly byte[,] Grid = new byte[Width, Height + Spare];
        /// <summary>The shipped weeks for the year graph, oldest first (up to 53): each a column of 7 greens.</summary>
        public readonly List<byte[]> Year = new List<byte[]>();
        /// <summary>The rows flashing as their weeks ship (empty most of the time).</summary>
        public readonly List<int> Clearing = new List<int>();
        public Commit Current { get; private set; }
        public Commit Next { get; private set; }
        public Commit Stashed { get; private set; }
        public int X { get; private set; }
        public int Y { get; private set; }
        public int Contributions { get; private set; }
        public int Streak { get; private set; }
        public int BestStreak { get; private set; }
        public int WeeksShipped { get; private set; }
        public int Commits { get; private set; }
        public bool Over { get; private set; }
        public bool StashUsed { get; private set; }
        /// <summary>The year graph filled (52 weeks): a bonus once.</summary>
        public bool YearShipped { get; private set; }
        public int Level => Math.Min(Levels, 1 + WeeksShipped / LevelEvery);
        /// <summary>What just happened, for the screen ("2 weeks shipped +84", "YEAR SHIPPED +1337"); cleared by the reader.</summary>
        public string News = "";

        readonly Random random;
        readonly Func<Random, (string hash, string message)> messages;
        float fall, lockTimer, clearTimer;
        int lockMoves;

        public Streakfall(int seed, Func<Random, (string hash, string message)> messages)
        {
            random = new Random(seed);
            this.messages = messages;
            Next = MakeCommit();
            Spawn();
        }

        // A commit: a real issue's message, its size from its length (with a nudge either way now and then).
        Commit MakeCommit()
        {
            var (hash, message) = messages(random);
            int len = message.Length;
            int size = len <= 18 ? 1 : len <= 28 ? 2 : len <= 40 ? 3 : len <= 54 ? 4 : 5;
            if (random.NextDouble() < 0.25) size = Math.Max(1, Math.Min(5, size + (random.Next(2) == 0 ? -1 : 1)));
            var options = Shapes[size - 1];
            var cells = (Cell[])options[random.Next(options.Length)].Clone();
            for (int turns = random.Next(4); turns > 0; turns--) cells = Turn(cells);
            var shades = new byte[cells.Length];
            for (int i = 0; i < shades.Length; i++) shades[i] = (byte)(1 + Math.Min(3, random.Next(4) + (random.Next(3) == 0 ? 1 : 0)));
            return new Commit { hash = hash, message = message, cells = cells, shades = shades };
        }

        // A quarter turn, moved back to start at (0,0).
        static Cell[] Turn(Cell[] cells)
        {
            var turned = new Cell[cells.Length];
            int minX = int.MaxValue, minY = int.MaxValue;
            for (int i = 0; i < cells.Length; i++)
            {
                turned[i] = new Cell(cells[i].y, -cells[i].x);
                minX = Math.Min(minX, turned[i].x);
                minY = Math.Min(minY, turned[i].y);
            }
            for (int i = 0; i < turned.Length; i++) turned[i] = new Cell(turned[i].x - minX, turned[i].y - minY);
            return turned;
        }

        static int Span(Cell[] cells, bool tall)
        {
            int most = 0;
            foreach (var c in cells) most = Math.Max(most, tall ? c.y : c.x);
            return most + 1;
        }

        public bool Fits(Cell[] cells, int x, int y)
        {
            foreach (var c in cells)
            {
                int cx = x + c.x, cy = y + c.y;
                if (cx < 0 || cx >= Width || cy < 0 || cy >= Height + Spare || Grid[cx, cy] != 0) return false;
            }
            return true;
        }

        // The next commit comes in at the top of the visible well; if it can't, the quarter's full.
        void Spawn()
        {
            Current = Next;
            Next = MakeCommit();
            StashUsed = false;
            X = (Width - Span(Current.cells, false)) / 2;
            Y = Height - Span(Current.cells, true);
            fall = lockTimer = 0f;
            lockMoves = 0;
            if (!Fits(Current.cells, X, Y)) Over = true;
        }

        public bool Move(int dx)
        {
            if (!Live || !Fits(Current.cells, X + dx, Y)) return false;
            X += dx;
            Nudged();
            return true;
        }

        /// <summary>A quarter turn, shifted up to two cells sideways (or one up) to fit.</summary>
        public bool Rotate()
        {
            if (!Live) return false;
            var turned = Turn(Current.cells);
            foreach (var (dx, dy) in new[] { (0, 0), (-1, 0), (1, 0), (-2, 0), (2, 0), (0, 1) })
                if (Fits(turned, X + dx, Y + dy))
                {
                    Current.cells = turned;
                    X += dx;
                    Y += dy;
                    Nudged();
                    return true;
                }
            return false;
        }

        // A move or turn while resting on something gives it a little longer (a few times).
        void Nudged()
        {
            if (lockTimer > 0f && lockMoves < 8) { lockTimer = 0f; lockMoves++; }
        }

        public void HardDrop()
        {
            if (!Live) return;
            int dropped = 0;
            while (Fits(Current.cells, X, Y - 1)) { Y--; dropped++; }
            Contributions += dropped; // a little for committing fast
            Lock();
        }

        /// <summary>SHIFT: the commit goes to the stash and the stashed one (or the next) comes in. Once a drop.</summary>
        public bool Stash()
        {
            if (!Live || StashUsed) return false;
            var put = Current;
            if (Stashed == null) { Stashed = put; Spawn(); }
            else
            {
                Current = Stashed;
                Stashed = put;
                X = (Width - Span(Current.cells, false)) / 2;
                Y = Height - Span(Current.cells, true);
                fall = lockTimer = 0f;
                if (!Fits(Current.cells, X, Y)) Over = true;
            }
            StashUsed = true;
            return true;
        }

        bool Live => !Over && Clearing.Count == 0 && Current != null;

        /// <summary>Time passes: gravity (faster held down), the lock, the weeks shipping.</summary>
        public void Tick(float dt, bool softDrop)
        {
            if (Over) return;
            if (Clearing.Count > 0)
            {
                clearTimer -= dt;
                if (clearTimer <= 0f) Ship();
                return;
            }
            float interval = softDrop ? SoftDropSeconds : Gravity[Level - 1];
            if (Fits(Current.cells, X, Y - 1))
            {
                lockTimer = 0f;
                fall += dt;
                while (fall >= interval && Fits(Current.cells, X, Y - 1))
                {
                    fall -= interval;
                    Y--;
                    if (softDrop) Contributions++;
                }
            }
            else
            {
                fall = 0f;
                lockTimer += dt;
                if (lockTimer >= LockSeconds) Lock();
            }
        }

        void Lock()
        {
            for (int i = 0; i < Current.cells.Length; i++)
            {
                var c = Current.cells[i];
                Grid[X + c.x, Y + c.y] = Current.shades[i];
            }
            Commits++;
            // Anything left above the quarter: it's full.
            for (int x = 0; x < Width; x++)
                for (int y = Height; y < Height + Spare; y++)
                    if (Grid[x, y] != 0) Over = true;
            for (int y = 0; y < Height; y++)
            {
                bool full = true;
                for (int x = 0; x < Width && full; x++) full = Grid[x, y] != 0;
                if (full) Clearing.Add(y);
            }
            if (Clearing.Count == 0)
            {
                Streak = 0;
                if (!Over) Spawn();
                return;
            }
            // Each full week scores its greens, times the level, more for several at once.
            int greens = 0;
            foreach (int y in Clearing) for (int x = 0; x < Width; x++) greens += Grid[x, y];
            int gained = (int)Math.Round(greens * Level * Together[Math.Min(4, Clearing.Count)]);
            Contributions += gained;
            Streak++;
            BestStreak = Math.Max(BestStreak, Streak);
            News = $"{Clearing.Count} week{(Clearing.Count == 1 ? "" : "s")} shipped  +{gained}";
            clearTimer = ClearSeconds;
        }

        // The flashing weeks go into the year graph (it shifts left) and the rows above come down.
        void Ship()
        {
            Clearing.Sort();
            foreach (int y in Clearing)
            {
                var week = new byte[Width];
                for (int x = 0; x < Width; x++) week[x] = Grid[x, y];
                Year.Add(week);
                if (Year.Count > YearWeeks) Year.RemoveAt(0);
            }
            for (int k = Clearing.Count - 1; k >= 0; k--)
            {
                int row = Clearing[k];
                for (int y = row; y < Height + Spare - 1; y++)
                    for (int x = 0; x < Width; x++) Grid[x, y] = Grid[x, y + 1];
                for (int x = 0; x < Width; x++) Grid[x, Height + Spare - 1] = 0;
            }
            WeeksShipped += Clearing.Count;
            Clearing.Clear();
            if (!YearShipped && WeeksShipped >= YearGoal)
            {
                YearShipped = true;
                Contributions += YearBonus;
                News = $"YEAR SHIPPED  +{YearBonus}";
            }
            Spawn();
        }

        /// <summary>For tests: fill a row but one cell, so the next one-cell commit there ships the week.</summary>
        public void TestAlmostFull(int y, int gap)
        {
            for (int x = 0; x < Width; x++) Grid[x, y] = (byte)(x == gap ? 0 : 2);
        }
    }
}
