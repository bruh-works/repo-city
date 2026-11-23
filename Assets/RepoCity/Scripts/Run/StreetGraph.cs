using System.Collections.Generic;
using Roy_T.AStar.Graphs;
using Roy_T.AStar.Paths;
using Roy_T.AStar.Primitives;
using UnityEngine;

namespace RepoCity.Run
{
    /// <summary>
    /// The streets around a run as a graph for roy-t/AStar (MIT): a node at each road vertex (and every 25 m along a long
    /// straight stretch), joined both ways along each road. The Overwriters route along it and walk the streets instead
    /// of cutting through buildings. Only the area around the run is built (a radius), to stay small in a web build; a
    /// route is one A* search (the plan's budget: at most one per agent per frame).
    ///
    /// Map tiles simplify their lines, so roads that meet often share no vertex: a side street ends a meter short of the
    /// road it joins, two streets cross with no point in common, or the same street runs on in the next tile a little
    /// off. So the graph is repaired before it's used: points closer than a meter and a half are one point, a dead end
    /// within 6 m of another road is joined to it, and roads that cross are joined where they cross. What's left
    /// unconnected (a footpath alone in a park, a road cut off by the radius) is dropped: only the largest connected
    /// piece is kept, so any two street spots have a route between them.
    /// </summary>
    public class StreetGraph
    {
        const float Snap = 1.5f, Step = 25f, Cell = 30f, JoinReach = 6f;
        // Every street is as fast as any other, so the quickest route is the shortest.
        static readonly Velocity Pace = Velocity.FromMetersPerSecond(10f);

        // Built first as points and links in local meters, repaired, then handed to AStar.
        readonly List<Vector2> points = new List<Vector2>();
        readonly List<HashSet<int>> links = new List<HashSet<int>>();
        readonly Dictionary<long, List<int>> snapCells = new Dictionary<long, List<int>>();

        Node[] nodes; // the AStar node for each point in the kept piece, else null
        readonly Dictionary<long, List<Node>> grid = new Dictionary<long, List<Node>>();
        readonly PathFinder finder = new PathFinder();
        readonly Vector3 origin;

        /// <summary>Street nodes in the graph (the kept piece).</summary>
        public int NodeCount { get; private set; }
        /// <summary>Connected pieces before only the largest was kept, and how many points that dropped.</summary>
        public int Pieces { get; private set; }
        public int Dropped { get; private set; }
        /// <summary>Dead ends joined to a road nearby, and crossings joined.</summary>
        public int DeadEndsJoined { get; private set; }
        public int CrossingsJoined { get; private set; }
        /// <summary>A* searches run so far.</summary>
        public int Searches { get; private set; }

