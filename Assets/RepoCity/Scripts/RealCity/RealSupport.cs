using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// What holds a building part up (the Nov 26 playtest: two towers in Hangzhou ended 20 m up in the air). A part whose
    /// bottom is off the ground (OpenStreetMap's min_height: a tower on its podium, a bridge between two buildings) should
    /// stand on other parts that reach up to it. Where the map has nothing under it (the podium was mapped only as the
    /// building's outline, which the map hides once the building has parts), it floats. <see cref="Ground"/> fills those
    /// in: an outline that is the base its parts stand on is drawn again, and a part still standing on nothing reaches
    /// down to what's under it. Bridges and canopies stay up, and so does what's over a street (towers on short stilts
    /// aside) or in front of a repo tower's door.
    /// </summary>
    public static class RealSupport
    {
        /// <summary>A part off the ground with some of its footprint over nothing.</summary>
        public class Floating
        {
            public RealBuilding b;
            /// <summary>The share of its footprint with nothing under it up to its bottom (0 to 1).</summary>
            public float unsupported;
            /// <summary>The gap under it (metres, from its bottom down to <see cref="under"/>).</summary>
            public float gap;
            /// <summary>The top of what's under its bare points (the lowest; 0 the ground): where it reaches down to.</summary>
            public float under;
            /// <summary>A hidden outline (hide_3d: the whole building, drawn as its parts) round its middle, if any.</summary>
            public RealBuilding outline;
        }

        /// <summary>What <see cref="Ground"/> did, for the log and the tests.</summary>
        public class Report
        {
            /// <summary>Outlines drawn again as the base their parts stand on.</summary>
            public readonly List<RealBuilding> bases = new List<RealBuilding>();
            /// <summary>Parts that now reach down to what's under them.</summary>
            public readonly List<RealBuilding> grounded = new List<RealBuilding>();
            /// <summary>Parts left up: thinner than the space under them (a bridge, a canopy), over a street, in front of a
            /// repo tower's door, or mostly held up already.</summary>
            public int thin, overStreet, byDoor, held;
            /// <summary>Why each part left up was left, or filled in was (for the floating command).</summary>
            public readonly Dictionary<RealBuilding, string> kept = new Dictionary<RealBuilding, string>();
            public override string ToString() =>
                $"{bases.Count} outlines drawn as the base under their parts, {grounded.Count} parts reaching down to what's under them; " +
                $"left up: {thin} bridges or canopies, {overStreet} over a street, {byDoor} in front of a door, {held} mostly held up";
        }

        /// <summary>A part counts as floating with a quarter of its footprint or more over a gap of 2 m or more.</summary>
        public const float BareShare = 0.25f, MinGap = 2f;
        /// <summary>How near (metres) what's under a part must reach to its bottom to hold it up.</summary>
        public const float Tolerance = 1f;

        const float Cell = 40f;

        static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;
        static int C(float v) => Mathf.FloorToInt(v / Cell);

        static void Bounds(Vector2[] ring, out Vector2 min, out Vector2 max)
        {
            min = max = ring[0];
            foreach (var p in ring) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        }

        /// <summary>Whether a point is inside a building's outline and not in one of its courtyards.</summary>
        public static bool Contains(RealBuilding b, Vector2 p)
        {
            if (!InRing(b.rings[0], p)) return false;
            for (int r = 1; r < b.rings.Count; r++) if (InRing(b.rings[r], p)) return false;
            return true;
        }

        static bool InRing(Vector2[] ring, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                var a = ring[i]; var c = ring[j];
                if ((a.y > p.y) != (c.y > p.y) && p.x < (c.x - a.x) * (p.y - a.y) / (c.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        /// <summary>Points spread over a building's footprint (up to <paramref name="across"/> a side, inside it), or its middle.</summary>
        public static List<Vector2> Samples(RealBuilding b, int across = 7)
        {
            var list = new List<Vector2>();
            Bounds(b.rings[0], out var min, out var max);
            for (int i = 0; i < across; i++)
                for (int j = 0; j < across; j++)
                {
                    var p = new Vector2(Mathf.Lerp(min.x, max.x, (i + 0.5f) / across), Mathf.Lerp(min.y, max.y, (j + 0.5f) / across));
                    if (Contains(b, p)) list.Add(p);
                }
            if (list.Count == 0 && Contains(b, b.center)) list.Add(b.center);
            return list;
        }

        // The buildings by grid cell, for "what's under this point".
        static Dictionary<long, List<RealBuilding>> Grid(List<RealBuilding> buildings)
        {
            var cells = new Dictionary<long, List<RealBuilding>>();
            foreach (var b in buildings)
            {
                if (b.rings.Count == 0) continue;
                Bounds(b.rings[0], out var min, out var max);
                for (int x = C(min.x); x <= C(max.x); x++)
                    for (int y = C(min.y); y <= C(max.y); y++)
                    {
                        long k = Key(x, y);
                        if (!cells.TryGetValue(k, out var list)) cells[k] = list = new List<RealBuilding>();
                        list.Add(b);
                    }
            }
            return cells;
        }

        static void AddToGrid(Dictionary<long, List<RealBuilding>> cells, RealBuilding b)
        {
            Bounds(b.rings[0], out var min, out var max);
            for (int x = C(min.x); x <= C(max.x); x++)
                for (int y = C(min.y); y <= C(max.y); y++)
                {
                    long k = Key(x, y);
                    if (!cells.TryGetValue(k, out var list)) cells[k] = list = new List<RealBuilding>();
                    list.Add(b);
                }
        }

        // How a part stands: its bare points' share, and the lowest top under them (the biggest gap).
        static Floating Measure(RealBuilding b, Dictionary<long, List<RealBuilding>> cells, List<RealBuilding> outlines)
        {
            var samples = Samples(b);
            if (samples.Count == 0) return null;
            int bare = 0;
            float under = float.MaxValue;
            foreach (var p in samples)
            {
                bool held = false;
                float top = 0f; // what's under this point (its highest top below the part's bottom; 0 the ground)
                if (cells.TryGetValue(Key(C(p.x), C(p.y)), out var near))
                    foreach (var c in near)
                    {
                        if (c == b || c.bottom >= b.bottom - 0.05f || !Contains(c, p)) continue;
                        if (c.top >= b.bottom - Tolerance) { held = true; break; }
                        top = Mathf.Max(top, c.top);
                    }
                if (held) continue;
                bare++;
                under = Mathf.Min(under, top);
            }
            if (bare == 0) return null;
            RealBuilding outline = null;
            if (outlines != null)
                foreach (var o in outlines)
                    if (o.rings.Count > 0 && Contains(o, b.center) && (outline == null || o.area < outline.area)) outline = o;
            return new Floating { b = b, unsupported = bare / (float)samples.Count, gap = b.bottom - under, under = under, outline = outline };
        }

        /// <summary>
        /// The parts off the ground (bottom over <paramref name="minBottom"/> metres) with some of their footprint standing
        /// on nothing (nothing under it whose top reaches within <see cref="Tolerance"/> of its bottom). Landmarks built to
        /// their own shape are left out. <paramref name="outlines"/>: the hidden outlines, to say whose part it is.
        /// </summary>
        public static List<Floating> Find(List<RealBuilding> buildings, List<RealBuilding> outlines = null, float minBottom = 1f)
        {
            var cells = Grid(buildings);
            var found = new List<Floating>();
            foreach (var b in buildings)
            {
                if (b.bottom <= minBottom || b.shape != null || b.rings.Count == 0) continue;
                var f = Measure(b, cells, outlines);
                if (f != null) found.Add(f);
            }
            return found;
        }

        /// <summary>Floating: a quarter or more of it over a gap of 2 m or more.</summary>
        public static bool IsFloating(Floating f) => f != null && f.unsupported >= BareShare && f.gap >= MinGap;

        /// <summary>
        /// Fills in what holds up the parts that float (call once the towers and their doors are chosen, before the
        /// meshes). First, a hidden outline that reaches from the ground up to where its floating parts start, with nothing
        /// of its own drawn below that, is drawn again up to there: it's the base they stand on (added to
        /// <paramref name="buildings"/>). Then each part
        /// still floating reaches down to the lowest top under its bare points (usually the ground; its walls there a few
        /// centimetres in, <see cref="RealBuilding.filledFrom"/>), if it's at least as tall as that gap or its building's
        /// outline holds the space under it. A bridge or a canopy (thinner than the space under it, or long and narrow)
        /// stays up, and so does a building over a street (<paramref name="roads"/>) unless it's a tower three times taller
        /// than its gap, and anything in front of a repo tower's door (<paramref name="towers"/>).
        /// </summary>
        public static Report Ground(List<RealBuilding> buildings, List<RealBuilding> outlines, List<RealLine> roads, List<RealBuilding> towers)
        {
            var report = new Report();
            var cells = Grid(buildings);
            var streets = new StreetCells(roads);
            outlines = outlines ?? new List<RealBuilding>();

            // The parts off the ground that float, by the outline round them.
            var floating = Find(buildings, outlines).FindAll(IsFloating);

            // 1. Outlines that are the base their parts stand on: the building's outline reaches the ground and up to
            // where its lowest floating part starts, and nothing of it is drawn below that (the map has the building's
            // lower floors only as the outline, which it hides). Drawn again, from the ground up to that part.
            var level = new Dictionary<RealBuilding, float>(); // each such outline: where its lowest floating part starts
            foreach (var f in floating)
                if (f.outline != null) level[f.outline] = level.TryGetValue(f.outline, out var at) ? Mathf.Min(at, f.b.bottom) : f.b.bottom;
            var drawn = new HashSet<RealBuilding>();
            foreach (var pair in level)
            {
                var o = pair.Key;
                float top = Mathf.Min(pair.Value, o.top);
                if (o.bottom > Tolerance || o.top < pair.Value - Tolerance || top - o.bottom < MinGap) continue; // (it doesn't reach them)
                bool clash = false; // something of its own already drawn in the base's height: drawing it would fight
                Bounds(o.rings[0], out var min, out var max);
                for (int x = C(min.x); x <= C(max.x) && !clash; x++)
                    for (int y = C(min.y); y <= C(max.y) && !clash; y++)
                        if (cells.TryGetValue(Key(x, y), out var near))
                            foreach (var c in near)
                                if (c.bottom < top - Tolerance && Contains(o, c.center)) { clash = true; break; }
                if (clash) continue;
                if (streets.Crosses(o)) { report.overStreet++; report.kept[o] = "base over a street"; continue; }
                if (BlocksDoor(o, towers)) { report.byDoor++; report.kept[o] = "base by a door"; continue; }
                var base_ = new RealBuilding { bottom = o.bottom, top = top, area = o.area, center = o.center, tile = o.tile };
                base_.rings.AddRange(o.rings);
                base_.cut.AddRange(o.cut);
                drawn.Add(base_);
                buildings.Add(base_);
                AddToGrid(cells, base_);
                report.bases.Add(base_);
            }

            // 2. Parts still floating reach down to what's under them.
            foreach (var b in buildings)
            {
                if (b.bottom <= 1f || b.shape != null || b.repo >= 0 || b.rings.Count == 0 || drawn.Contains(b)) continue;
                var f = Measure(b, cells, outlines);
                if (f == null) continue;
                if (!IsFloating(f)) { if (f.gap >= MinGap) { report.held++; report.kept[b] = "mostly held"; } continue; }
                float height = b.top - b.bottom;
                // Its building's outline holds the space under it (the outline reaches from there up to it), and it's no
                // bridge (a long, narrow footprint): it's that building's, and the map left out what's under it.
                bool claimed = f.outline != null && f.outline.bottom <= f.under + Tolerance && f.outline.top >= b.bottom - Tolerance && !Elongated(b);
                if (height < f.gap && !claimed) { report.thin++; report.kept[b] = "thin"; continue; }
                // A street under it: a building over a street stays over it, unless it's a tower on short stilts (three
                // times taller than the gap: the map's driveway under a podium).
                if (height < 3f * f.gap && streets.Crosses(b)) { report.overStreet++; report.kept[b] = "over a street"; continue; }
                if (BlocksDoor(b, towers)) { report.byDoor++; report.kept[b] = "by a door"; continue; }
                b.filledFrom = b.bottom;
                b.bottom = f.under;
                report.grounded.Add(b);
                report.kept[b] = height >= 3f * f.gap ? "a tower" : height >= f.gap ? "tall" : "its outline's";
            }
            return report;
        }

        /// <summary>A long, narrow footprint (a bridge between buildings): its area against its outline's length squared
        /// (a square's is 1/16, a circle's 1/4π; a 6-to-1 strip's under 0.035).</summary>
        public static bool Elongated(RealBuilding b)
        {
            var ring = b.rings[0];
            float around = 0f;
            for (int i = 0; i < ring.Length; i++) around += (ring[(i + 1) % ring.Length] - ring[i]).magnitude;
            return around > 0f && b.area / (around * around) < 0.035f;
        }

        // Whether a building's walls would stand in front of a repo tower's door (within the open ground its door was
        // chosen for: straight out and 30 degrees to each side).
        static bool BlocksDoor(RealBuilding b, List<RealBuilding> towers)
        {
            if (towers == null) return false;
            foreach (var t in towers)
            {
                if (t.doorEdge < 0) continue;
                var ring = t.rings[0];
                var p = ring[t.doorEdge]; var q = ring[(t.doorEdge + 1) % ring.Length];
                var d = (q - p).normalized;
                var n = new Vector2(d.y, -d.x);
                var from = (p + q) * 0.5f + n * 0.1f;
                float reach = Mathf.Max(t.doorClear, 8f);
                if ((b.center - from).magnitude > reach + 300f) continue;
                foreach (var dir in new[] { n, Turn(n, 30f), Turn(n, -30f) })
                    if (Hit(from, dir, b) < reach) return true;
            }
            return false;
        }

        static Vector2 Turn(Vector2 v, float degrees)
        {
            float rad = degrees * Mathf.Deg2Rad, cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
        }

        // How far a ray runs before it meets one of the building's walls (infinity: never).
        static float Hit(Vector2 from, Vector2 dir, RealBuilding b)
        {
            float best = float.PositiveInfinity;
            for (int r = 0; r < b.rings.Count; r++)
            {
                var ring = b.rings[r];
                for (int i = 0; i < ring.Length; i++)
                {
                    var p = ring[i];
                    var e = ring[(i + 1) % ring.Length] - p;
                    float den = dir.x * e.y - dir.y * e.x;
                    if (Mathf.Abs(den) < 1e-6f) continue;
                    var w = p - from;
                    float t = (w.x * e.y - w.y * e.x) / den;
                    float s = (w.x * dir.y - w.y * dir.x) / den;
                    if (t > 0.02f && t < best && s >= 0f && s <= 1f) best = t;
                }
            }
            return best;
        }

        // The streets' segments by grid cell: whether one runs through a footprint (it passes under the building).
        class StreetCells
        {
            readonly Dictionary<long, List<(Vector2 p, Vector2 q)>> cells = new Dictionary<long, List<(Vector2, Vector2)>>();

            public StreetCells(List<RealLine> roads)
            {
                if (roads == null) return;
                foreach (var s in roads)
                    for (int i = 0; i + 1 < s.points.Length; i++)
                    {
                        var p = s.points[i]; var q = s.points[i + 1];
                        var min = Vector2.Min(p, q); var max = Vector2.Max(p, q);
                        for (int x = C(min.x); x <= C(max.x); x++)
                            for (int y = C(min.y); y <= C(max.y); y++)
                            {
                                long k = Key(x, y);
                                if (!cells.TryGetValue(k, out var list)) cells[k] = list = new List<(Vector2, Vector2)>();
                                list.Add((p, q));
                            }
                    }
            }

            public bool Crosses(RealBuilding b)
            {
                Bounds(b.rings[0], out var min, out var max);
                for (int x = C(min.x); x <= C(max.x); x++)
                    for (int y = C(min.y); y <= C(max.y); y++)
                        if (cells.TryGetValue(Key(x, y), out var list))
                            foreach (var (p, q) in list)
                            {
                                if (Contains(b, p) || Contains(b, q) || Contains(b, (p + q) * 0.5f)) return true;
                                foreach (var ring in b.rings)
                                    for (int i = 0; i < ring.Length; i++)
                                        if (Intersects(p, q, ring[i], ring[(i + 1) % ring.Length])) return true;
                            }
                return false;
            }

            static bool Intersects(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
            {
                float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;
                float d1 = Cross(d - c, a - c), d2 = Cross(d - c, b - c), d3 = Cross(b - a, c - a), d4 = Cross(b - a, d - a);
                return ((d1 > 0f) != (d2 > 0f)) && ((d3 > 0f) != (d4 > 0f));
            }
        }
    }
}
