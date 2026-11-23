using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    /// <summary>
    /// Whether Repo Man can walk from a spot out into the city (the playtest found mission 1's uplink in a dead end), and
    /// the way on foot around whatever's between two spots: searches over a 2 m grid of standing room (nothing at body
    /// height: a capsule his size fits), each step checked for a wall across it. A door front in a closed courtyard, a
    /// gap between two buildings or a corner behind a wall fails. The real city has to be switched on (outdoors) for the
    /// checks to see its buildings.
    /// </summary>
    public static class Walkability
    {
        const float CellSize = 2f, Body = 0.45f;
        const int Buildings = 1 << 0; // Default: the buildings and the ground
        /// <summary>The biggest box (in 2 m cells) a way on foot is searched in, unless the caller allows more.</summary>
        public const int MaxCells = 60000;

        /// <summary>
        /// True if there's a road within <paramref name="reach"/> m and a walk of standing room takes him 100 m away from
        /// <paramref name="spot"/>: out into the city, not a closed pocket. Being near a road says nothing by itself:
        /// the map draws some roads through buildings (Toronto's free-roam arrival was a closed pocket 48 m across beside
        /// a stretch of King Street West drawn through the tower next to it).
        /// </summary>
        public static bool ToStreet(List<RealLine> roads, Vector3 origin, Vector3 spot, float reach = 150f)
        {
            if (!NearestRoad(roads, origin, spot, reach, out _)) return false;
            return Escapes(spot, OutOfPocket, out _, out _);
        }

        /// <summary>How far (straight line) he must be able to walk from a spot for it to be open to the city.</summary>
        public const float OutOfPocket = 100f;

        /// <summary>The nearest point on any road (world) within <paramref name="reach"/> meters.</summary>
        public static bool NearestRoad(List<RealLine> roads, Vector3 origin, Vector3 spot, float reach, out Vector3 at)
        {
            var p = new Vector2(spot.x - origin.x, spot.z - origin.z);
            float best = reach * reach;
            var found = Vector2.zero;
            bool any = false;
            if (roads != null)
                foreach (var road in roads)
                {
                    var pts = road.points;
                    for (int i = 0; i + 1 < pts.Length; i++)
                    {
                        Vector2 a = pts[i], b = pts[i + 1], ab = b - a;
                        float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                        var q = a + ab * t;
                        float d = (q - p).sqrMagnitude;
                        if (d < best) { best = d; found = q; any = true; }
                    }
                }
            at = origin + new Vector3(found.x, spot.y - origin.y, found.y);
            return any;
        }

        /// <summary>A path of standing room from a to b, searched inside their bounding box plus a margin.</summary>
        public static bool Connected(Vector3 a, Vector3 b, float margin) => Search(a, b, margin, null, MaxCells);

        /// <summary>
        /// The way on foot from a to b around whatever's between (cell centers, 2 m apart), or null if there's none.
        /// A box bigger than <paramref name="maxCells"/> isn't searched (an empty way: trust the streets).
        /// </summary>
        public static List<Vector3> Path(Vector3 a, Vector3 b, float margin, int maxCells = MaxCells)
        {
            var path = new List<Vector3>();
            return Search(a, b, margin, path, maxCells) ? path : null;
        }

        /// <summary>Nothing at body height on the straight line between a and b (he could walk it).</summary>
        public static bool Clear(Vector3 a, Vector3 b)
        {
            var d = b - a;
            d.y = 0f;
            float len = d.magnitude;
            if (len < 0.1f) return true;
            var from = a + Vector3.up * 1.1f;
            d /= len;
            if (Physics.SphereCast(from, Body, d, out _, len, Buildings, QueryTriggerInteraction.Ignore)) return false;
            // A sweep that starts touching a collider doesn't see it at all, and a city tile's buildings are one
            // collider: standing against a wall (he does, after bumping into one), a sweep from there misses every
            // building in that tile. So from there, a thinner sweep, or a ray if even that one touches.
            if (!Physics.CheckSphere(from, Body, Buildings, QueryTriggerInteraction.Ignore)) return true;
            return Physics.CheckSphere(from, 0.2f, Buildings, QueryTriggerInteraction.Ignore)
                ? !Physics.Raycast(from, d, len, Buildings, QueryTriggerInteraction.Ignore)
                : !Physics.SphereCast(from, 0.2f, d, out _, len, Buildings, QueryTriggerInteraction.Ignore);
        }

        // Clear between two cells' middles, which have room to stand (nothing within a body's width): a plain sweep
        // sees everything from there.
        static bool Sweep(Vector3 a, Vector3 b)
        {
            var d = b - a;
            d.y = 0f;
            float len = d.magnitude;
            return len < 0.1f || !Physics.SphereCast(a + Vector3.up * 1.1f, Body, d / len, out _, len, Buildings, QueryTriggerInteraction.Ignore);
        }

        // A* over the grid: the cells nearest the way to b first (steps of 1 or 1.4 cells, plus the straight distance
        // still to go), so a way across open ground looks at a narrow band of cells, not the whole box.
        static bool Search(Vector3 a, Vector3 b, float margin, List<Vector3> path, int maxCells)
        {
            float minX = Mathf.Min(a.x, b.x) - margin, minZ = Mathf.Min(a.z, b.z) - margin;
            int w = Mathf.CeilToInt((Mathf.Abs(a.x - b.x) + 2f * margin) / CellSize) + 1;
            int h = Mathf.CeilToInt((Mathf.Abs(a.z - b.z) + 2f * margin) / CellSize) + 1;
            if ((long)w * h > maxCells) return true; // too big a box to search this way: trust the streets
            var state = new sbyte[w * h]; // 0 not looked at, 1 room to stand, -1 blocked
            var done = new bool[w * h];
            var cost = new float[w * h];
            var parent = new int[w * h];
            for (int i = 0; i < cost.Length; i++) cost[i] = float.MaxValue;
            int CellX(float x) => Mathf.Clamp(Mathf.RoundToInt((x - minX) / CellSize), 0, w - 1);
            int CellZ(float z) => Mathf.Clamp(Mathf.RoundToInt((z - minZ) / CellSize), 0, h - 1);
            int gx = CellX(b.x), gz = CellZ(b.z);
            int ax = CellX(a.x), az = CellZ(a.z);
            float y = a.y;
            Vector3 Center(int x, int z) => new Vector3(minX + x * CellSize, y, minZ + z * CellSize);
            float ToGo(int x, int z) => Mathf.Sqrt((x - gx) * (x - gx) + (z - gz) * (z - gz));
            bool Open(int x, int z)
            {
                int i = x + z * w;
                if (state[i] == 0)
                {
                    var p = Center(x, z);
                    state[i] = (sbyte)(Physics.CheckCapsule(p + Vector3.up * (Body + 0.35f), p + Vector3.up * 1.7f, Body, Buildings, QueryTriggerInteraction.Ignore) ? -1 : 1);
                }
                return state[i] > 0;
            }
            // The cells still to look at, the lowest (cost so far + straight distance to go) first.
            var open = new List<(float f, int cell)>();
            void Push(float f, int cell)
            {
                open.Add((f, cell));
                for (int k = open.Count - 1; k > 0;)
                {
                    int up = (k - 1) / 2;
                    if (open[up].f <= open[k].f) break;
                    (open[up], open[k]) = (open[k], open[up]);
                    k = up;
                }
            }
            (float f, int cell) Pop()
            {
                var top = open[0];
                open[0] = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);
                for (int k = 0; ;)
                {
                    int l = 2 * k + 1, r = l + 1, small = k;
                    if (l < open.Count && open[l].f < open[small].f) small = l;
                    if (r < open.Count && open[r].f < open[small].f) small = r;
                    if (small == k) break;
                    (open[small], open[k]) = (open[k], open[small]);
                    k = small;
                }
                return top;
            }
            // From where he really stands: the cells around him he can step straight to (the nearest cell's middle can
            // be behind the wall he's standing against, inside the building).
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = ax + dx, z = az + dz;
                    if (x < 0 || z < 0 || x >= w || z >= h || !Open(x, z) || !Clear(a, Center(x, z))) continue;
                    int s = x + z * w;
                    cost[s] = 0f;
                    parent[s] = -1;
                    Push(ToGo(x, z), s);
                }
            if (open.Count == 0)
            {
                int s = ax + az * w;
                cost[s] = 0f;
                parent[s] = -1;
                Push(ToGo(ax, az), s);
            }
            while (open.Count > 0)
            {
                int c = Pop().cell;
                if (done[c]) continue; // reached since by a shorter way
                done[c] = true;
                int cx = c % w, cz = c / w;
                // There: close, with nothing between (a courtyard 4 m from the street behind a wall is not there).
                if (Mathf.Abs(cx - gx) <= 2 && Mathf.Abs(cz - gz) <= 2 && Sweep(Center(cx, cz), b))
                {
                    if (path != null)
                    {
                        for (int i = c; i >= 0; i = parent[i]) path.Add(Center(i % w, i / w));
                        path.Reverse();
                        // From where he really stands (not his cell's middle), if he can step straight to the next cell.
                        if (path.Count > 1 && Clear(a, path[1])) path[0] = a;
                        else path.Insert(0, a);
                        path.Add(b);
                        Straighten(path);
                    }
                    return true;
                }
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = cx + dx, nz = cz + dz;
                        if (nx < 0 || nz < 0 || nx >= w || nz >= h) continue;
                        int n = nx + nz * w;
                        if (done[n] || state[n] == -1) continue;
                        float step = dx != 0 && dz != 0 ? 1.4142f : 1f;
                        if (cost[c] + step >= cost[n]) continue;
                        // A diagonal step needs both sides open, so it never squeezes between two corners.
                        if (dx != 0 && dz != 0 && (!Open(cx + dx, cz) || !Open(cx, cz + dz))) continue;
                        // And nothing across the step itself: a building's wall is a thin shell, and one can stand
                        // between two cells with room to stand on either side (the walls' insides are empty, too).
                        if (!Open(nx, nz) || !Sweep(Center(cx, cz), Center(nx, nz))) continue;
                        cost[n] = cost[c] + step;
                        parent[n] = c;
                        Push(cost[n] + ToGo(nx, nz), n);
                    }
            }
            return false;
        }

        /// <summary>
        /// Whether he can walk at least <paramref name="away"/> meters (straight line) from a spot: a search over the grid
        /// that always tries the cell furthest out first, so in the open it's out in a few dozen steps, and closed in
        /// (a courtyard, a gap between towers) it runs out of room. <paramref name="farthest"/> is how far it got.
        /// </summary>
        public static bool Escapes(Vector3 a, float away, out float farthest, out int cells)
        {
            float margin = away + 6f;
            float minX = a.x - margin, minZ = a.z - margin;
            int w = Mathf.CeilToInt(2f * margin / CellSize) + 1, h = w;
            var state = new sbyte[w * h];
            Vector3 Center(int x, int z) => new Vector3(minX + x * CellSize, a.y, minZ + z * CellSize);
            float Out(int x, int z) { var c = Center(x, z); return new Vector2(c.x - a.x, c.z - a.z).magnitude; }
            bool Open(int x, int z)
            {
                int i = x + z * w;
                if (state[i] == 0)
                {
                    var p = Center(x, z);
                    state[i] = (sbyte)(Physics.CheckCapsule(p + Vector3.up * (Body + 0.35f), p + Vector3.up * 1.7f, Body, Buildings, QueryTriggerInteraction.Ignore) ? -1 : 1);
                }
                return state[i] > 0;
            }
            // Furthest out first: a max-heap on distance from the spot.
            var open = new List<(float d, int cell)>();
            void Push(float d, int cell)
            {
                open.Add((d, cell));
                for (int k = open.Count - 1; k > 0;)
                {
                    int up = (k - 1) / 2;
                    if (open[up].d >= open[k].d) break;
                    (open[up], open[k]) = (open[k], open[up]);
                    k = up;
                }
            }
            (float d, int cell) Pop()
            {
                var top = open[0];
                open[0] = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);
                for (int k = 0; ;)
                {
                    int l = 2 * k + 1, r = l + 1, big = k;
                    if (l < open.Count && open[l].d > open[big].d) big = l;
                    if (r < open.Count && open[r].d > open[big].d) big = r;
                    if (big == k) break;
                    (open[big], open[k]) = (open[k], open[big]);
                    k = big;
                }
                return top;
            }
            int sx = Mathf.RoundToInt((a.x - minX) / CellSize), sz = Mathf.RoundToInt((a.z - minZ) / CellSize);
            state[sx + sz * w] = 2;
            Push(0f, sx + sz * w);
            farthest = 0f;
            cells = 0;
            while (open.Count > 0)
            {
                var (d, c) = Pop();
                cells++;
                if (d > farthest) farthest = d;
                if (d >= away) return true;
                int cx = c % w, cz = c / w;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = cx + dx, nz = cz + dz;
                        if (nx < 0 || nz < 0 || nx >= w || nz >= h) continue;
                        int n = nx + nz * w;
                        if (state[n] == 2 || state[n] == -1) continue;
                        if (dx != 0 && dz != 0 && (!Open(cx + dx, cz) || !Open(cx, cz + dz))) continue;
                        if (Open(nx, nz) && Sweep(Center(cx, cz), Center(nx, nz)))
                        {
                            state[n] = 2;
                            Push(Out(nx, nz), n);
                        }
                    }
            }
            return false;
        }

        // The grid's zigzag pulled straight: from each point, on to the furthest of the next dozen he can walk to in a
        // straight line (fewer turns, as a player would take it).
        static void Straighten(List<Vector3> path)
        {
            if (path.Count < 3) return;
            var kept = new List<Vector3> { path[0] };
            int i = 0;
            while (i < path.Count - 1)
            {
                int j = Mathf.Min(path.Count - 1, i + 12);
                while (j > i + 1 && !Clear(path[i], path[j])) j--;
                kept.Add(path[j]);
                i = j;
            }
            path.Clear();
            path.AddRange(kept);
        }
    }
}
