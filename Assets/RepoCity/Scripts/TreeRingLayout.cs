using System;
using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    [Serializable]
    public class LayoutSettings
    {
        [Header("Time rings")]
        public int firstYear = 2008;
        public int lastYear = 2026;

        [Header("Streets (meters)")]
        public float plazaRadius = 70f;
        public float ringRoadWidth = 14f;
        public float avenueWidth = 14f;

        [Header("Lots and buildings (meters)")]
        public float lotWidth = 24f;      // along the street
        public float lotDepth = 24f;      // away from the street
        public float minFootprint = 12f;
        public float maxFootprint = 19f;
        public float minHeight = 12f;
        public float heightPerDecade = 22f; // extra height for every 10x stars above 100

        [Header("Wedges")]
        public float startAngleDegrees = 90f;
        public float minWedgeDegrees = 14f;
        [Tooltip("How far apart lots may spread along a row, in lot widths, when a cell has room to spare.")]
        public float maxSpread = 3f;
    }

    public class Wedge
    {
        public string key;
        public string name;
        public Color color;
        public float startRad;
        public float endRad;
        public int count;
    }

    public class Ring
    {
        public int year;
        public float roadInner;
        public float roadOuter;
        public float bandInner;
        public float bandOuter;
        public int rows;
        public float RoadCenter => (roadInner + roadOuter) * 0.5f;
    }

    public struct Lot
    {
        public int repoIndex;
        public int ring;
        public int wedge;
        public Vector3 position;
        public float yawDegrees;
        public float footprint;
        public float height;
    }

    /// <summary>Intersections and street segments, for GPS routing and the map.</summary>
    public class RoadGraph
    {
        public enum Kind { Ring, Avenue, Plaza }

        public struct Edge
        {
            public int a;
            public int b;
            public float length;
            public Kind kind;
            public float radius;   // ring edges: radius of the arc
        }

        public readonly List<Vector3> nodes = new List<Vector3>();
        public readonly List<Edge> edges = new List<Edge>();

        public int AddNode(Vector3 p) { nodes.Add(p); return nodes.Count - 1; }

        public void AddEdge(int a, int b, float length, Kind kind, float radius = 0f) =>
            edges.Add(new Edge { a = a, b = b, length = length, kind = kind, radius = radius });
    }

    public class CityLayout
    {
        public readonly List<Wedge> wedges = new List<Wedge>();
        public readonly List<Ring> rings = new List<Ring>();
        public readonly List<Lot> lots = new List<Lot>();
        public readonly RoadGraph roads = new RoadGraph();
        public float plazaRadius;
        public float outerRoadInner;
        public float outerRadius;
        public int unplaced;

        /// <summary>Ring roads from the center out: one at the inner edge of each year, plus the outer road.</summary>
        public IEnumerable<(float inner, float outer)> RingRoads()
        {
            foreach (var r in rings) yield return (r.roadInner, r.roadOuter);
            yield return (outerRoadInner, outerRadius);
        }
    }

    /// <summary>
    /// The tree-ring city: one ring per creation year (oldest at the center) and one wedge per
    /// language group. Every wedge touches the center, so "oldest in the middle" and
    /// "one district per language" both hold.
    /// </summary>
    public static class TreeRingLayout
    {
        public static CityLayout Compute(CityFile city, LayoutSettings s)
        {
            var layout = new CityLayout { plazaRadius = s.plazaRadius };
            var repos = city.repos;

            // ---- wedges: one per group, angle proportional to its building count ----
            var groupIndex = new Dictionary<string, int>();
            var groups = new List<GroupInfo>(city.groups);
            if (groups.Count == 0) groups.Add(new GroupInfo { key = "other", name = "Everything else", color = "#8b949e" });
            for (int g = 0; g < groups.Count; g++) groupIndex[groups[g].key ?? ""] = g;
            int fallback = groupIndex.TryGetValue("other", out var other) ? other : groups.Count - 1;

            var repoWedge = new int[repos.Length];
            var counts = new int[groups.Count];
            for (int i = 0; i < repos.Length; i++)
            {
                int g = groupIndex.TryGetValue(repos[i].group ?? "", out var gi) ? gi : fallback;
                repoWedge[i] = g;
                counts[g]++;
            }

            var angles = WedgeAngles(counts, s.minWedgeDegrees * Mathf.Deg2Rad);
            float a = s.startAngleDegrees * Mathf.Deg2Rad;
            for (int g = 0; g < groups.Count; g++)
            {
                layout.wedges.Add(new Wedge
                {
                    key = groups[g].key,
                    name = groups[g].name,
                    color = groups[g].ParsedColor,
                    startRad = a,
                    endRad = a + angles[g],
                    count = counts[g],
                });
                a += angles[g];
            }

            // ---- cells: (year, wedge) -> repos, oldest first ----
            int years = Mathf.Max(1, s.lastYear - s.firstYear + 1);
            int wedgesCount = groups.Count;
            var cells = new List<int>[years, wedgesCount];
            for (int y = 0; y < years; y++)
                for (int g = 0; g < wedgesCount; g++)
                    cells[y, g] = new List<int>();
            for (int i = 0; i < repos.Length; i++)
            {
                int y = Mathf.Clamp(repos[i].CreatedYear - s.firstYear, 0, years - 1);
                cells[y, repoWedge[i]].Add(i);
            }
            for (int y = 0; y < years; y++)
                for (int g = 0; g < wedgesCount; g++)
                    cells[y, g].Sort((p, q) =>
                    {
                        int byDate = string.CompareOrdinal(repos[p].created, repos[q].created);
                        return byDate != 0 ? byDate : repos[q].stars.CompareTo(repos[p].stars);
                    });

            // ---- rings: each year's band is deep enough for its busiest wedge ----
            float r = s.plazaRadius;
            for (int y = 0; y < years; y++)
            {
                var ring = new Ring { year = s.firstYear + y, roadInner = r, roadOuter = r + s.ringRoadWidth };
                r = ring.roadOuter;
                ring.bandInner = r;
                int rowsNeeded = 0;
                for (int g = 0; g < wedgesCount; g++)
                {
                    int n = cells[y, g].Count;
                    if (n == 0) continue;
                    int rows = 0, capacity = 0;
                    while (capacity < n && rows < 64)
                    {
                        capacity += RowCapacity(layout.wedges[g], r + (rows + 0.5f) * s.lotDepth, s);
                        rows++;
                    }
                    rowsNeeded = Mathf.Max(rowsNeeded, rows);
                }
                ring.rows = rowsNeeded;
                ring.bandOuter = r + rowsNeeded * s.lotDepth;
                r = ring.bandOuter;
                layout.rings.Add(ring);
            }
            layout.outerRoadInner = r;
            layout.outerRadius = r + s.ringRoadWidth;

            // ---- lots: spread each cell over just enough rows, and each row across its wedge ----
            for (int y = 0; y < years; y++)
            {
                var ring = layout.rings[y];
                for (int g = 0; g < wedgesCount; g++)
                {
                    var list = cells[y, g];
                    var w = layout.wedges[g];
                    int rowsUsed = 0, room = 0;
                    while (room < list.Count && rowsUsed < ring.rows)
                    {
                        room += RowCapacity(w, ring.bandInner + (rowsUsed + 0.5f) * s.lotDepth, s);
                        rowsUsed++;
                    }

                    int k = 0;
                    for (int row = 0; row < rowsUsed && k < list.Count; row++)
                    {
                        float rc = ring.bandInner + (row + 0.5f) * s.lotDepth;
                        float halfAvenue = s.avenueWidth * 0.5f / rc;
                        float a0 = w.startRad + halfAvenue;
                        float a1 = w.endRad - halfAvenue;
                        int capacity = RowCapacity(w, rc, s);
                        if (capacity <= 0) continue;
                        int want = Mathf.CeilToInt((list.Count - k) / (float)(rowsUsed - row));
                        int take = Mathf.Min(capacity, want);
                        float spacing = Mathf.Clamp((a1 - a0) * rc / take, s.lotWidth, s.lotWidth * s.maxSpread) / rc;
                        float first = a0 + ((a1 - a0) - take * spacing) * 0.5f + spacing * 0.5f;
                        for (int j = 0; j < take; j++, k++)
                        {
                            float angle = first + j * spacing;
                            var repo = repos[list[k]];
                            var pos = new Vector3(Mathf.Cos(angle) * rc, 0f, Mathf.Sin(angle) * rc);
                            layout.lots.Add(new Lot
                            {
                                repoIndex = list[k],
                                ring = y,
                                wedge = g,
                                position = pos,
                                yawDegrees = Mathf.Atan2(-pos.x, -pos.z) * Mathf.Rad2Deg, // front faces the center
                                footprint = Footprint(repo, s),
                                height = Height(repo, s),
                            });
                        }
                    }
                    layout.unplaced += list.Count - k;
                }
            }

            BuildRoadGraph(layout);
            return layout;
        }

        public static float Height(RepoInfo repo, LayoutSettings s) =>
            s.minHeight + s.heightPerDecade * Mathf.Max(0f, Mathf.Log10(Mathf.Max(1, repo.stars)) - 2f);

        public static float Footprint(RepoInfo repo, LayoutSettings s)
        {
            float t = Mathf.Clamp01(Mathf.Log10(repo.forks + 1f) / 5f);
            float max = Mathf.Min(s.maxFootprint, Mathf.Min(s.lotWidth, s.lotDepth) - 4f);
            return Mathf.Lerp(s.minFootprint, max, t);
        }

        static int RowCapacity(Wedge w, float radius, LayoutSettings s)
        {
            float usable = (w.endRad - w.startRad) - s.avenueWidth / Mathf.Max(radius, 1f);
            return Mathf.Max(0, Mathf.FloorToInt(usable * radius / s.lotWidth));
        }

        static float[] WedgeAngles(int[] counts, float minRad)
        {
            int n = counts.Length;
            var angles = new float[n];
            int total = 0, active = 0;
            foreach (var c in counts) { total += c; if (c > 0) active++; }
            if (total == 0) { for (int i = 0; i < n; i++) angles[i] = Mathf.PI * 2f / n; return angles; }

            minRad = Mathf.Min(minRad, Mathf.PI * 2f / Mathf.Max(1, active));
            float fixedSum = 0f, freeCount = 0f;
            for (int i = 0; i < n; i++)
            {
                if (counts[i] == 0) continue;
                float share = Mathf.PI * 2f * counts[i] / total;
                if (share < minRad) { angles[i] = minRad; fixedSum += minRad; }
                else freeCount += counts[i];
            }
            float rest = Mathf.PI * 2f - fixedSum;
            for (int i = 0; i < n; i++)
                if (counts[i] > 0 && angles[i] == 0f)
                    angles[i] = rest * counts[i] / freeCount;
            return angles;
        }

        // Nodes where ring roads meet avenues; edges along both, plus spokes into the plaza.
        static void BuildRoadGraph(CityLayout layout)
        {
            var g = layout.roads;
            var radii = new List<float>();
            foreach (var road in layout.RingRoads()) radii.Add((road.inner + road.outer) * 0.5f);
            int spokes = layout.wedges.Count;
            var ids = new int[radii.Count, spokes];

            for (int k = 0; k < radii.Count; k++)
                for (int b = 0; b < spokes; b++)
                {
                    float angle = layout.wedges[b].startRad;
                    ids[k, b] = g.AddNode(new Vector3(Mathf.Cos(angle) * radii[k], 0f, Mathf.Sin(angle) * radii[k]));
                }

            for (int k = 0; k < radii.Count; k++)
                for (int b = 0; b < spokes; b++)
                {
                    int next = (b + 1) % spokes;
                    float span = layout.wedges[b].endRad - layout.wedges[b].startRad;
                    g.AddEdge(ids[k, b], ids[k, next], radii[k] * span, RoadGraph.Kind.Ring, radii[k]);
                    if (k + 1 < radii.Count)
                        g.AddEdge(ids[k, b], ids[k + 1, b], radii[k + 1] - radii[k], RoadGraph.Kind.Avenue);
                }

            int center = g.AddNode(Vector3.zero);
            for (int b = 0; b < spokes; b++)
                g.AddEdge(center, ids[0, b], radii[0], RoadGraph.Kind.Plaza);
        }
    }
}
