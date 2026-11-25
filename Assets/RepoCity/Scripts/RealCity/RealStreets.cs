using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// A real city's street names, from the OpenStreetMap tiles it was baked from: which street a spot is on (the HUD),
    /// where to write names on the map, and where two named streets cross. Street signs stand on those corners, the
    /// way real ones do: a pole with one blade per street, each blade running along its street so it reads from the
    /// cross street. The signs come from a small pool that follows the camera, so a city with thousands of corners
    /// only ever builds a couple of dozen.
    /// </summary>
    public class RealStreets : MonoBehaviour
    {
        public struct Corner { public Vector2 at, dirA, dirB; public int a, b; }
        public struct MapLabel { public Vector2 at, dir; public string name; public int rank; public float length; }
        struct Segment { public Vector2 p, q; public int street; }
        class Sign { public GameObject root; public Transform bladeA, bladeB; public TextMesh[] texts; public int corner = -1; }

        const float Cell = 40f;
        const int MaxSigns = 24;
        const float SignReach = 170f;

        public readonly List<RealStreetName> Streets = new List<RealStreetName>();
        public readonly List<Corner> Corners = new List<Corner>();
        public readonly List<MapLabel> MapLabels = new List<MapLabel>();
        public int SignsShown { get; private set; }
        /// <summary>The distinct street names in the city.</summary>
        public int NameCount { get; private set; }

        Vector3 origin;
        Material glow;
        readonly List<Segment> segments = new List<Segment>();
        readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
        readonly List<Sign> signs = new List<Sign>();
        readonly List<(float d, int corner)> nearby = new List<(float, int)>();
        float nextSigns;

        static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

        List<int> CellAt(int x, int y)
        {
            long k = Key(x, y);
            if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<int>();
            return list;
        }

        /// <summary>Indexes the streets (local meters around <paramref name="worldOrigin"/>) and finds their corners.</summary>
        public void Build(List<RealStreetName> streets, Vector3 worldOrigin, Material glowMaterial)
        {
            origin = worldOrigin;
            glow = glowMaterial;
            Streets.AddRange(streets);
            var names = new Dictionary<string, int>();
            foreach (var s in Streets) if (!names.ContainsKey(s.name)) names[s.name] = names.Count;
            NameCount = names.Count;

            for (int s = 0; s < Streets.Count; s++)
            {
                var pts = Streets[s].points;
                for (int i = 0; i + 1 < pts.Length; i++)
                {
                    int index = segments.Count;
                    segments.Add(new Segment { p = pts[i], q = pts[i + 1], street = s });
                    var min = Vector2.Min(pts[i], pts[i + 1]);
                    var max = Vector2.Max(pts[i], pts[i + 1]);
                    for (int cx = Mathf.FloorToInt(min.x / Cell); cx <= Mathf.FloorToInt(max.x / Cell); cx++)
                        for (int cy = Mathf.FloorToInt(min.y / Cell); cy <= Mathf.FloorToInt(max.y / Cell); cy++)
                            CellAt(cx, cy).Add(index);
                }
            }

            // Corners: two differently named streets crossing or meeting, one sign per pair of names within about 30 m
            // (a divided road would otherwise get two). Found by crossing segments, not shared points: the tiles simplify
            // straight streets, and a crossing's point can be gone from one of them.
            var seen = new HashSet<long>();
            foreach (var cell in grid.Values)
                for (int i = 0; i < cell.Count; i++)
                    for (int j = i + 1; j < cell.Count; j++)
                    {
                        var s1 = segments[cell[i]];
                        var s2 = segments[cell[j]];
                        var st1 = Streets[s1.street];
                        var st2 = Streets[s2.street];
                        if (st1.name == st2.name || !Cross(s1.p, s1.q, s2.p, s2.q, out var hit)) continue;
                        int n1 = names[st1.name], n2 = names[st2.name];
                        long key = Key(Mathf.Min(n1, n2) * 4096 + Mathf.RoundToInt(hit.x / 30f), Mathf.Max(n1, n2) * 4096 + Mathf.RoundToInt(hit.y / 30f));
                        if (!seen.Add(key)) continue;
                        bool firstIsBigger = st1.rank <= st2.rank;
                        var (a, b) = firstIsBigger ? (s1, s2) : (s2, s1);
                        Corners.Add(new Corner { at = hit, a = a.street, b = b.street, dirA = (a.q - a.p).normalized, dirB = (b.q - b.p).normalized });
                    }

            // Where the map writes names: halfway along each piece of street, and every 450 m along long ones.
            foreach (var s in Streets)
            {
                float length = 0f;
                for (int i = 0; i + 1 < s.points.Length; i++) length += (s.points[i + 1] - s.points[i]).magnitude;
                if (length < 50f) continue;
                int count = Mathf.Max(1, Mathf.FloorToInt(length / 450f));
                for (int k = 0; k < count; k++)
                {
                    float target = length * (k + 0.5f) / count, walked = 0f;
                    for (int i = 0; i + 1 < s.points.Length; i++)
                    {
                        float seg = (s.points[i + 1] - s.points[i]).magnitude;
                        if (walked + seg >= target && seg > 0.01f)
                        {
                            var dir = (s.points[i + 1] - s.points[i]) / seg;
                            MapLabels.Add(new MapLabel { at = s.points[i] + dir * (target - walked), dir = dir, name = s.name, rank = s.rank, length = length });
                            break;
                        }
                        walked += seg;
                    }
                }
            }
            MapLabels.Sort((x, y) => x.rank != y.rank ? x.rank.CompareTo(y.rank) : y.length.CompareTo(x.length));
        }

        // Segments p-q and r-s crossing, or one ending on the other (within about half a meter).
        static bool Cross(Vector2 p, Vector2 q, Vector2 r, Vector2 s, out Vector2 hit)
        {
            hit = default;
            var d1 = q - p;
            var d2 = s - r;
            float den = d1.x * d2.y - d1.y * d2.x;
            if (Mathf.Abs(den) < 1e-6f) return false; // parallel
            var w = r - p;
            float t = (w.x * d2.y - w.y * d2.x) / den;
            float u = (w.x * d1.y - w.y * d1.x) / den;
            float e1 = 0.6f / Mathf.Max(d1.magnitude, 0.01f), e2 = 0.6f / Mathf.Max(d2.magnitude, 0.01f);
            if (t < -e1 || t > 1f + e1 || u < -e2 || u > 1f + e2) return false;
            hit = p + d1 * t;
            return true;
        }

        /// <summary>The street a spot is on: the nearest named street within <paramref name="reach"/> meters, or null.</summary>
        public string NameAt(Vector3 world, float reach, out float distance)
        {
            distance = float.MaxValue;
            var p = new Vector2(world.x - origin.x, world.z - origin.z);
            int r = Mathf.CeilToInt(reach / Cell);
            int cx0 = Mathf.FloorToInt(p.x / Cell), cy0 = Mathf.FloorToInt(p.y / Cell);
            int best = -1;
            for (int cx = cx0 - r; cx <= cx0 + r; cx++)
                for (int cy = cy0 - r; cy <= cy0 + r; cy++)
                {
                    if (!grid.TryGetValue(Key(cx, cy), out var cell)) continue;
                    foreach (int i in cell)
                    {
                        var s = segments[i];
                        var pq = s.q - s.p;
                        float k = pq.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - s.p, pq) / pq.sqrMagnitude);
                        float d = (s.p + pq * k - p).magnitude;
                        if (d < distance) { distance = d; best = s.street; }
                    }
                }
            return best >= 0 && distance <= reach ? Streets[best].name : null;
        }

        /// <summary>
        /// The nearest point on a named street within <paramref name="reach"/> meters of a spot (world), the street's
        /// width and its name; false if there's none that close.
        /// </summary>
        public bool NearestStreet(Vector3 world, float reach, out Vector3 point, out float width, out string name)
        {
            point = default;
            width = 0f;
            name = null;
            var p = new Vector2(world.x - origin.x, world.z - origin.z);
            int r = Mathf.CeilToInt(reach / Cell);
            int cx0 = Mathf.FloorToInt(p.x / Cell), cy0 = Mathf.FloorToInt(p.y / Cell);
            float distance = float.MaxValue;
            Vector2 at = default;
            int best = -1;
            for (int cx = cx0 - r; cx <= cx0 + r; cx++)
                for (int cy = cy0 - r; cy <= cy0 + r; cy++)
                {
                    if (!grid.TryGetValue(Key(cx, cy), out var cell)) continue;
                    foreach (int i in cell)
                    {
                        var s = segments[i];
                        var pq = s.q - s.p;
                        float k = pq.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - s.p, pq) / pq.sqrMagnitude);
                        var on = s.p + pq * k;
                        float d = (on - p).magnitude;
                        if (d < distance) { distance = d; best = s.street; at = on; }
                    }
                }
            if (best < 0 || distance > reach) return false;
            point = origin + new Vector3(at.x, 0f, at.y);
            width = Streets[best].width;
            name = Streets[best].name;
            return true;
        }

        /// <summary>For screenshots and tests: the standing sign nearest a spot, and the middle of the crossing it names.</summary>
        public bool NearestSign(Vector3 world, out Vector3 sign, out Vector3 crossing)
        {
            sign = crossing = default;
            float best = float.MaxValue;
            foreach (var s in signs)
            {
                if (s.corner < 0) continue;
                float d = (s.root.transform.position - world).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                sign = s.root.transform.position;
                var c = Corners[s.corner].at;
                crossing = origin + new Vector3(c.x, 0f, c.y);
            }
            return best < float.MaxValue;
        }

        // ---------- street signs ----------

        void Update()
        {
            if (GameClock.UnscaledTime < nextSigns || Corners.Count == 0) return;
            nextSigns = GameClock.UnscaledTime + 0.25f;
            var cam = Camera.main;
            if (cam == null) return;
            var focus = new Vector2(cam.transform.position.x - origin.x, cam.transform.position.z - origin.z);

            nearby.Clear();
            for (int i = 0; i < Corners.Count; i++)
            {
                float d = (Corners[i].at - focus).sqrMagnitude;
                if (d < SignReach * SignReach) nearby.Add((d, i));
            }
            nearby.Sort((x, y) => x.d.CompareTo(y.d));
            if (nearby.Count > MaxSigns) nearby.RemoveRange(MaxSigns, nearby.Count - MaxSigns);

            // Keep the signs already standing on corners still in reach; move the rest to the new corners.
            var wanted = new HashSet<int>();
            foreach (var n in nearby) wanted.Add(n.corner);
            var free = new List<Sign>();
            foreach (var s in signs)
            {
                if (s.corner >= 0 && wanted.Contains(s.corner)) wanted.Remove(s.corner);
                else free.Add(s);
            }
            foreach (int corner in wanted)
            {
                Sign sign;
                if (free.Count > 0) { sign = free[free.Count - 1]; free.RemoveAt(free.Count - 1); }
                else { sign = NewSign(); signs.Add(sign); }
                Place(sign, corner);
            }
            foreach (var s in free) { s.corner = -1; s.root.SetActive(false); }
            int shown = 0;
            foreach (var s in signs) if (s.corner >= 0) shown++;
            SignsShown = shown;
        }

        void Place(Sign sign, int index)
        {
            var c = Corners[index];
            var a = Streets[c.a];
            var b = Streets[c.b];
            // Stand on the corner between the two streets, clear of both roads.
            var bisector = c.dirA + c.dirB;
            if (bisector.sqrMagnitude < 0.01f) bisector = new Vector2(-c.dirA.y, c.dirA.x);
            bisector.Normalize();
            float clear = (Mathf.Max(a.width, b.width) * 0.5f + 1.4f) / 0.7f;
            var at = c.at + bisector * clear;
            sign.root.transform.position = origin + new Vector3(at.x, 0f, at.y);
            sign.root.SetActive(true);
            sign.corner = index;
            Blade(sign.bladeA, sign.texts[0], sign.texts[1], RealCityBuilder.SignName(a.name), c.dirA);
            Blade(sign.bladeB, sign.texts[2], sign.texts[3], RealCityBuilder.SignName(b.name), c.dirB);
        }

        static void Blade(Transform blade, TextMesh front, TextMesh back, string text, Vector2 along)
        {
            var dir = new Vector3(along.x, 0f, along.y);
            blade.rotation = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up), Vector3.up); // its face looks across the street
            float width = GameFonts.Ems(text) * 0.36f + 0.5f;
            blade.GetChild(0).localScale = new Vector3(width, 0.54f, 0.05f); // child 0: the plate
            GameFonts.Set(front, text); // Repo City Han for a Chinese name
            GameFonts.Set(back, text);
        }

        // Every sign shares two meshes: the pole (with a lit cap) and a unit blade, stretched to fit its street's name.
        Sign NewSign()
        {
            if (poleMesh == null)
            {
                // The pole stops under the lower blade, as on real signs, so it never cuts through a name.
                var pole = new MeshKit();
                pole.Box(new Vector3(0f, 1.21f, 0f), new Vector3(0.1f, 2.42f, 0.1f), new Color(0.03f, 0.1f, 0.06f));
                pole.Box(new Vector3(0f, 2.44f, 0f), new Vector3(0.16f, 0.05f, 0.16f), new Color(0.15f, 0.9f, 0.35f));
                poleMesh = pole.ToMesh("Sign pole");
                var blade = new MeshKit();
                blade.Box(Vector3.zero, Vector3.one, new Color(0.012f, 0.1f, 0.045f));
                bladeMesh = blade.ToMesh("Sign blade");
            }
            var sign = new Sign { root = new GameObject("Street sign") };
            sign.root.transform.SetParent(transform, false);
            Part("Pole", sign.root.transform, poleMesh);
            sign.texts = new TextMesh[4];
            sign.bladeA = NewBlade(sign, 3.31f, 0);
            sign.bladeB = NewBlade(sign, 2.74f, 2);
            return sign;
        }

        Transform NewBlade(Sign sign, float height, int textIndex)
        {
            var blade = new GameObject("Blade").transform;
            blade.SetParent(sign.root.transform, false);
            blade.localPosition = new Vector3(0f, height, 0f);
            Part("Plate", blade, bladeMesh);
            var color = new Color(0.82f, 1f, 0.86f);
            sign.texts[textIndex] = InteriorBuilder.Label(blade, "", new Vector3(0f, 0f, -0.045f), Quaternion.identity, 0.36f, color, TextAnchor.MiddleCenter);
            sign.texts[textIndex + 1] = InteriorBuilder.Label(blade, "", new Vector3(0f, 0f, 0.045f), Quaternion.Euler(0f, 180f, 0f), 0.36f, color, TextAnchor.MiddleCenter);
            return blade;
        }

        void Part(string name, Transform parent, Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = glow;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        Mesh poleMesh, bladeMesh;
    }
}
