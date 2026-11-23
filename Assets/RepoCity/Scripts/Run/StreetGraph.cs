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

        /// <summary>
        /// The streets within <paramref name="radius"/> meters of <paramref name="center"/> (world). With
        /// <paramref name="joinPieces"/> (for the simulation's walker), pieces the map's streets leave apart are joined
        /// across open ground where a straight walk between them is clear, as a player would cross: Hangzhou's Olympic
        /// center has streets of its own that no street on the map joins to the rest.
        /// </summary>
        public StreetGraph(List<RealLine> roads, Vector3 worldOrigin, Vector3 center, float radius, bool joinPieces = false)
        {
            var total = System.Diagnostics.Stopwatch.StartNew();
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
            var watch = System.Diagnostics.Stopwatch.StartNew();
            DropBlocked();
            BlockedMs = watch.ElapsedMilliseconds;
            if (joinPieces) JoinPieces();
            KeepLargestPiece();
            BuildMs = total.ElapsedMilliseconds;
        }

        /// <summary>For tests: how long the whole build took (milliseconds).</summary>
        public long BuildMs { get; private set; }

        /// <summary>For tests: pieces joined to the rest across open ground (with joinPieces).</summary>
        public int PiecesJoined { get; private set; }

        // Each piece of 20 points or more, joined to the largest (or one joined to it already) by a straight walk of up to
        // 1.2 km with nothing in the way (Hangzhou's Qiantang is about 1 km wide, and water is walkable ground here):
        // between the closest pairs of points first, a few dozen tries at most.
        void JoinPieces()
        {
            const float Reach = 1200f, HashCell = 40f;
            var piece = new int[points.Count];
            for (int i = 0; i < piece.Length; i++) piece[i] = -1;
            var members = new List<List<int>>();
            var queue = new Queue<int>();
            for (int i = 0; i < points.Count; i++)
            {
                if (piece[i] >= 0 || links[i].Count == 0) continue;
                var list = new List<int>();
                piece[i] = members.Count;
                queue.Enqueue(i);
                while (queue.Count > 0)
                {
                    int n = queue.Dequeue();
                    list.Add(n);
                    foreach (int m in links[n])
                        if (piece[m] < 0) { piece[m] = members.Count; queue.Enqueue(m); }
                }
                members.Add(list);
            }
            if (members.Count < 2) return;
            int main = 0;
            for (int p = 1; p < members.Count; p++) if (members[p].Count > members[main].Count) main = p;
            var hash = new Dictionary<long, List<int>>();
            void Hash(int i)
            {
                long key = Key(Mathf.FloorToInt(points[i].x / HashCell), Mathf.FloorToInt(points[i].y / HashCell));
                if (!hash.TryGetValue(key, out var l)) hash[key] = l = new List<int>();
                l.Add(i);
            }
            foreach (int i in members[main]) Hash(i);
            // The joined point nearest p within reach (rings of cells outward, stopping once nothing nearer can be found).
            int NearestJoined(Vector2 p, out float d2)
            {
                int cx = Mathf.FloorToInt(p.x / HashCell), cy = Mathf.FloorToInt(p.y / HashCell);
                int rings = Mathf.CeilToInt(Reach / HashCell), found = -1;
                d2 = Reach * Reach;
                for (int ring = 0; ring <= rings; ring++)
                {
                    if (found >= 0 && (ring - 1) * HashCell > Mathf.Sqrt(d2)) break;
                    for (int x = cx - ring; x <= cx + ring; x++)
                        for (int y = cy - ring; y <= cy + ring; y++)
                        {
                            if (Mathf.Max(Mathf.Abs(x - cx), Mathf.Abs(y - cy)) != ring || !hash.TryGetValue(Key(x, y), out var l)) continue;
                            foreach (int j in l)
                            {
                                float d = (points[j] - p).sqrMagnitude;
                                if (d < d2) { d2 = d; found = j; }
                            }
                        }
                }
                return found;
            }
            var joined = new bool[members.Count];
            joined[main] = true;
            for (bool any = true; any;)
            {
                any = false;
                for (int p = 0; p < members.Count; p++)
                {
                    if (joined[p] || members[p].Count < 20) continue;
                    var pairs = new List<(float d, int a, int b)>();
                    int step = Mathf.Max(1, members[p].Count / 200);
                    for (int k = 0; k < members[p].Count; k += step)
                    {
                        int i = members[p][k];
                        int j = NearestJoined(points[i], out float d2);
                        if (j >= 0) pairs.Add((d2, i, j));
                    }
                    pairs.Sort((x, y) => x.d.CompareTo(y.d));
                    for (int k = 0; k < pairs.Count && k < 40; k++)
                    {
                        var wa = origin + new Vector3(points[pairs[k].a].x, 0f, points[pairs[k].a].y);
                        var wb = origin + new Vector3(points[pairs[k].b].x, 0f, points[pairs[k].b].y);
                        if (!Walkability.Clear(wa, wb) || !Walkability.Clear(wb, wa)) continue;
                        Link(pairs[k].a, pairs[k].b);
                        joined[p] = true;
                        PiecesJoined++;
                        foreach (int i in members[p]) Hash(i);
                        any = true;
                        break;
                    }
                }
            }
        }

        /// <summary>Street links dropped because a building stands across them (the map's road runs under it).</summary>
        public int Blocked { get; private set; }
        /// <summary>For tests: how long finding those took (milliseconds).</summary>
        public long BlockedMs { get; private set; }

        static readonly RaycastHit[] hits = new RaycastHit[16];

        // A map can run a road under or through a building (a covered passage, a building drawn over a lane), and here the
        // building is solid: nobody walks that stretch (the simulation found Palo Alto's arrival street cut this way, and
        // a Toronto lane whose points stood inside a tower off King Street West). Such links go, and so do points inside
        // a building. Only the city's buildings count, not signs or masts.
        void DropBlocked()
        {
            for (int i = 0; i < points.Count; i++)
            {
                if (links[i].Count == 0) continue;
                var wi = origin + new Vector3(points[i].x, 0f, points[i].y);
                if (InsideBuilding(wi, out bool roofed))
                {
                    foreach (int j in links[i]) links[j].Remove(i);
                    Blocked += links[i].Count;
                    links[i].Clear();
                    continue;
                }
                foreach (int j in new List<int>(links[i]))
                {
                    if (j < i) continue; // each link once
                    // From a point under the open sky, one cast out meets any wall the link crosses; under a building
                    // (outside it, as far as the check can tell), the cast goes both ways to be sure.
                    if (!LinkBlocked(wi, origin + new Vector3(points[j].x, 0f, points[j].y), roofed)) continue;
                    links[i].Remove(j);
                    links[j].Remove(i);
                    Blocked++;
                }
            }
        }

        /// <summary>
        /// Whether a building stands across the street from a to b (ground points): its middle line, and the lines 2 and
        /// 4 m to either side (a corner over the pavement leaves room beside it), all run into one.
        /// </summary>
        public static bool LinkBlocked(Vector3 a, Vector3 b, bool bothWays = true)
        {
            a.y = b.y = a.y + 1.1f;
            var d = b - a;
            float len = d.magnitude;
            if (len < 0.05f || !HitsBuilding(a, b, bothWays)) return false;
            var side = new Vector3(d.z, 0f, -d.x) / len;
            foreach (float off in new[] { 2f, -2f, 4f, -4f })
            {
                var s = side * off;
                if (!InsideBuilding(a + s - Vector3.up * 1.1f) && !InsideBuilding(b + s - Vector3.up * 1.1f) && !HitsBuilding(a + s, b + s, true)) return false;
            }
            return true;
        }

        // A building's walls are a thin shell that a cast sees only from outside. From outside, a cast meets the first
        // wall it crosses; cast both ways, one of them meets it whichever end is in the building.
        static bool HitsBuilding(Vector3 a, Vector3 b, bool bothWays)
        {
            var d = b - a;
            float len = d.magnitude;
            if (len < 0.05f) return false;
            d /= len;
            int n = Physics.SphereCastNonAlloc(a, 0.35f, d, hits, len, 1, QueryTriggerInteraction.Ignore);
            for (int k = 0; k < n; k++) if (IsBuilding(hits[k].collider)) return true;
            if (!bothWays) return false;
            n = Physics.SphereCastNonAlloc(b, 0.35f, -d, hits, len, 1, QueryTriggerInteraction.Ignore);
            for (int k = 0; k < n; k++) if (IsBuilding(hits[k].collider)) return true;
            return false;
        }

        static readonly Collider[] overlaps = new Collider[8];

        static readonly Vector3[] around =
        {
            new Vector3(0f, 0f, 1f), new Vector3(0.7071f, 0f, 0.7071f), new Vector3(1f, 0f, 0f), new Vector3(0.7071f, 0f, -0.7071f),
            new Vector3(0f, 0f, -1f), new Vector3(-0.7071f, 0f, -0.7071f), new Vector3(-1f, 0f, 0f), new Vector3(-0.7071f, 0f, 0.7071f),
        };

        /// <summary>
        /// Whether a ground point stands inside a building (or against its wall). A building is a thin shell whose
        /// inside is empty, so a cast from in there meets no wall unless it sees walls from both sides: then the first
        /// wall in nearly every direction is seen from inside. (A roof overhead says nothing: Toronto has open streets
        /// under one, and the city's buildings are one collider per tile, which a ray meets only once.)
        /// </summary>
        public static bool InsideBuilding(Vector3 ground) => InsideBuilding(ground, out _);

        // Also says whether any building is overhead at all (most street points: none).
        static bool InsideBuilding(Vector3 ground, out bool roof)
        {
            roof = true;
            var body = ground + Vector3.up * 1.1f;
            // Against a wall (closer than the casts' own radius, which can't see a wall they start in).
            int n = Physics.OverlapSphereNonAlloc(body, 0.36f, overlaps, 1, QueryTriggerInteraction.Ignore);
            for (int k = 0; k < n; k++) if (IsBuilding(overlaps[k])) return true;
            // Quick out for open street: no building at all above him.
            n = Physics.RaycastNonAlloc(body + Vector3.up * 800f, Vector3.down, hits, 799f, 1, QueryTriggerInteraction.Ignore);
            roof = false;
            for (int k = 0; k < n && !roof; k++) roof = IsBuilding(hits[k].collider);
            if (!roof) return false;
            bool was = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            int inside = 0, outside = 0;
            foreach (var dir in around)
            {
                if (Physics.Raycast(body, dir, out var hit, 400f, 1, QueryTriggerInteraction.Ignore) && IsBuilding(hit.collider) && Vector3.Dot(hit.normal, dir) > 0f) inside++;
                else outside++;
                if (inside >= 6 || outside > 2) break;
            }
            Physics.queriesHitBackfaces = was;
            return inside >= 6;
        }

        static bool IsBuilding(Collider c) => c != null && c.name.StartsWith("Buildings");

        /// <summary>For tests: why the graph cuts a link from a to b (ground points), or doesn't.</summary>
        public static string Explain(Vector3 a, Vector3 b)
        {
            bool ia = InsideBuilding(a, out bool roofA), ib = InsideBuilding(b, out bool roofB);
            var a1 = new Vector3(a.x, a.y + 1.1f, a.z);
            var b1 = new Vector3(b.x, a.y + 1.1f, b.z);
            var sb = new System.Text.StringBuilder($"inside {ia}/{ib}, roof {roofA}/{roofB}, hits a>b {HitsBuilding(a1, b1, false)}, b>a {HitsBuilding(b1, a1, false)}");
            var d = b1 - a1;
            float len = d.magnitude;
            if (len > 0.05f)
            {
                var side = new Vector3(d.z, 0f, -d.x) / len;
                foreach (float off in new[] { 2f, -2f, 4f, -4f })
                {
                    var s = side * off;
                    sb.Append($"; {off:+0;-0} m: inside {InsideBuilding(a + s)}/{InsideBuilding(b + s)}, hits {HitsBuilding(a1 + s, b1 + s, true)}");
                }
            }
            sb.Append($"; cut from a {LinkBlocked(a, b, roofA)}, from b {LinkBlocked(b, a, roofB)}");
            return sb.ToString();
        }

        /// <summary>For tests: the street links with a node within <paramref name="reach"/> meters of a spot (world).</summary>
        public List<(Vector3 a, Vector3 b)> EdgesNear(Vector3 world, float reach)
        {
            var found = new List<(Vector3, Vector3)>();
            var p = new Vector2(world.x - origin.x, world.z - origin.z);
            int r = Mathf.CeilToInt(reach / Cell);
            int cx = Mathf.FloorToInt(p.x / Cell), cy = Mathf.FloorToInt(p.y / Cell);
            for (int x = cx - r; x <= cx + r; x++)
                for (int y = cy - r; y <= cy + r; y++)
                {
                    if (!grid.TryGetValue(Key(x, y), out var list)) continue;
                    foreach (var n in list)
                    {
                        if (new Vector2(n.Position.X - p.x, n.Position.Y - p.y).sqrMagnitude > reach * reach) continue;
                        foreach (var e in n.Outgoing) found.Add((World(n), World(e.End)));
                    }
                }
            return found;
        }

        /// <summary>For tests: the street nodes within <paramref name="reach"/> meters of a spot (world).</summary>
        public List<Vector3> NodesNear(Vector3 world, float reach)
        {
            var found = new List<Vector3>();
            var p = new Vector2(world.x - origin.x, world.z - origin.z);
            int r = Mathf.CeilToInt(reach / Cell);
            int cx = Mathf.FloorToInt(p.x / Cell), cy = Mathf.FloorToInt(p.y / Cell);
            for (int x = cx - r; x <= cx + r; x++)
                for (int y = cy - r; y <= cy + r; y++)
                {
                    if (!grid.TryGetValue(Key(x, y), out var list)) continue;
                    foreach (var n in list)
                        if (new Vector2(n.Position.X - p.x, n.Position.Y - p.y).sqrMagnitude <= reach * reach) found.Add(World(n));
                }
            return found;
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

        /// <summary>
        /// Every street spot within <paramref name="limit"/> meters along the streets from the one nearest
        /// <paramref name="from"/> (one Dijkstra over the graph): where it is, how far along the streets, and how many
        /// streets meet there (1 a dead end, 2 a street running on, 3 or more a crossing). Empty off the streets.
        /// </summary>
        public List<(Vector3 at, float meters, int ways)> Reach(Vector3 from, float limit)
        {
            var found = new List<(Vector3, float, int)>();
            var start = Nearest(from, 150f);
            if (start == null) return found;
            var best = new Dictionary<INode, float> { [start] = 0f };
            var open = new SortedSet<(float d, int seq)>(Comparer<(float d, int seq)>.Create((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.seq.CompareTo(b.seq)));
            var bySeq = new Dictionary<int, INode>();
            int seq = 0;
            open.Add((0f, seq));
            bySeq[seq++] = start;
            while (open.Count > 0)
            {
                var top = open.Min;
                open.Remove(top);
                var n = bySeq[top.seq];
                bySeq.Remove(top.seq);
                if (top.d > best[n]) continue; // a shorter way was found since
                found.Add((World(n), top.d, n.Outgoing.Count));
                foreach (var e in n.Outgoing)
                {
                    float d = top.d + e.Distance.Meters;
                    if (d > limit || (best.TryGetValue(e.End, out float known) && known <= d)) continue;
                    best[e.End] = d;
                    open.Add((d, seq));
                    bySeq[seq++] = e.End;
                }
            }
            return found;
        }

        /// <summary>
        /// A route like Route's, but from the nearest street node that <paramref name="startOk"/> accepts (one in plain
        /// sight of a spot off the street, say), to the nearest one <paramref name="endOk"/> accepts. The nearest of all
        /// can be behind the building he's standing by.
        /// </summary>
        public bool Route(Vector3 from, Vector3 to, List<Vector3> into, System.Func<Vector3, bool> startOk, System.Func<Vector3, bool> endOk)
        {
            into.Clear();
            var a = NearestWhere(from, 150f, startOk) ?? Nearest(from, 90f);
            var b = NearestWhere(to, 250f, endOk) ?? Nearest(to, 90f);
            if (a == null || b == null) return false;
            Searches++;
            var path = finder.FindPath(a, b, Pace);
            into.Add(World(a));
            foreach (var e in path.Edges) into.Add(World(e.End));
            return path.Type == PathType.Complete;
        }

        // The nearest street nodes within reach, nearest first, and the first that "ok" accepts (a few tries at most).
        Node NearestWhere(Vector3 world, float reach, System.Func<Vector3, bool> ok)
        {
            var p = new Vector2(world.x - origin.x, world.z - origin.z);
            int r = Mathf.CeilToInt(reach / Cell);
            int cx = Mathf.FloorToInt(p.x / Cell), cy = Mathf.FloorToInt(p.y / Cell);
            var near = new List<(float d, Node n)>();
            for (int x = cx - r; x <= cx + r; x++)
                for (int y = cy - r; y <= cy + r; y++)
                {
                    if (!grid.TryGetValue(Key(x, y), out var list)) continue;
                    foreach (var n in list)
                    {
                        float dx = n.Position.X - p.x, dy = n.Position.Y - p.y, d = dx * dx + dy * dy;
                        if (d <= reach * reach) near.Add((d, n));
                    }
                }
            near.Sort((a, b) => a.d.CompareTo(b.d));
            for (int i = 0; i < near.Count && i < 40; i++)
                if (ok(World(near[i].n))) return near[i].n;
            return null;
        }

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
