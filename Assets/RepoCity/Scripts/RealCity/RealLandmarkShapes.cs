using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// The first five landmarks of the Nov 26 evening playtest (item 2: "every city needs its actual landmark made, not just
    /// a sign"), built to their real shape: the CN Tower, Hoover Tower, Coit Tower, the Brooklyn Bridge and the Hangzhou
    /// Grand Theatre. The map draws each as its 3D parts (OpenStreetMap's model of it), boxes in the city's window facade
    /// that read as office towers; RealCity hides those parts and puts these in their place, sized from the parts (measured
    /// where each city's built) and checked against the published figures noted at each. Local metres around the landmark's
    /// middle at the street (x east, z north, y up). Part 0 wears the code skin; the others glow (lit windows and arches, the
    /// deck's lights, a warning light).
    /// </summary>
    public static partial class RealLandmarkShapes
    {
        static Color Stone => RealShapes.StoneUpper;
        static Color Lit => RealShapes.WindowLit;
        static Color Warm => new Color(1f, 0.72f, 0.3f).linear * 1.8f;
        static readonly Color Red = new Color(1f, 0.25f, 0.2f) * 2.2f;

        static Vector3 P(Vector2 flat, float y) => new Vector3(flat.x, y, flat.y);

        // A ring of faces round the axis, its first corner at angle <offset> (radians from +x), from radius r0 at y0 to r1 at y1.
        static void Ring(RealShapes.Builder m, int part, Color c, int sides, float offset, float y0, float r0, float y1, float r1)
        {
            for (int i = 0; i < sides; i++)
            {
                float a = offset + i * Mathf.PI * 2f / sides, b = offset + (i + 1) * Mathf.PI * 2f / sides;
                Vector3 At(float ang, float y, float rr) => new Vector3(Mathf.Cos(ang) * rr, y, Mathf.Sin(ang) * rr);
                if (r1 < 0.001f) m.Face(part, c, At(a, y0, r0), At(b, y0, r0), At(a, y1, 0f));
                else m.Face(part, c, At(a, y0, r0), At(b, y0, r0), At(b, y1, r1), At(a, y1, r1));
            }
        }

        static void Lid(RealShapes.Builder m, int part, Color c, int sides, float offset, float y, float r, bool up)
        {
            var pts = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = offset + i * Mathf.PI * 2f / sides;
                pts[i] = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
            }
            m.FaceToward(part, c, up ? Vector3.up : Vector3.down, pts);
        }

        // A box (any turn about the up axis): its middle at the foot <at>, half sizes along <u> and <v>, from y0 to y1.
        static void Block(RealShapes.Builder m, int part, Color c, Vector2 at, Vector2 u, Vector2 v, float hu, float hv, float y0, float y1, bool lid = true)
        {
            Vector2 C(float su, float sv) => at + u * (hu * su) + v * (hv * sv);
            var corners = new[] { C(1, 1), C(-1, 1), C(-1, -1), C(1, -1) };
            for (int i = 0; i < 4; i++)
            {
                var a = corners[i];
                var b = corners[(i + 1) % 4];
                var mid = (a + b) * 0.5f - at;
                m.FaceToward(part, c, P(mid.normalized, 0f), P(a, y0), P(b, y0), P(b, y1), P(a, y1));
            }
            if (lid) m.FaceToward(part, c, Vector3.up, P(corners[0], y1), P(corners[1], y1), P(corners[2], y1), P(corners[3], y1));
        }

        /// <summary>A solid's mesh for a convex collider: the eight corners of a box (any turn about the up axis).</summary>
        public static Mesh SolidBox(string name, Vector2 at, Vector2 u, Vector2 v, float hu, float hv, float y0, float y1)
        {
            var pts = new List<Vector3>();
            foreach (float y in new[] { y0, y1 })
                foreach (var (su, sv) in new[] { (1f, 1f), (-1f, 1f), (-1f, -1f), (1f, -1f) })
                    pts.Add(P(at + u * (hu * su) + v * (hv * sv), y));
            var mesh = new Mesh { name = name };
            mesh.SetVertices(pts);
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6, 0, 4, 5, 0, 5, 1, 1, 5, 6, 1, 6, 2, 2, 6, 7, 2, 7, 3, 3, 7, 4, 3, 4, 0 }, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------- the CN Tower ----------

        // 553.3 m to the antenna's tip; the SkyPod at 447 m; the LookOut level at 346 m (Skyscraper Center, CTBUH; CN Tower).
        // The map's model of it (OpenStreetMap, Toronto's tiles): a 20 m core to 440 m; three legs 9 m thick, reaching about
        // 28 m out at the street and meeting the core at the pod's floor (330 m); the main pod from 330 to 370 m, 47 m across
        // at its widest; the shaft above it, 14 m across, to 495 m; the SkyPod from 440 to 457 m, 23 m across; the antenna in
        // steps (11, 7 and 4 m across) to the tip.
        public const float CNTop = 553.3f, CNPodBottom = 330f, CNPodTop = 370f, CNPodWidest = 23.6f, CNSkyPod = 447f, CNLookOut = 346f;

        /// <summary>The CN Tower around its core's middle at the street, its three legs out the given (flat) ways: part 0 the
        /// concrete (the code skin), part 1 the pods' windows, part 2 the legs' lit elevator strips and the antenna's light.</summary>
        public static Mesh CNTower(Vector2[] legs)
        {
            var m = new RealShapes.Builder(3);
            // The core, hexagonal, a little narrower going up; the shaft from the pod to the antenna.
            Ring(m, 0, Stone, 6, 0f, 0f, 10.5f, CNPodBottom, 8.6f);
            Ring(m, 0, Stone, 6, 0f, CNPodBottom, 8.6f, 440f, 7.4f);
            Ring(m, 0, Stone, 12, 0f, 440f, 7.2f, 495f, 6.4f);
            // The legs: wings from the core, from 28 m out at the street to the core at the pod's floor.
            foreach (var d0 in legs)
            {
                var d = d0.normalized;
                var s = new Vector2(-d.y, d.x) * 4.5f;
                Vector2 inner = d * 6f, out0 = d * 28f, out1 = d * 9.5f;
                m.FaceToward(0, Stone, P(s, 0f), P(inner + s, 0f), P(out0 + s, 0f), P(out1 + s, CNPodBottom), P(inner + s, CNPodBottom));
                m.FaceToward(0, Stone, P(-s, 0f), P(inner - s, 0f), P(out0 - s, 0f), P(out1 - s, CNPodBottom), P(inner - s, CNPodBottom));
                var outward = new Vector3(d.x, 0.05f, d.y);
                m.FaceToward(0, Stone, outward, P(out0 - s, 0f), P(out0 + s, 0f), P(out1 + s, CNPodBottom), P(out1 - s, CNPodBottom));
                // its lit strip up the outer face (the glass elevators), a hair out from it
                var o = d * 0.12f;
                m.FaceToward(2, Lit * 0.9f, outward, P(out0 + o - s * 0.18f, 1f), P(out0 + o + s * 0.18f, 1f), P(out1 + o + s * 0.18f, CNPodBottom - 2f), P(out1 + o - s * 0.18f, CNPodBottom - 2f));
            }
            // The main pod: round, drawn in below and above its waist, its glass the LookOut's and the restaurant's.
            float[,] pod = { { 330f, 14f }, { 332.5f, 20.5f }, { 338f, 22.8f }, { 342f, CNPodWidest }, { 356f, CNPodWidest }, { 360f, 21.6f }, { 365f, 18.6f }, { CNPodTop, 12.6f } };
            Lid(m, 0, Stone, 32, 0f, pod[0, 0], pod[0, 1], false);
            for (int k = 0; k + 1 < pod.GetLength(0); k++) Ring(m, 0, Stone, 32, 0f, pod[k, 0], pod[k, 1], pod[k + 1, 0], pod[k + 1, 1]);
            Lid(m, 0, Stone, 32, 0f, CNPodTop, 12.6f, true);
            Ring(m, 1, Lit, 32, 0f, 343f, CNPodWidest + 0.06f, 348.5f, CNPodWidest + 0.06f);
            Ring(m, 1, Lit * 0.75f, 32, 0f, 351f, CNPodWidest + 0.06f, 354f, CNPodWidest + 0.06f);
            // The SkyPod.
            float[,] sky = { { 440f, 8f }, { 443f, 11.5f }, { 454f, 11.5f }, { 457f, 7.4f } };
            Lid(m, 0, Stone, 24, 0f, 440f, 8f, false);
            for (int k = 0; k + 1 < sky.GetLength(0); k++) Ring(m, 0, Stone, 24, 0f, sky[k, 0], sky[k, 1], sky[k + 1, 0], sky[k + 1, 1]);
            Lid(m, 0, Stone, 24, 0f, 457f, 7.4f, true);
            Ring(m, 1, Lit, 24, 0f, CNSkyPod - 1.2f, 11.56f, CNSkyPod + 1.6f, 11.56f);
            // The antenna, in steps to its tip, its light at the top.
            Ring(m, 0, Stone, 12, 0f, 495f, 5.5f, 510f, 4.4f);
            Ring(m, 0, Stone, 12, 0f, 510f, 3.6f, 530f, 2.4f);
            Ring(m, 0, Stone, 8, 0f, 530f, 2f, CNTop - 1.2f, 0.35f);
            Ring(m, 2, Red, 8, 0f, CNTop - 1.2f, 0.45f, CNTop, 0.05f);
            return m.ToMesh("CN Tower");
        }

        // ---------- Hoover Tower ----------

        // Hoover Tower: 87 m (285 ft) to the top of its lantern, its observation deck 76 m (250 ft) up, in the belfry with the
        // carillon (Hoover Institution; Stanford; Arthur Brown Jr., 1941, after the cathedral tower at Salamanca). The map's
        // model: an 18.6 m square shaft to 65 m; the belfry, octagonal, 14 m across, to 75 m; a round drum 12.9 m across to
        // 82 m; the lantern to 87 m.
        public const float HooverTop = 87f, HooverShaft = 18.6f, HooverBelfry = 14f;

        /// <summary>Hoover Tower around its shaft's middle, its faces along <paramref name="u"/> (flat): part 0 the stone,
        /// part 1 its window slits and the belfry's lit arches, part 2 the lantern's light.</summary>
        public static Mesh HooverTower(Vector2 u)
        {
            var m = new RealShapes.Builder(3);
            u = u.normalized;
            var v = new Vector2(-u.y, u.x);
            float h = HooverShaft * 0.5f;
            Block(m, 0, Stone, Vector2.zero, u, v, h, h, 0f, 63f, false);
            Block(m, 0, Stone, Vector2.zero, u, v, h + 0.5f, h + 0.5f, 63f, 65f); // (its cornice)
            // Window slits up each face: three tall ones.
            foreach (var (n, t) in new[] { (u, v), (-u, -v), (v, -u), (-v, u) })
                for (int k = -1; k <= 1; k++)
                {
                    var c = n * (h + 0.05f) + t * (k * 4.2f);
                    m.FaceToward(1, Lit * 0.35f, P(n, 0f), P(c - t * 0.55f, 14f), P(c + t * 0.55f, 14f), P(c + t * 0.55f, 58f), P(c - t * 0.55f, 58f));
                }
            // The belfry: octagonal, a lit pointed arch on each face.
            float offset = Mathf.Atan2(u.y, u.x) + Mathf.PI / 8f;
            float r = HooverBelfry * 0.5f / Mathf.Cos(Mathf.PI / 8f);
            Ring(m, 0, Stone, 8, offset, 65f, r, 75f, r);
            Lid(m, 0, Stone, 8, offset, 75f, r, true);
            for (int i = 0; i < 8; i++)
            {
                float a = offset + (i + 0.5f) * Mathf.PI / 4f;
                var n = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var t = new Vector2(-n.y, n.x);
                var c = n * (HooverBelfry * 0.5f + 0.06f);
                Arch(m, 1, Warm, P(n, 0f), c, t, 1.5f, 66.5f, 72f);
            }
            // The drum, the dome and the lantern.
            Ring(m, 0, Stone, 24, 0f, 75f, 6.45f, 81f, 6.45f);
            Ring(m, 0, Stone, 24, 0f, 81f, 6.45f, 83f, 5.6f);
            Ring(m, 0, Stone, 24, 0f, 83f, 5.6f, 84.5f, 3.6f);
            Ring(m, 0, Stone, 24, 0f, 84.5f, 3.6f, 85.2f, 2.1f);
            Ring(m, 0, Stone, 12, 0f, 85.2f, 2.1f, 86.4f, 1.4f);
            Ring(m, 2, Warm, 12, 0f, 86.4f, 1.4f, HooverTop, 0.05f);
            return m.ToMesh("Hoover Tower");
        }

        // A pointed arch on a face: its middle at <c> (flat) on the face, <t> along the face, half wide <hw>, from y0 to the
        // apex at y1 (the straight sides to two thirds of the way up, then the pointed top).
        static void Arch(RealShapes.Builder m, int part, Color c, Vector3 facing, Vector2 at, Vector2 t, float hw, float y0, float y1)
        {
            float spring = y0 + (y1 - y0) * 0.62f;
            var pts = new List<Vector3> { P(at - t * hw, y0), P(at + t * hw, y0), P(at + t * hw, spring) };
            const int steps = 5;
            for (int k = 1; k < steps; k++)
            {
                float f = k / (float)steps;
                float x = hw * (1f - f);
                float y = spring + (y1 - spring) * Mathf.Sin(f * Mathf.PI * 0.5f);
                pts.Add(P(at + t * x, y));
            }
            pts.Add(P(at, y1));
            for (int k = steps - 1; k >= 1; k--)
            {
                float f = k / (float)steps;
                float x = hw * (1f - f);
                float y = spring + (y1 - spring) * Mathf.Sin(f * Mathf.PI * 0.5f);
                pts.Add(P(at - t * x, y));
            }
            pts.Add(P(at - t * hw, spring));
            m.FaceToward(part, c, facing, pts.ToArray());
        }

        // ---------- Coit Tower ----------

        // Coit Tower: 64 m (210 ft) to its top (Wikipedia; the shaft 55 m, 180 ft, in the National Register's description), a
        // fluted concrete column with the observation deck under an arcade of arches near its top (Arthur Brown Jr. and Henry
        // Howard, 1933). The map's model: the column 10.8 m across to 50 m, its crown to 64 m.
        public const float CoitTop = 64f, CoitRadius = 5.4f;

        /// <summary>Coit Tower around its column's middle: part 0 the concrete, part 1 the arcade's lit arches.</summary>
        public static Mesh CoitTower()
        {
            var m = new RealShapes.Builder(2);
            // The fluted column: its flutes as a ring of alternating radii.
            const int flutes = 32;
            float r = CoitRadius, inR = CoitRadius * 0.93f;
            for (int i = 0; i < flutes; i++)
            {
                float a = i * Mathf.PI * 2f / flutes, b = (i + 1) * Mathf.PI * 2f / flutes;
                float ra = i % 2 == 0 ? r : inR, rb = i % 2 == 0 ? inR : r;
                Vector3 At(float ang, float y, float rr) => new Vector3(Mathf.Cos(ang) * rr, y, Mathf.Sin(ang) * rr);
                m.Face(0, Stone, At(a, 0f, ra), At(b, 0f, rb), At(b, 52f, rb * 0.97f), At(a, 52f, ra * 0.97f));
            }
            // The arcade: twelve arches lit from the deck inside; the cornice and the parapet over it.
            Ring(m, 0, Stone, 24, 0f, 52f, r * 0.97f, 59f, r * 0.97f);
            for (int i = 0; i < 12; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 12f;
                var n = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Arch(m, 1, Warm, P(n, 0f), n * (r * 0.97f + 0.06f), new Vector2(-n.y, n.x), 0.75f, 53.2f, 58.2f);
            }
            Ring(m, 0, Stone, 24, 0f, 59f, r * 1.06f, 61f, r * 1.06f);
            Lid(m, 0, Stone, 24, 0f, 59f, r * 1.06f, false);
            Ring(m, 0, Stone, 24, 0f, 61f, r * 0.98f, CoitTop, r * 0.98f);
            Lid(m, 0, Stone, 24, 0f, CoitTop, r * 0.98f, true);
            return m.ToMesh("Coit Tower");
        }

        // ---------- the Brooklyn Bridge ----------

        // The Brooklyn Bridge (John A. and Washington Roebling, 1883): its towers 84 m (276 ft) above the water, 43 m by 18 m
        // (140 by 59 ft at the high-water line), each with two pointed arches 10.3 m (33 ft 9 in) wide for the roadways; the
        // deck 38.7 m (127 ft) up; four main cables over the towers; the main span 486 m (1,595 ft 6 in); the side spans 283 m
        // (930 ft) to the anchorages (Wikipedia; STRUCTURE magazine; ASCE). The map has both towers where the city's built.
        public const float BridgeTop = 84f, BridgeDeck = 38.7f, BridgeArch = 10.3f, BridgeSide = 283f;
        const float TowerHalf = 21.5f, TowerDepth = 8.5f, ArchFloor = 36f, ArchSpring = 63f, ArchTopBlock = 73f;
        static readonly float[] ArchEdges = { 3.7f, 3.7f + BridgeArch };

        /// <summary>The bridge around its first tower's foot: both towers (the second <paramref name="span"/> away, flat), the
        /// deck between them and on along the side spans (falling toward the anchorages), the four main cables and their
        /// suspenders: part 0 the stone and the steel, part 1 the deck's lights.</summary>
        public static Mesh BrooklynBridge(Vector2 span)
        {
            var m = new RealShapes.Builder(2);
            var along = span.normalized;
            var across = new Vector2(-along.y, along.x);
            BridgeTowerFaces(m, Vector2.zero, along, across);
            BridgeTowerFaces(m, span, along, across);
            // The deck: 26 m wide, flat over the main span, falling along the side spans; lit along both edges.
            float half = 13f, thick = 2.2f, endY = 24f;
            var ends = new[] { (-along * BridgeSide, endY), (Vector2.zero, BridgeDeck), (span, BridgeDeck), (span + along * BridgeSide, endY) };
            for (int k = 0; k + 1 < ends.Length; k++)
            {
                var (a, ya) = ends[k];
                var (b, yb) = ends[k + 1];
                m.FaceToward(0, Stone * 1.3f, Vector3.up, P(a + across * half, ya), P(b + across * half, yb), P(b - across * half, yb), P(a - across * half, ya));
                m.FaceToward(0, Stone * 1.3f, Vector3.down, P(a + across * half, ya - thick), P(b + across * half, yb - thick), P(b - across * half, yb - thick), P(a - across * half, ya - thick));
                foreach (float sgn in new[] { 1f, -1f })
                {
                    var edge = across * (half * sgn);
                    m.FaceToward(0, Stone * 1.3f, P(across * sgn, 0f), P(a + edge, ya - thick), P(b + edge, yb - thick), P(b + edge, yb), P(a + edge, ya));
                    var lit = across * ((half + 0.05f) * sgn);
                    m.FaceToward(1, Warm * 0.8f, P(across * sgn, 0f), P(a + lit, ya - 0.55f), P(b + lit, yb - 0.55f), P(b + lit, yb - 0.15f), P(a + lit, ya - 0.15f));
                }
            }
            // The four main cables over the towers' tops, sagging to just over the deck in the middle of the span, falling
            // toward the anchorages either side; suspenders down from the outer two every 24 m.
            var main = span.magnitude;
            foreach (float x in new[] { -12.6f, -2.6f, 2.6f, 12.6f })
            {
                var off = across * x;
                Vector3 Cable(float s) => P(off + along * s, s < 0f ? Mathf.Lerp(BridgeTop + 0.6f, endY + 4f, -s / BridgeSide) - 9f * Mathf.Sin(-s / BridgeSide * Mathf.PI)
                                             : s > main ? Mathf.Lerp(BridgeTop + 0.6f, endY + 4f, (s - main) / BridgeSide) - 9f * Mathf.Sin((s - main) / BridgeSide * Mathf.PI)
                                             : BridgeTop + 0.6f - (BridgeTop + 0.6f - (BridgeDeck + 3f)) * 4f * (s / main) * (1f - s / main));
                const int steps = 24, sideSteps = 10;
                for (int k = 0; k < sideSteps; k++) m.Ribbon(0, Stone * 1.8f, Cable(-BridgeSide + BridgeSide * k / sideSteps), Cable(-BridgeSide + BridgeSide * (k + 1) / sideSteps), 0.7f);
                for (int k = 0; k < steps; k++) m.Ribbon(0, Stone * 1.8f, Cable(main * k / steps), Cable(main * (k + 1) / steps), 0.7f);
                for (int k = 0; k < sideSteps; k++) m.Ribbon(0, Stone * 1.8f, Cable(main + BridgeSide * k / sideSteps), Cable(main + BridgeSide * (k + 1) / sideSteps), 0.7f);
                if (Mathf.Abs(x) > 10f)
                    for (float s = 24f; s < main - 12f; s += 24f)
                    {
                        var top = Cable(s);
                        m.Ribbon(0, Stone * 1.5f, new Vector3(top.x, BridgeDeck + 0.2f, top.z), top, 0.18f);
                    }
            }
            return m.ToMesh("Brooklyn Bridge");
        }

        // One tower: its base under the deck, then three piers with the two pointed arches between them (the roadways go
        // through), the block above the arches to its top.
        static void BridgeTowerFaces(RealShapes.Builder m, Vector2 at, Vector2 along, Vector2 across)
        {
            var c = Stone * 1.15f;
            Block(m, 0, c, at, across, along, TowerHalf, TowerDepth, 0f, ArchFloor);
            // The block over the arches.
            Block(m, 0, c, at, across, along, TowerHalf + 0.4f, TowerDepth + 0.4f, ArchTopBlock, BridgeTop);
            // The piers: the outer two and the middle one, up from the deck to the block.
            float inner = ArchEdges[0], outer = ArchEdges[1];
            Block(m, 0, c, at, across, along, inner, TowerDepth, ArchFloor, ArchTopBlock, false);
            foreach (float sgn in new[] { 1f, -1f })
            {
                float mid = (outer + TowerHalf) * 0.5f, hw = (TowerHalf - outer) * 0.5f;
                Block(m, 0, c, at + across * (mid * sgn), across, along, hw, TowerDepth, ArchFloor, ArchTopBlock, false);
                // The arch: its pointed head between the piers, front and back, and its soffit.
                float centre = (inner + outer) * 0.5f * sgn, hwa = (outer - inner) * 0.5f;
                var curve = new List<Vector2>(); // (across offset from the arch's middle, height)
                const int steps = 8;
                for (int k = 0; k <= steps; k++)
                {
                    float f = k / (float)steps; // 0 at the left springing, 1 at the right
                    float x = -hwa + f * 2f * hwa;
                    // the two arcs of an equilateral (Gothic) arch, each centred on the opposite springing
                    float y = x <= 0f ? ArchSpring + Mathf.Sqrt(Mathf.Max(0f, (2f * hwa) * (2f * hwa) - (x - hwa) * (x - hwa)))
                                      : ArchSpring + Mathf.Sqrt(Mathf.Max(0f, (2f * hwa) * (2f * hwa) - (x + hwa) * (x + hwa)));
                    curve.Add(new Vector2(x, Mathf.Min(y, ArchTopBlock)));
                }
                foreach (float face in new[] { 1f, -1f })
                {
                    var f0 = at + along * (TowerDepth * face) + across * centre;
                    var facing = P(along * face, 0f);
                    for (int k = 0; k < steps; k++)
                    {
                        Vector2 p0 = curve[k], p1 = curve[k + 1];
                        m.FaceToward(0, c, facing, P(f0 + across * p0.x, p0.y), P(f0 + across * p1.x, p1.y), P(f0 + across * p1.x, ArchTopBlock), P(f0 + across * p0.x, ArchTopBlock));
                    }
                }
                for (int k = 0; k < steps; k++)
                {
                    Vector2 p0 = curve[k], p1 = curve[k + 1];
                    var a0 = at + across * (centre + p0.x);
                    var a1 = at + across * (centre + p1.x);
                    m.FaceToward(0, c * 0.8f, Vector3.down, P(a0 + along * TowerDepth, p0.y), P(a1 + along * TowerDepth, p1.y), P(a1 - along * TowerDepth, p1.y), P(a0 - along * TowerDepth, p0.y));
                }
            }
        }

        // ---------- the Hangzhou Grand Theatre ----------

        // The Hangzhou Grand Theatre (Carlos Ott, 2004), on the Qiantang river in Qianjiang New City: its crescent shell, a
        // double-curved aluminium surface meeting a glass cone (Carlos Ott; Hangzhou Grand Theatre). The map models the shell
        // as stacked slices from 3 m to its top at 50 m; this lofts one smooth skin through them.
        public const float TheatreTop = 50f;

        /// <summary>A smooth shell lofted through stacked outlines (each slice's outline at its own height, in metres around
        /// <paramref name="origin"/>), each resampled to the same number of points from the same end of <paramref name="axis"/>;
        /// its top closed at <paramref name="top"/>. Part 0 the shell, part 1 a lit band along its rim.</summary>
        public static Mesh Loft(List<(float y, Vector2[] ring)> slices, Vector2 origin, Vector2 axis, float top)
        {
            var m = new RealShapes.Builder(2);
            const int n = 48;
            var levels = new List<(float y, Vector2[] pts)>();
            foreach (var (y, ring) in slices) levels.Add((y, Resample(ring, origin, axis, n)));
            if (levels.Count == 0) return m.ToMesh("Loft");
            levels.Add((top, levels[levels.Count - 1].pts));
            var shell = new Color(0.03f, 0.05f, 0.055f);
            for (int k = 0; k + 1 < levels.Count; k++)
            {
                var (y0, a) = levels[k];
                var (y1, b) = levels[k + 1];
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    var e = a[j] - a[i];
                    var away = new Vector3(e.y, 0f, -e.x); // (the outlines run counter-clockwise: out is to the right)
                    m.FaceToward(0, shell, away, P(a[i], y0), P(a[j], y0), P(b[j], y1), P(b[i], y1));
                }
            }
            // The top, closed; a lit band round the rim under it.
            var last = levels[levels.Count - 1].pts;
            var lid = new Vector3[n];
            for (int i = 0; i < n; i++) lid[i] = P(last[i], top);
            m.FaceToward(0, shell, Vector3.up, lid);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var e = last[j] - last[i];
                var outward = new Vector2(e.y, -e.x).normalized * 0.08f;
                m.FaceToward(1, Lit * 0.7f, new Vector3(e.y, 0f, -e.x), P(last[i] + outward, top - 1.4f), P(last[j] + outward, top - 1.4f), P(last[j] + outward, top - 0.6f), P(last[i] + outward, top - 0.6f));
            }
            return m.ToMesh("Hangzhou Grand Theatre");
        }

        // An outline as n points evenly along its edge, around <origin>, from its point furthest along <axis>.
        static Vector2[] Resample(Vector2[] ring, Vector2 origin, Vector2 axis, int n)
        {
            int count = ring.Length, start = 0;
            float best = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                float d = Vector2.Dot(ring[i] - origin, axis);
                if (d > best) { best = d; start = i; }
            }
            var cum = new float[count + 1]; // (the length along the edge from the start to each point)
            for (int i = 0; i < count; i++) cum[i + 1] = cum[i] + (ring[(start + i + 1) % count] - ring[(start + i) % count]).magnitude;
            float total = cum[count];
            var pts = new Vector2[n];
            int s = 0;
            for (int k = 0; k < n; k++)
            {
                float want = total * k / n;
                while (s < count - 1 && cum[s + 1] < want) s++;
                float len = cum[s + 1] - cum[s];
                float f = len > 1e-4f ? (want - cum[s]) / len : 0f;
                pts[k] = Vector2.Lerp(ring[(start + s) % count], ring[(start + s + 1) % count], f) - origin;
            }
            return pts;
        }
    }
}