        /// <summary>The streets within <paramref name="radius"/> meters of <paramref name="center"/> (world).</summary>
        public StreetGraph(List<RealLine> roads, Vector3 worldOrigin, Vector3 center, float radius)
        {
            origin = worldOrigin;
            var c = new Vector2(center.x - origin.x, center.z - origin.z);
            float r2 = radius * radius;
            foreach (var road in roads)
            {
                var pts = road.points;
                for (int i = 0; i + 1 < pts.Length; i++)
                {
                    Vector2 a = pts[i], b = pts[i + 1];
                    if ((a - c).sqrMagnitude > r2 && (b - c).sqrMagnitude > r2) continue;
                    int steps = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / Step));
                    int previous = PointAt(a);
                    for (int k = 1; k <= steps; k++)
                    {
                        int next = PointAt(Vector2.Lerp(a, b, k / (float)steps));
                        Link(previous, next);
                        previous = next;
                    }
                }
            }
            JoinDeadEnds();
            JoinCrossings();
            KeepLargestPiece();
        }

        static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

        // The point here: an existing one within a meter and a half (in any neighboring snap cell), or a new one.
        int PointAt(Vector2 p)
        {
            int cx = Mathf.FloorToInt(p.x / Snap), cy = Mathf.FloorToInt(p.y / Snap);
            int best = -1;
            float bestD = Snap * Snap;
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int y = cy - 1; y <= cy + 1; y++)
                {
                    if (!snapCells.TryGetValue(Key(x, y), out var list)) continue;
                    foreach (int i in list)
                    {
                        float d = (points[i] - p).sqrMagnitude;
                        if (d <= bestD) { bestD = d; best = i; }
                    }
                }
            if (best >= 0) return best;
            points.Add(p);
            links.Add(new HashSet<int>());
            long key = Key(cx, cy);
            if (!snapCells.TryGetValue(key, out var cell)) snapCells[key] = cell = new List<int>();
            cell.Add(points.Count - 1);
            return points.Count - 1;
        }

        void Link(int a, int b)
        {
            if (a == b) return;
            links[a].Add(b);
            links[b].Add(a);
        }

        void Unlink(int a, int b)
        {
            links[a].Remove(b);
            links[b].Remove(a);
        }

        List<(int a, int b)> Edges()
        {
            var edges = new List<(int, int)>();
            for (int i = 0; i < links.Count; i++)
                foreach (int j in links[i])
                    if (i < j) edges.Add((i, j));
            return edges;
        }

        // Which edges pass near each cell (their bounds grown by <paramref name="grow"/>).
        Dictionary<long, List<int>> EdgeCells(List<(int a, int b)> edges, float grow)
        {
            var cells = new Dictionary<long, List<int>>();
            for (int e = 0; e < edges.Count; e++) AddEdgeToCells(cells, edges, e, grow);
            return cells;
        }

        void AddEdgeToCells(Dictionary<long, List<int>> cells, List<(int a, int b)> edges, int e, float grow)
        {
            Vector2 p = points[edges[e].a], q = points[edges[e].b];
            int x0 = Mathf.FloorToInt((Mathf.Min(p.x, q.x) - grow) / Cell), x1 = Mathf.FloorToInt((Mathf.Max(p.x, q.x) + grow) / Cell);
            int y0 = Mathf.FloorToInt((Mathf.Min(p.y, q.y) - grow) / Cell), y1 = Mathf.FloorToInt((Mathf.Max(p.y, q.y) + grow) / Cell);
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                {
                    long key = Key(x, y);
                    if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<int>();
                    list.Add(e);
                }
        }

        // A street that stops just short of another (the tile dropped the shared point): join it to the nearest spot on
        // a road within 6 m, splitting that road there.
        void JoinDeadEnds()
        {
            var edges = Edges();
            var cells = EdgeCells(edges, JoinReach);
            int original = points.Count;
            for (int i = 0; i < original; i++)
            {
                if (links[i].Count != 1) continue;
                int neighbor = -1;
                foreach (int n in links[i]) neighbor = n;
                var p = points[i];
                if (!cells.TryGetValue(Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell)), out var near)) continue;
                int best = -1;
                float bestD = JoinReach, bestT = 0f;
                foreach (int e in near)
                {
                    var (a, b) = edges[e];
                    if (a == i || b == i || a == neighbor || b == neighbor) continue; // its own street
                    if (!links[a].Contains(b)) continue; // split since
                    float t = Closest(points[a], points[b], p, out float d);
                    if (d < bestD) { bestD = d; best = e; bestT = t; }
                }
                if (best < 0) continue;
                var (ea, eb) = edges[best];
                var at = Vector2.Lerp(points[ea], points[eb], bestT);
                int target;
                if ((at - points[ea]).sqrMagnitude <= Snap * Snap) target = ea;
                else if ((at - points[eb]).sqrMagnitude <= Snap * Snap) target = eb;
                else
                {
                    target = NewPoint(at);
                    Unlink(ea, eb);
                    Link(ea, target);
                    Link(target, eb);
                    edges[best] = (ea, target);
                    edges.Add((target, eb));
                    AddEdgeToCells(cells, edges, best, JoinReach);
                    AddEdgeToCells(cells, edges, edges.Count - 1, JoinReach);
                }
                Link(i, target);
                DeadEndsJoined++;
            }
        }

        // Two streets that cross with no point in common: joined where they cross.
        void JoinCrossings()
        {
            var edges = Edges();
            var cells = EdgeCells(edges, 0f);
            var tested = new HashSet<long>();
            var splits = new Dictionary<int, List<(float t, int point)>>();
            foreach (var list in cells.Values)
                for (int i = 0; i < list.Count; i++)
                    for (int j = i + 1; j < list.Count; j++)
                    {
                        int e1 = Mathf.Min(list[i], list[j]), e2 = Mathf.Max(list[i], list[j]);
                        if (!tested.Add(((long)e1 << 32) | (uint)e2)) continue;
                        var (a, b) = edges[e1];
                        var (c, d) = edges[e2];
                        if (a == c || a == d || b == c || b == d) continue;
                        if (!Cross(points[a], points[b], points[c], points[d], out float t, out float u)) continue;
                        int at = PointAt(Vector2.Lerp(points[a], points[b], t));
                        AddSplit(splits, e1, t, at);
                        AddSplit(splits, e2, u, at);
                        CrossingsJoined++;
                    }
            foreach (var pair in splits)
            {
                var (a, b) = edges[pair.Key];
                var along = pair.Value;
                along.Sort((x, y) => x.t.CompareTo(y.t));
                Unlink(a, b);
                int previous = a;
                foreach (var (_, point) in along)
                {
                    Link(previous, point);
                    previous = point;
                }
                Link(previous, b);
            }
        }

        static void AddSplit(Dictionary<int, List<(float, int)>> splits, int edge, float t, int point)
        {
            if (!splits.TryGetValue(edge, out var list)) splits[edge] = list = new List<(float, int)>();
            list.Add((t, point));
        }

        int NewPoint(Vector2 p)
        {
            points.Add(p);
            links.Add(new HashSet<int>());
            long key = Key(Mathf.FloorToInt(p.x / Snap), Mathf.FloorToInt(p.y / Snap));
            if (!snapCells.TryGetValue(key, out var cell)) snapCells[key] = cell = new List<int>();
            cell.Add(points.Count - 1);
            return points.Count - 1;
        }

        // Where on segment ab the point nearest p is (0 to 1), and how far it is.
        static float Closest(Vector2 a, Vector2 b, Vector2 p, out float distance)
        {
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            float t = len2 < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            distance = (a + ab * t - p).magnitude;
            return t;
        }

        // Segments ab and cd crossing inside both (not at their ends): where along each.
        static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out float t, out float u)
        {
            t = u = 0f;
            var r = b - a;
            var s = d - c;
            float denom = r.x * s.y - r.y * s.x;
            if (Mathf.Abs(denom) < 1e-6f) return false; // parallel
            var ac = c - a;
            t = (ac.x * s.y - ac.y * s.x) / denom;
            u = (ac.x * r.y - ac.y * r.x) / denom;
            const float inside = 0.02f;
            return t > inside && t < 1f - inside && u > inside && u < 1f - inside;
        }

        // Only the largest connected piece becomes the AStar graph.
        void KeepLargestPiece()
        {
            var piece = new int[points.Count];
            for (int i = 0; i < piece.Length; i++) piece[i] = -1;
            int pieces = 0, largest = -1, largestSize = 0;
            var queue = new Queue<int>();
            for (int i = 0; i < points.Count; i++)
            {
                if (piece[i] >= 0 || links[i].Count == 0) continue;
                int size = 0;
                piece[i] = pieces;
                queue.Enqueue(i);
                while (queue.Count > 0)
                {
                    int n = queue.Dequeue();
                    size++;
                    foreach (int m in links[n])
                        if (piece[m] < 0) { piece[m] = pieces; queue.Enqueue(m); }
                }
                if (size > largestSize) { largestSize = size; largest = pieces; }
                pieces++;
            }
            Pieces = pieces;
            nodes = new Node[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                if (piece[i] != largest || largest < 0) continue;
                var node = new Node(new Position(points[i].x, points[i].y));
                nodes[i] = node;
                long cell = Key(Mathf.FloorToInt(points[i].x / Cell), Mathf.FloorToInt(points[i].y / Cell));
                if (!grid.TryGetValue(cell, out var list)) grid[cell] = list = new List<Node>();
                list.Add(node);
            }
            for (int i = 0; i < points.Count; i++)
            {
                if (nodes[i] == null) continue;
                foreach (int j in links[i])
                    if (nodes[j] != null) nodes[i].Connect(nodes[j], Pace); // each direction once: j's loop adds the other
            }
            NodeCount = largestSize;
            Dropped = points.Count - largestSize;
            // The AStar nodes are all a route needs now. Let the build's scaffolding go: on the web the garbage collector
            // stops the game to scan everything still alive, so less alive means shorter stops.
            points.Clear();
            points.TrimExcess();
            links.Clear();
            links.TrimExcess();
            snapCells.Clear();
        }

        Vector3 World(INode n) => origin + new Vector3(n.Position.X, 0f, n.Position.Y);

        /// <summary>The street point nearest a spot (world) within <paramref name="reach"/> meters; false if there's none.</summary>
        public bool NearestStreet(Vector3 world, float reach, out Vector3 at)
        {
            var n = Nearest(world, reach);
            at = n != null ? World(n) : world;
            return n != null;
        }

        /// <summary>The street node nearest a spot (world), within <paramref name="reach"/> meters, or null.</summary>
        public Node Nearest(Vector3 world, float reach)
        {
            var p = new Vector2(world.x - origin.x, world.z - origin.z);
            int r = Mathf.CeilToInt(reach / Cell);
            int cx = Mathf.FloorToInt(p.x / Cell), cy = Mathf.FloorToInt(p.y / Cell);
            Node best = null;
            float bestD = reach * reach;
            for (int x = cx - r; x <= cx + r; x++)
                for (int y = cy - r; y <= cy + r; y++)
                {
                    if (!grid.TryGetValue(Key(x, y), out var list)) continue;
                    foreach (var n in list)
                    {
                        float dx = n.Position.X - p.x, dy = n.Position.Y - p.y, d = dx * dx + dy * dy;
                        if (d < bestD) { bestD = d; best = n; }
                    }
                }
            return best;
        }

        /// <summary>
        /// A route along the streets from one spot to another (world points, the first at the street node nearest
        /// <paramref name="from"/>); false if either end is off the streets (more than 90 m from one).
        /// </summary>
        public bool Route(Vector3 from, Vector3 to, List<Vector3> into)
        {
            into.Clear();
            var a = Nearest(from, 90f);
            var b = Nearest(to, 90f);
            if (a == null || b == null) return false;
            Searches++;
            var path = finder.FindPath(a, b, Pace);
            into.Add(World(a));
            foreach (var e in path.Edges) into.Add(World(e.End));
            return path.Type == PathType.Complete;
        }

        /// <summary>
        /// A patrol loop around a spot: three street corners 40 to <paramref name="radius"/> meters away in different
        /// directions, joined along the streets and back to the first. Empty if the streets there don't allow one.
        /// </summary>
        public List<Vector3> PatrolLoop(Vector3 around, float radius, System.Random random)
        {
            var loop = new List<Vector3>();
            var corners = new List<Vector3>();
            var p = new Vector2(around.x - origin.x, around.z - origin.z);
            float start = (float)random.NextDouble() * 360f;
            for (int k = 0; k < 3; k++)
            {
                float angle = (start + k * 120f) * Mathf.Deg2Rad;
                float distance = Mathf.Lerp(40f, radius, (float)random.NextDouble());
                var target = origin + new Vector3(p.x + Mathf.Cos(angle) * distance, 0f, p.y + Mathf.Sin(angle) * distance);
                var n = Nearest(target, 60f);
                if (n != null) corners.Add(World(n));
            }
            if (corners.Count < 2) return loop;
            var leg = new List<Vector3>();
            for (int k = 0; k < corners.Count; k++)
            {
                if (!Route(corners[k], corners[(k + 1) % corners.Count], leg)) continue;
                if (loop.Count > 0 && leg.Count > 0) leg.RemoveAt(0);
                loop.AddRange(leg);
            }
            return loop;
        }

        /// <summary>For tests: how many street nodes a search from this spot can reach (its connected piece of street).</summary>
        public int Reachable(Vector3 from)
        {
            var start = Nearest(from, 90f);
            if (start == null) return 0;
            var seen = new HashSet<INode> { start };
            var queue = new Queue<INode>();
            queue.Enqueue(start);
            while (queue.Count > 0)
                foreach (var e in queue.Dequeue().Outgoing)
                    if (seen.Add(e.End)) queue.Enqueue(e.End);
            return seen.Count;
        }
    }
}
