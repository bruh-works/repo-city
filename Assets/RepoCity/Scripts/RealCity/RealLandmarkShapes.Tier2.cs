using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// Tier 2 of the Nov 26 evening playtest's landmarks ("we need the actual buildings or monuments of every landmark in
    /// every city"): the next ones in each city, in the spec's order, built to their real shape from published dimensions
    /// (cited at each) and the map's own outlines, sized where each city's built. Local metres around the landmark's middle
    /// at the street (x east, z north, y up). Part 0 wears the code skin; the others glow.
    /// </summary>
    public static partial class RealLandmarkShapes
    {
        // ---------- pieces ----------

        // A column: a prism of <sides> faces (no ends), its foot at <at> (flat), radius r, from y0 to y1.
        static void Column(RealShapes.Builder m, int part, Color c, Vector2 at, float r, float y0, float y1, int sides = 6)
        {
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides, b = (i + 1) * Mathf.PI * 2f / sides;
                Vector2 pa = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, pb = at + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r;
                m.FaceToward(part, c, P((pa + pb) * 0.5f - at, 0f), P(pa, y0), P(pb, y0), P(pb, y1), P(pa, y1));
            }
        }

        // A gabled hall: walls round a box (half <hl> along <u>, half <hw> across, from 0 to <wall>), its ridge along <u> at
        // <ridge>, its two gable ends.
        static void Hall(RealShapes.Builder m, int part, Color c, Vector2 at, Vector2 u, float hl, float hw, float wall, float ridge)
        {
            var v = new Vector2(-u.y, u.x);
            Block(m, part, c, at, u, v, hl, hw, 0f, wall, false);
            foreach (float s in new[] { 1f, -1f })
            {
                m.FaceToward(part, c * 1.1f, P(v * s, 1.2f), P(at + u * hl + v * (hw * s), wall), P(at - u * hl + v * (hw * s), wall), P(at - u * hl, ridge), P(at + u * hl, ridge));
                m.FaceToward(part, c, P(u * s, 0f), P(at + u * (hl * s) + v * hw, wall), P(at + u * (hl * s) - v * hw, wall), P(at + u * (hl * s), ridge));
            }
        }

        // A spire: <sides> faces from radius r at y0 to its point at y1, round <at>.
        static void Spire(RealShapes.Builder m, int part, Color c, Vector2 at, int sides, float r, float y0, float y1, float offset = 0f)
        {
            for (int i = 0; i < sides; i++)
            {
                float a = offset + i * Mathf.PI * 2f / sides, b = offset + (i + 1) * Mathf.PI * 2f / sides;
                Vector2 pa = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, pb = at + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r;
                m.FaceToward(part, c, P((pa + pb) * 0.5f - at, (y1 > y0 ? 0.4f : -0.4f)), P(pa, y0), P(pb, y0), P(at, y1));
            }
        }

        // A round window: a lit n-gon on a face.
        static void Rose(RealShapes.Builder m, int part, Color c, Vector3 facing, Vector2 at, Vector2 t, float r, float y, int n = 12)
        {
            var pts = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                pts[i] = P(at + t * (Mathf.Cos(a) * r), y + Mathf.Sin(a) * r);
            }
            m.FaceToward(part, c, facing, pts);
        }

        // A tapering post: its foot <a> (flat) at y0 with half sizes (hu along <u>, hv along <v>), its head at <b> at y1 with
        // (gu, gv); four faces, no ends.
        static void Post(RealShapes.Builder m, int part, Color c, Vector2 u, Vector2 v, Vector2 a, float y0, float hu, float hv, Vector2 b, float y1, float gu, float gv)
        {
            Vector2 A(float su, float sv) => a + u * (hu * su) + v * (hv * sv);
            Vector2 B(float su, float sv) => b + u * (gu * su) + v * (gv * sv);
            var k = new[] { (1f, 1f), (-1f, 1f), (-1f, -1f), (1f, -1f) };
            for (int i = 0; i < 4; i++)
            {
                var (s0, t0) = k[i];
                var (s1, t1) = k[(i + 1) % 4];
                m.FaceToward(part, c, P((A(s0, t0) + A(s1, t1)) * 0.5f - a, 0f), P(A(s0, t0), y0), P(A(s1, t1), y0), P(B(s1, t1), y1), P(B(s0, t0), y1));
            }
        }

        // A pediment: the triangle over a portico's front edge (its middle at <e>, half wide <hw> along <t>, facing <n>) from
        // y0 to its apex at y1, its two sloped roofs back to <back> (flat) and the triangle there.
        static void Pediment(RealShapes.Builder m, int part, Color c, Vector2 e, Vector2 back, Vector2 n, Vector2 t, float hw, float y0, float y1)
        {
            m.FaceToward(part, c, P(n, 0f), P(e - t * hw, y0), P(e + t * hw, y0), P(e, y1));
            m.FaceToward(part, c, P(-n, 0f), P(back - t * hw, y0), P(back + t * hw, y0), P(back, y1));
            foreach (float s in new[] { 1f, -1f })
                m.FaceToward(part, c * 1.1f, P(t * s, 1.2f), P(e + t * (hw * s), y0), P(back + t * (hw * s), y0), P(back, y1), P(e, y1));
        }

        // An outline grown or shrunk toward its middle (points round the origin).
        static Vector2[] Scaled(Vector2[] pts, float f)
        {
            var o = new Vector2[pts.Length];
            for (int i = 0; i < pts.Length; i++) o[i] = pts[i] * f;
            return o;
        }

        // Walls up an outline (round the origin) from y0 to y1, facing out.
        static void Walls(RealShapes.Builder m, int part, Color c, Vector2[] pts, float y0, float y1)
        {
            for (int i = 0; i < pts.Length; i++)
            {
                int j = (i + 1) % pts.Length;
                var e = pts[j] - pts[i];
                m.FaceToward(part, c, new Vector3(e.y, 0f, -e.x), P(pts[i], y0), P(pts[j], y0), P(pts[j], y1), P(pts[i], y1));
            }
        }

        // ---------- the Rogers Centre, Toronto ----------

        // The Rogers Centre (the SkyDome; Roderick Robbie and Michael Allen, 1989): 86 m (282 ft) to the top of its roof
        // (Guinness; JMP Engineering), the first stadium roof that opens: four panels on tracks running north-south, a
        // quarter-dome at each end (the north one fixed) and two barrel vaults between them, spanning 205 m (674 ft) (the
        // stadium's fact sheet; IIBEC). The map draws it as one drum 86 m tall on its own outline; the wall's height isn't
        // published: the roof rises from 52 m here, a dome's usual rise for its span.
        public const float RogersTop = 86f, RogersEave = 52f;

        /// <summary>The Rogers Centre round its middle: its wall up the map's outline (round <paramref name="origin"/>), the
        /// roof rising over it to 86 m, the panels' seams across <paramref name="north"/>: part 0 the concrete and the roof,
        /// part 1 the concourses' lights and the seams.</summary>
        public static Mesh RogersCentre(Vector2[] ring, Vector2 origin, Vector2 north)
        {
            var m = new RealShapes.Builder(2);
            north = north.normalized;
            var east = new Vector2(north.y, -north.x);
            const int n = 32;
            var wall = Resample(ring, origin, north, n);
            var concrete = Stone * 1.25f;
            Walls(m, 0, concrete, wall, 0f, RogersEave);
            Walls(m, 1, Lit * 0.3f, Scaled(wall, 1.003f), RogersEave * 0.3f, RogersEave * 0.35f);
            Walls(m, 1, Lit * 0.3f, Scaled(wall, 1.003f), RogersEave * 0.64f, RogersEave * 0.69f);
            // The roof: the wall's outline drawn in as it rises, a shallow dome to 86 m.
            float rise = RogersTop - RogersEave;
            const int rings = 5;
            for (int k = 0; k < rings; k++)
            {
                float a0 = k * Mathf.PI * 0.5f / rings, a1 = (k + 1) * Mathf.PI * 0.5f / rings;
                var lo = Scaled(wall, 0.98f * Mathf.Cos(a0));
                var hi = Scaled(wall, Mathf.Max(0.02f, 0.98f * Mathf.Cos(a1)));
                float y0 = RogersEave + rise * Mathf.Sin(a0), y1 = RogersEave + rise * Mathf.Sin(a1);
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    m.FaceToward(0, concrete * 1.2f, Vector3.up, P(lo[i], y0), P(lo[j], y0), P(hi[j], y1), P(hi[i], y1));
                }
            }
            var crown = new Vector3[n];
            for (int i = 0; i < n; i++) crown[i] = P(wall[i] * 0.02f, RogersTop);
            m.FaceToward(0, concrete * 1.2f, Vector3.up, crown);
            // The ledge between the wall's top and the roof's foot.
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                m.FaceToward(0, concrete, Vector3.up, P(wall[i], RogersEave), P(wall[j], RogersEave), P(wall[j] * 0.98f, RogersEave), P(wall[i] * 0.98f, RogersEave));
            }
            // The panels' three seams: lit lines across the roof, east to west, where its four panels meet.
            float reach = 0f;
            foreach (var q in wall) reach = Mathf.Max(reach, Mathf.Abs(Vector2.Dot(q, east)));
            float span = 0f;
            foreach (var q in wall) span = Mathf.Max(span, Mathf.Abs(Vector2.Dot(q, north)));
            float Height(Vector2 q)
            {
                // (how far out it is, as a share of the wall's reach that way)
                float f = Mathf.Clamp01(new Vector2(Vector2.Dot(q, east) / (reach * 0.98f), Vector2.Dot(q, north) / (span * 0.98f)).magnitude);
                return RogersEave + rise * Mathf.Sqrt(Mathf.Max(0f, 1f - f * f)) + 0.3f;
            }
            foreach (float c in new[] { -0.42f, 0.05f, 0.5f })
            {
                float n0 = c * span * 0.98f, across = Mathf.Sqrt(Mathf.Max(0f, 1f - c * c)) * reach * 0.95f;
                const int steps = 10;
                for (int k = 0; k < steps; k++)
                {
                    Vector2 p0 = north * n0 + east * (-across + 2f * across * k / steps), p1 = north * n0 + east * (-across + 2f * across * (k + 1) / steps);
                    var w = north * 0.8f;
                    m.FaceToward(1, Lit * 0.45f, Vector3.up, P(p0 - w, Height(p0)), P(p1 - w, Height(p1)), P(p1 + w, Height(p1)), P(p0 + w, Height(p0)));
                }
            }
            return m.ToMesh("Rogers Centre");
        }

        // ---------- Toronto City Hall's council chamber ----------

        // Toronto City Hall (Viljo Revell, 1965; CPCI; the City of Toronto): its two curved towers, east 99.5 m (27 storeys)
        // and west 79.4 m (20), their glazed concave faces south to Nathan Phillips Square; between them, on its column 6 m
        // across, the council chamber: a shallow saucer 47 m (155 ft) across and 12 m (40 ft) floor to ceiling. The map has
        // the towers' own outlines and heights, and the column; it draws the chamber as a drum, 13 to 25 m. This is the saucer.
        public const float SaucerRadius = 23.5f, SaucerTop = 25f;

        /// <summary>The council chamber's saucer round its column, from <paramref name="foot"/> (the drum's bottom) to 25 m:
        /// part 0 its concrete, part 1 the lit band round its rim.</summary>
        public static Mesh CouncilSaucer(float foot)
        {
            var m = new RealShapes.Builder(2);
            const int sides = 24;
            var concrete = Stone * 1.35f;
            float rim = foot + 3f;
            Ring(m, 0, concrete, 12, 0f, foot - 0.5f, 3f, foot + 1f, 3.2f);
            Ring(m, 0, concrete, sides, 0f, foot + 1f, 3.2f, rim, SaucerRadius);
            Ring(m, 1, Lit * 0.4f, sides, 0f, rim, SaucerRadius, rim + 1.2f, SaucerRadius);
            float d = rim + 1.2f, rise = SaucerTop - d;
            float[,] dome = { { 0f, SaucerRadius }, { 0.3f, 20.5f }, { 0.6f, 15.5f }, { 0.85f, 9f }, { 1f, 0f } };
            for (int k = 0; k + 1 < dome.GetLength(0); k++)
                Ring(m, 0, concrete, sides, 0f, d + rise * dome[k, 0], dome[k, 1], d + rise * dome[k + 1, 0], dome[k + 1, 1]);
            return m.ToMesh("Toronto City Hall's council chamber");
        }

        // ---------- the Lincoln Memorial ----------

        // The Lincoln Memorial (Henry Bacon, 1922; NPS building statistics): 30.2 m (99 ft) above grade at the foot of its
        // terrace walls; the building 61.5 m (201 ft 10 in) north-south by 40.2 m (132 ft) east-west at its widest; its
        // colonnade 57.4 by 36.1 m (188 ft 4 in by 118 ft 6 in) of 36 fluted Doric columns, 13.4 m (44 ft) tall and 2.26 m
        // (7 ft 5 in) across, on a platform 2.4 m (8 ft) high; the granite terrace wall 57 by 78 m (187 by 257 ft), 4.3 m
        // (14 ft) high; the entrance east, up the steps from the Reflecting Pool. 36 columns round its colonnade: 12 a long
        // side and 8 a short one (the corners counted twice), about 5.0 and 4.8 m apart. The entablature and the attic over
        // them take the rest of its height. The map's model of it: its base to 8 m, the entablature from 20 m, the attic to
        // 30 m.
        public const float LincolnTop = 30.2f, LincolnTerrace = 5.9f, LincolnPlatform = 2.4f, LincolnColumn = 13.4f;

        /// <summary>The Lincoln Memorial round its middle, its long side along <paramref name="u"/> (north-south), its front
        /// (the entrance and the steps) toward <paramref name="front"/> (east): part 0 the marble, part 1 the lit chamber
        /// behind the columns and the frieze.</summary>
        public static Mesh LincolnMemorial(Vector2 u, Vector2 front)
        {
            var m = new RealShapes.Builder(2);
            u = u.normalized;
            var v = Vector2.Dot(new Vector2(-u.y, u.x), front) >= 0f ? new Vector2(-u.y, u.x) : new Vector2(u.y, -u.x);
            var marble = Stone * 1.4f;
            // The terrace, its walls 78 by 57 m; the platform's three steps over it, the bottom one 61.5 by 40.2 m.
            Block(m, 0, Stone * 1.15f, Vector2.zero, u, v, 39f, 28.5f, 0f, LincolnTerrace);
            float y = LincolnTerrace;
            for (int k = 0; k < 3; k++)
            {
                Block(m, 0, marble, Vector2.zero, u, v, 30.75f - k * 0.75f, 20.1f - k * 0.75f, y, y + LincolnPlatform / 3f);
                y += LincolnPlatform / 3f;
            }
            // The steps down from the terrace to the front, 30 m wide.
            for (int k = 0; k < 5; k++)
                Block(m, 0, Stone * 1.15f, v * (30f + k * 3f), u, v, 15f, 1.5f, 0f, LincolnTerrace * (5 - k) / 5f);
            // The chamber inside the colonnade, lit behind the columns.
            float colTop = y + LincolnColumn;
            Block(m, 1, Lit * 0.1f, Vector2.zero, u, v, 23.2f, 13.2f, y, colTop, false);
            float hu = 28.7f - 1.13f, hv = 18.05f - 1.13f;
            for (int i = 0; i < 12; i++)
            {
                float s = -hu + i * (2f * hu / 11f);
                Column(m, 0, marble, u * s + v * hv, 1.13f, y, colTop);
                Column(m, 0, marble, u * s - v * hv, 1.13f, y, colTop);
            }
            for (int i = 1; i < 7; i++)
            {
                float s = -hv + i * (2f * hv / 7f);
                Column(m, 0, marble, v * s + u * hu, 1.13f, y, colTop);
                Column(m, 0, marble, v * s - u * hu, 1.13f, y, colTop);
            }
            // The entablature over the colonnade, its frieze lit; the attic stepped back over it to 30.2 m.
            Block(m, 0, marble, Vector2.zero, u, v, 28.9f, 18.25f, colTop, colTop + 3.6f);
            foreach (var (n, t, away, along) in new[] { (u, v, 28.9f, 18.25f), (-u, -v, 28.9f, 18.25f), (v, -u, 18.25f, 28.9f), (-v, u, 18.25f, 28.9f) })
            {
                var c = n * (away + 0.05f);
                m.FaceToward(1, Lit * 0.35f, P(n, 0f), P(c - t * (along - 1f), colTop + 1.4f), P(c + t * (along - 1f), colTop + 1.4f),
                             P(c + t * (along - 1f), colTop + 2.6f), P(c - t * (along - 1f), colTop + 2.6f));
            }
            Block(m, 0, marble, Vector2.zero, u, v, 25.6f, 15.2f, colTop + 3.6f, LincolnTop);
            return m.ToMesh("Lincoln Memorial");
        }

        // ---------- the White House ----------

        // The White House (James Hoban, 1792-1800; White House Historical Association): its main block 51.2 m (168 ft) east-
        // west by 26.1 m (85 ft 6 in); 18.4 m (60 ft 4 in) to the top of its roof on the north, its facade 15.3 m (50 ft 4 in)
        // there. The North Portico (1829): Ionic columns four across and three deep under a pediment over the drive; the
        // South Portico (1824): a bow of six Ionic columns, the Truman Balcony inside them. Aquia Creek sandstone, painted
        // white. The map's model: its main block 52 by 29 m, 18 m tall.
        public const float WhiteHouseTop = 18.4f, WhiteHouseFacade = 15.3f;

        /// <summary>The White House round its main block's middle, its long side along <paramref name="u"/> (east-west), the
        /// North Portico toward <paramref name="north"/>: part 0 the painted stone, part 1 its lit windows.</summary>
        public static Mesh WhiteHouse(Vector2 u, Vector2 north)
        {
            var m = new RealShapes.Builder(2);
            u = u.normalized;
            var v = Vector2.Dot(new Vector2(-u.y, u.x), north) >= 0f ? new Vector2(-u.y, u.x) : new Vector2(u.y, -u.x);
            var white = Stone * 1.8f;
            float hu = 25.6f, hv = 13.05f, f = WhiteHouseFacade;
            Block(m, 0, white, Vector2.zero, u, v, hu, hv, 0f, f, false);
            Block(m, 0, white, Vector2.zero, u, v, hu + 0.3f, hv + 0.3f, f - 1.2f, f);
            // The low hipped roof behind the balustrade.
            foreach (float s in new[] { 1f, -1f })
            {
                m.FaceToward(0, Stone, P(v * s, 1f), P(u * (hu - 1f) + v * ((hv - 1f) * s), f), P(-u * (hu - 1f) + v * ((hv - 1f) * s), f), P(-u * (hu - 8f), WhiteHouseTop), P(u * (hu - 8f), WhiteHouseTop));
                m.FaceToward(0, Stone, P(u * s, 1f), P(u * ((hu - 1f) * s) + v * (hv - 1f), f), P(u * ((hu - 1f) * s) - v * (hv - 1f), f), P(u * ((hu - 8f) * s), WhiteHouseTop));
            }
            // Two rows of lit windows along each long face.
            foreach (float side in new[] { 1f, -1f })
                for (int row = 0; row < 2; row++)
                    for (int i = 0; i < 11; i++)
                    {
                        float s = -hu + 3f + i * ((2f * hu - 6f) / 10f);
                        if (Mathf.Abs(s) < 5f) continue; // (the porticoes' doors)
                        var c = u * s + v * ((hv + 0.05f) * side);
                        float y0 = row == 0 ? 2.2f : 8.6f;
                        m.FaceToward(1, Warm * 0.55f, P(v * side, 0f), P(c - u * 0.8f, y0), P(c + u * 0.8f, y0), P(c + u * 0.8f, y0 + 3.2f), P(c - u * 0.8f, y0 + 3.2f));
                    }
            // The North Portico: 18 m across, 10 m out, its columns four across and three deep, its pediment.
            float px = 9f, pOut = hv + 10f, colTop = f - 2.2f;
            for (int i = 0; i < 4; i++)
                Column(m, 0, white, u * (-px + 1f + i * ((2f * px - 2f) / 3f)) + v * (pOut - 0.9f), 0.65f, 0f, colTop, 8);
            foreach (float s in new[] { -px + 1f, px - 1f })
                foreach (float back in new[] { hv + 3.4f, hv + 6.6f })
                    Column(m, 0, white, u * s + v * back, 0.65f, 0f, colTop, 8);
            Block(m, 0, white, v * (hv + 5f), u, v, px, 5f, colTop, f - 0.6f);
            Pediment(m, 0, white, v * pOut, v * hv, v, u, px, f - 0.6f, f + 3.4f);
            // The South Portico: a bow of six columns, 8.5 m out, its roof and the balcony inside them.
            float bow = 8.5f;
            var bc = -v * hv;
            var bowPts = new List<Vector2>();
            for (int k = 0; k <= 8; k++)
            {
                float a = k * Mathf.PI / 8f;
                bowPts.Add(bc + u * (Mathf.Cos(a) * bow) - v * (Mathf.Sin(a) * bow));
            }
            for (int i = 0; i < 6; i++)
            {
                float a = (i + 0.5f) * Mathf.PI / 6f;
                Column(m, 0, white, bc + u * (Mathf.Cos(a) * (bow - 0.7f)) - v * (Mathf.Sin(a) * (bow - 0.7f)), 0.65f, 0f, colTop, 8);
            }
            for (int k = 0; k < 8; k++)
            {
                Vector2 a = bowPts[k], b = bowPts[k + 1];
                m.FaceToward(0, white, P((a + b) * 0.5f - bc, 0f), P(a, colTop), P(b, colTop), P(b, f - 0.6f), P(a, f - 0.6f));
                m.FaceToward(0, white, Vector3.up, P(bc, f - 0.6f), P(a, f - 0.6f), P(b, f - 0.6f));
                m.FaceToward(0, white * 0.9f, Vector3.up, P(bc, 8.4f), P(a, 8.4f), P(b, 8.4f));
            }
            return m.ToMesh("White House");
        }

        // ---------- the Thomas Jefferson Memorial ----------

        // The Thomas Jefferson Memorial (John Russell Pope, 1943; NPS): a round, domed building on the Tidal Basin's south
        // bank, its portico to the north, on the White House's north-south line; about 50 m (165 ft) across (NPS); 39.4 m
        // (129 ft 4 in) from the road to the dome's top and 29.2 m (95 ft 8 in) from its floor (an unofficial fact list); its
        // colonnade of 26 Ionic columns 13.1 m (43 ft) tall and 1.6 m (5 ft 3 in) across; the portico 31.1 m (102 ft) wide,
        // eight columns across and two bays deep, under a pediment. The map's model: its dome 34 m across, to 39 m.
        public const float JeffersonTop = 39.4f, JeffersonFloor = 10.2f, JeffersonRadius = 23.5f, JeffersonColumn = 13.1f;

        /// <summary>The Jefferson Memorial round its middle, its portico toward <paramref name="front"/> (north): part 0 the
        /// marble, part 1 the lit room inside and the lantern.</summary>
        public static Mesh JeffersonMemorial(Vector2 front)
        {
            var m = new RealShapes.Builder(2);
            var n = front.normalized;
            var t = new Vector2(-n.y, n.x);
            var marble = Stone * 1.4f;
            // The terraces up to its floor.
            float y = 0f;
            foreach (var (r, h) in new[] { (JeffersonRadius + 9f, 3.6f), (JeffersonRadius + 5.5f, 3.4f), (JeffersonRadius + 2.2f, JeffersonFloor - 7f) })
            {
                Ring(m, 0, Stone * 1.15f, 24, 0f, y, r, y + h, r);
                Lid(m, 0, Stone * 1.15f, 24, 0f, y + h, r, true);
                y += h;
            }
            float colTop = JeffersonFloor + JeffersonColumn;
            Ring(m, 1, Lit * 0.09f, 24, 0f, JeffersonFloor, 19f, colTop, 19f);
            // The 26 columns round it (none where the portico meets it).
            for (int i = 0; i < 26; i++)
            {
                float a = Mathf.Atan2(n.y, n.x) + Mathf.PI / 26f + i * Mathf.PI * 2f / 26f;
                var at = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (JeffersonRadius - 1.3f);
                if (Vector2.Dot(at.normalized, n) > 0.72f) continue;
                Column(m, 0, marble, at, 0.8f, JeffersonFloor, colTop);
            }
            // The entablature round it, the attic, the dome to 39.4 m (34 m across, as the map has it), its lantern lit.
            Ring(m, 0, marble, 24, 0f, colTop, JeffersonRadius, colTop + 2.6f, JeffersonRadius);
            Lid(m, 0, marble, 24, 0f, colTop, JeffersonRadius, false);
            Lid(m, 0, marble, 24, 0f, colTop + 2.6f, JeffersonRadius, true);
            Ring(m, 0, marble, 24, 0f, colTop + 2.6f, 18.5f, colTop + 4.6f, 18.5f);
            float d0 = colTop + 4.6f, rise = JeffersonTop - 0.8f - d0;
            for (int k = 0; k < 5; k++)
            {
                float a0 = k * Mathf.PI * 0.5f / 5f, a1 = (k + 1) * Mathf.PI * 0.5f / 5f;
                Ring(m, 0, marble, 24, 0f, d0 + rise * Mathf.Sin(a0), 17f * Mathf.Cos(a0) + 0.01f, d0 + rise * Mathf.Sin(a1), Mathf.Max(1.2f, 17f * Mathf.Cos(a1)));
            }
            Ring(m, 1, Warm * 0.8f, 12, 0f, JeffersonTop - 0.8f, 1.2f, JeffersonTop, 0.2f);
            // The portico, its back on the rotunda's columns' line, two bays (9.5 m) out from there.
            float px = 15.55f, pd = 9.5f, pBack = JeffersonRadius - 2f, pFront = pBack + pd;
            for (int i = 0; i < 8; i++)
            {
                float s = -px + 0.8f + i * ((2f * px - 1.6f) / 7f);
                Column(m, 0, marble, n * (pFront - 0.8f) + t * s, 0.8f, JeffersonFloor, colTop);
                if (i == 0 || i == 7 || i == 2 || i == 5) Column(m, 0, marble, n * (pBack + pd * 0.5f) + t * s, 0.8f, JeffersonFloor, colTop);
            }
            Block(m, 0, marble, n * (pBack + pd * 0.5f), n, t, pd * 0.5f, px, colTop, colTop + 2.6f);
            Pediment(m, 0, marble, n * pFront, n * pBack, n, t, px, colTop + 2.6f, colTop + 8.8f);
            for (int k = 0; k < 4; k++)
                Block(m, 0, Stone * 1.15f, n * (pFront + 2f + k * 3f), n, t, 1.5f, px - 1f, 0f, JeffersonFloor * (4 - k) / 4f);
            return m.ToMesh("Jefferson Memorial");
        }

        // ---------- the Old Post Office's clock tower ----------

        // The Old Post Office (Willoughby J. Edbrooke, 1899), Pennsylvania Avenue: its clock tower 96 m (315 ft), its
        // observation deck at 82.3 m (270 ft), in the middle of its north front; grey Maine granite, a steep roof with
        // turrets (Wikipedia; the Skyscraper Center; the National Register's nomination). The map has the tower as its own
        // outline, 12.5 by 10.7 m, and it's a repo's tower: it keeps its door, its beam and its collisions.
        public const float PostTowerTop = 96f, PostTowerDeck = 82.3f;

        /// <summary>The clock tower round its middle, its faces along <paramref name="u"/>, half <paramref name="hu"/> by
        /// <paramref name="hv"/>: part 0 the granite, part 1 the clock faces and the deck's lit arches.</summary>
        public static Mesh PostOfficeTower(Vector2 u, float hu, float hv)
        {
            var m = new RealShapes.Builder(2);
            u = u.normalized;
            var v = new Vector2(-u.y, u.x);
            var granite = Stone * 1.3f;
            Block(m, 0, granite, Vector2.zero, u, v, hu, hv, 0f, PostTowerDeck - 8f, false);
            Block(m, 0, granite, Vector2.zero, u, v, hu + 0.4f, hv + 0.4f, PostTowerDeck - 8f, PostTowerDeck - 7f);
            Block(m, 0, granite, Vector2.zero, u, v, hu, hv, PostTowerDeck - 7f, PostTowerDeck + 2f, false);
            foreach (var (n, t, away) in new[] { (u, v, hu), (-u, -v, hu), (v, -u, hv), (-v, u, hv) })
            {
                Rose(m, 1, Warm * 0.9f, P(n, 0f), n * (away + 0.06f), t, 2.6f, PostTowerDeck - 13f);
                foreach (float k in new[] { -2.3f, 2.3f })
                    Arch(m, 1, Warm * 0.6f, P(n, 0f), n * (away + 0.06f) + t * k, t, 1.3f, PostTowerDeck - 5.5f, PostTowerDeck + 1f);
            }
            float r = Mathf.Sqrt(hu * hu + hv * hv);
            Spire(m, 0, granite, Vector2.zero, 4, r, PostTowerDeck + 2f, PostTowerTop, Mathf.Atan2((u * hu + v * hv).y, (u * hu + v * hv).x));
            foreach (var (a, b) in new[] { (1f, 1f), (1f, -1f), (-1f, 1f), (-1f, -1f) })
            {
                var c = u * (hu * a) + v * (hv * b);
                Column(m, 0, granite, c, 1f, PostTowerDeck - 2f, PostTowerDeck + 4f);
                Spire(m, 0, granite, c, 6, 1.1f, PostTowerDeck + 4f, PostTowerDeck + 9f);
            }
            return m.ToMesh("Old Post Office Tower");
        }

        // ---------- the ANZAC Bridge, Sydney ----------

        // The ANZAC Bridge (1995; Wikipedia; Boral; Engineers Australia; groveoz's facts and figures): cable-stayed, its two
        // concrete pylons 120 m (390 ft) high and diamond-shaped, their legs round the deck and meeting over it; the main span
        // 345 m (1,132 ft), 805 m (2,641 ft) in all, the back spans 140 m; the deck 32.2 m wide with 27 m clearance under it;
        // 128 stay cables in two planes, 64 a pylon. The map has only its road, so it's built along that.
        public const float AnzacTop = 120f, AnzacDeck = 30f, AnzacBack = 140f, AnzacSpan = 345f;

        /// <summary>The bridge round its first pylon's foot: both pylons (the second <paramref name="span"/> away, flat), the
        /// deck on to the back spans' ends, the two planes of stays: part 0 the concrete and the cables, part 1 the deck's
        /// and the pylons' lights.</summary>
        public static Mesh AnzacBridge(Vector2 span)
        {
            var m = new RealShapes.Builder(2);
            var along = span.normalized;
            var across = new Vector2(-along.y, along.x);
            var concrete = Stone * 1.5f;
            float half = 16.1f;
            foreach (var at in new[] { Vector2.zero, span })
            {
                // The diamond: two legs from the water out round the deck's edges, in to meet at 92 m; the head to 120 m.
                foreach (float s in new[] { 1f, -1f })
                {
                    Post(m, 0, concrete, along, across, at + across * (10f * s), 0f, 3f, 1.6f, at + across * ((half + 3.2f) * s), AnzacDeck - 4f, 2.6f, 1.4f);
                    Post(m, 0, concrete, along, across, at + across * ((half + 3.2f) * s), AnzacDeck - 4f, 2.6f, 1.4f, at + across * (0.9f * s), 92f, 2f, 1f);
                }
                Post(m, 0, concrete, along, across, at, 92f, 2.2f, 2.2f, at, AnzacTop - 0.5f, 1.6f, 1.6f);
                Block(m, 1, Warm * 0.9f, at, along, across, 1.62f, 1.62f, AnzacTop - 0.5f, AnzacTop);
            }
            float endY = 14f, thick = 3f, main = span.magnitude;
            var ends = new[] { (-along * AnzacBack, endY), (Vector2.zero, AnzacDeck), (span, AnzacDeck), (span + along * AnzacBack, endY) };
            for (int k = 0; k + 1 < ends.Length; k++)
            {
                var (a, ya) = ends[k];
                var (b, yb) = ends[k + 1];
                m.FaceToward(0, concrete, Vector3.up, P(a + across * half, ya), P(b + across * half, yb), P(b - across * half, yb), P(a - across * half, ya));
                m.FaceToward(0, concrete * 0.8f, Vector3.down, P(a + across * half, ya - thick), P(b + across * half, yb - thick), P(b - across * half, yb - thick), P(a - across * half, ya - thick));
                foreach (float sgn in new[] { 1f, -1f })
                {
                    var edge = across * (half * sgn);
                    m.FaceToward(0, concrete, P(across * sgn, 0f), P(a + edge, ya - thick), P(b + edge, yb - thick), P(b + edge, yb), P(a + edge, ya));
                    var lit = across * ((half + 0.05f) * sgn);
                    m.FaceToward(1, Lit * 0.6f, P(across * sgn, 0f), P(a + lit, ya - 1.1f), P(b + lit, yb - 1.1f), P(b + lit, yb - 0.5f), P(a + lit, ya - 0.5f));
                }
            }
            // The stays: two planes from each pylon's head to the deck's edges, fanning both ways (eight drawn a side).
            float DeckY(float s) => s < 0f ? Mathf.Lerp(AnzacDeck, endY, -s / AnzacBack) : s > main ? Mathf.Lerp(AnzacDeck, endY, (s - main) / AnzacBack) : AnzacDeck;
            foreach (var (at0, toMain) in new[] { (0f, 1f), (main, -1f) })
                foreach (float sgn in new[] { 1f, -1f })
                    foreach (float dir in new[] { 1f, -1f })
                        for (int i = 0; i < 8; i++)
                        {
                            float far = dir > 0f ? main * 0.5f - 14f : AnzacBack - 14f;
                            float s = at0 + (20f + i * (far - 20f) / 7f) * (dir > 0f ? toMain : -toMain);
                            m.Ribbon(0, concrete * 1.4f, P(along * at0 + across * (0.6f * sgn), 98f + i * 2.6f), P(along * s + across * (half * sgn), DeckY(s) + 0.2f), 0.25f);
                        }
            return m.ToMesh("ANZAC Bridge");
        }

        // ---------- St Mary's Cathedral, Sydney ----------

        // St Mary's Cathedral (William Wardell, 1868-1928; its south spires 2000): 107 m (351 ft) long, north-south, its
        // sanctuary to the north and its front with the twin spires, 74.6 m (245 ft), to the south; the crossing tower
        // 46.3 m with its pinnacles; the nave 24.3 m wide, its ceiling 22.5 m and its roof 30.3 m up (the cathedral;
        // Wikipedia, after the 2023 conservation plan). Sydney sandstone, golden brown. The map has its outline, 112 m long,
        // its transepts as wide as it shows them.
        public const float StMarysTop = 74.6f;

        /// <summary>St Mary's round its middle, half <paramref name="hl"/> long along <paramref name="north"/> (the spires at
        /// the other end), its transepts half <paramref name="hs"/> across: part 0 the sandstone, part 1 its lit windows.</summary>
        public static Mesh StMarysCathedral(Vector2 north, float hl, float hs)
        {
            var m = new RealShapes.Builder(2);
            var n = north.normalized;
            var e = new Vector2(n.y, -n.x);
            var sand = new Color(0.05f, 0.04f, 0.025f);
            float hw = 12.15f;
            Hall(m, 0, sand, Vector2.zero, n, hl, hw, 23f, 30.3f);
            var cross = n * (hl * 0.3f);
            Hall(m, 0, sand, cross, e, Mathf.Max(hw + 6f, hs), 11f, 23f, 30.3f);
            Block(m, 0, sand, cross, n, e, 7.5f, 7.5f, 28f, 40f);
            foreach (var (a, b) in new[] { (1f, 1f), (1f, -1f), (-1f, 1f), (-1f, -1f) })
                Spire(m, 0, sand, cross + n * (6.6f * a) + e * (6.6f * b), 4, 1.1f, 40f, 46.3f, Mathf.PI / 4f);
            // The twin spires at the south front: square towers to 44 m, octagonal spires to 74.6 m.
            foreach (float s in new[] { 1f, -1f })
            {
                var t = -n * (hl - 5.5f) + e * ((hw + 0.5f) * s);
                Block(m, 0, sand, t, n, e, 5.5f, 5.5f, 0f, 44f);
                Spire(m, 0, sand, t, 8, 4.6f, 44f, StMarysTop, Mathf.PI / 8f);
            }
            Rose(m, 1, Warm * 0.6f, P(-n, 0f), -n * (hl + 0.05f), e, 4.2f, 15f);
            foreach (float s in new[] { 1f, -1f })
                for (int i = 0; i < 8; i++)
                {
                    var c = n * (-hl + 16f + i * ((2f * hl - 26f) / 7f)) + e * ((hw + 0.05f) * s);
                    if (Vector2.Distance(c, cross + e * ((hw + 0.05f) * s)) < 12f) continue;
                    m.FaceToward(1, Warm * 0.45f, P(e * s, 0f), P(c - n * 1.2f, 7f), P(c + n * 1.2f, 7f), P(c + n * 1.2f, 18f), P(c - n * 1.2f, 18f));
                }
            return m.ToMesh("St Mary's Cathedral");
        }

        // ---------- the Manhattan Bridge ----------

        // The Manhattan Bridge (Leon Moisseiff, 1909; ASCE; NYC DOT): its two steel towers 100.6 m (330 ft) above high water
        // to the cables' tops, their finials 106.7 m (350 ft); each four columns in one plane across the bridge, 1.5 m wide,
        // tapering along it from 9.8 m at the foot to 3 m at the top, braced diagonally round a great open arch; on masonry
        // piers 20.7 by 40.8 m, 7 m above the water. The main span 448 m (1,470 ft), the side spans 221 m (725 ft); the deck
        // 37 m wide on four stiffening trusses 7.3 m deep, 40.8 m above the water at its highest; four main cables, one over
        // each truss (Wikipedia). Painted blue since the 1970s (Untapped Cities). The map has both towers.
        public const float ManhattanTop = 106.7f, ManhattanCable = 100.6f, ManhattanDeck = 40.8f, ManhattanSide = 221f;
        static readonly float[] ManhattanPlanes = { -16.8f, -5.6f, 5.6f, 16.8f };

        /// <summary>The bridge round its first tower's foot: both towers (the second <paramref name="span"/> away, flat), the
        /// deck on along its side spans, the four main cables and their suspenders: part 0 the steel, part 1 the deck's
        /// lights.</summary>
        public static Mesh ManhattanBridge(Vector2 span)
        {
            var m = new RealShapes.Builder(2);
            var along = span.normalized;
            var across = new Vector2(-along.y, along.x);
            var steel = new Color(0.018f, 0.03f, 0.05f);
            foreach (var at in new[] { Vector2.zero, span })
            {
                Block(m, 0, Stone * 1.2f, at, along, across, 10.35f, 20.4f, 0f, 7f);
                foreach (float x in ManhattanPlanes)
                    Post(m, 0, steel, along, across, at + across * x, 7f, 4.9f, 0.75f, at + across * x, ManhattanCable - 2f, 1.5f, 0.75f);
                Block(m, 0, steel, at, along, across, 1.8f, 18.2f, ManhattanCable - 4f, ManhattanCable);
                foreach (float x in ManhattanPlanes)
                {
                    var c = at + across * x;
                    // (a finial: two cones back to back, widest 2.4 m under its tip)
                    Spire(m, 0, steel, c, 6, 1.4f, ManhattanTop - 2.4f, ManhattanCable);
                    Spire(m, 0, steel, c, 6, 1.4f, ManhattanTop - 2.4f, ManhattanTop);
                }
                // The bracing: crossed diagonals in the outer bays, the open arch in the middle one over the roadway.
                foreach (var (x0, x1) in new[] { (-16.8f, -5.6f), (5.6f, 16.8f) })
                    for (int k = 0; k < 2; k++)
                    {
                        float ya = ManhattanDeck + 4f + k * 26f, yb = ya + 26f;
                        m.Ribbon(0, steel, P(at + across * x0, ya), P(at + across * x1, yb), 0.7f);
                        m.Ribbon(0, steel, P(at + across * x1, ya), P(at + across * x0, yb), 0.7f);
                    }
                const int arcSteps = 6;
                for (int k = 0; k < arcSteps; k++)
                {
                    float a0 = Mathf.PI * k / arcSteps, a1 = Mathf.PI * (k + 1) / arcSteps;
                    m.Ribbon(0, steel, P(at + across * (-5.6f * Mathf.Cos(a0)), 74f + 9f * Mathf.Sin(a0)), P(at + across * (-5.6f * Mathf.Cos(a1)), 74f + 9f * Mathf.Sin(a1)), 0.8f);
                }
                m.Ribbon(0, steel, P(at - across * 16.8f, ManhattanCable - 14f), P(at + across * 16.8f, ManhattanCable - 14f), 0.8f);
            }
            // The deck: 37 m wide, 7.3 m deep, level over the main span, falling a little along the side spans, lit along
            // both edges.
            float half = 18.5f, deep = 7.3f, endY = ManhattanDeck - 8f;
            var ends = new[] { (-along * ManhattanSide, endY), (Vector2.zero, ManhattanDeck - 1.5f), (span * 0.5f, ManhattanDeck), (span, ManhattanDeck - 1.5f), (span + along * ManhattanSide, endY) };
            for (int k = 0; k + 1 < ends.Length; k++)
            {
                var (a, ya) = ends[k];
                var (b, yb) = ends[k + 1];
                m.FaceToward(0, steel * 1.2f, Vector3.up, P(a + across * half, ya), P(b + across * half, yb), P(b - across * half, yb), P(a - across * half, ya));
                m.FaceToward(0, steel, Vector3.down, P(a + across * half, ya - deep), P(b + across * half, yb - deep), P(b - across * half, yb - deep), P(a - across * half, ya - deep));
                foreach (float sgn in new[] { 1f, -1f })
                {
                    var edge = across * (half * sgn);
                    m.FaceToward(0, steel, P(across * sgn, 0f), P(a + edge, ya - deep), P(b + edge, yb - deep), P(b + edge, yb), P(a + edge, ya));
                    var lit = across * ((half + 0.05f) * sgn);
                    m.FaceToward(1, Lit * 0.6f, P(across * sgn, 0f), P(a + lit, ya - 1.2f), P(b + lit, yb - 1.2f), P(b + lit, yb - 0.6f), P(a + lit, ya - 0.6f));
                }
            }
            // The four main cables over the towers' heads, sagging to just over the deck mid-span, down to the anchorages.
            var main = span.magnitude;
            foreach (float x in ManhattanPlanes)
            {
                var off = across * x;
                Vector3 Cable(float s) => P(off + along * s, s < 0f ? Mathf.Lerp(ManhattanCable, endY + 3f, -s / ManhattanSide) - 8f * Mathf.Sin(-s / ManhattanSide * Mathf.PI)
                                             : s > main ? Mathf.Lerp(ManhattanCable, endY + 3f, (s - main) / ManhattanSide) - 8f * Mathf.Sin((s - main) / ManhattanSide * Mathf.PI)
                                             : ManhattanCable - (ManhattanCable - (ManhattanDeck + 2.5f)) * 4f * (s / main) * (1f - s / main));
                const int steps = 12, sideSteps = 5;
                for (int k = 0; k < sideSteps; k++) m.Ribbon(0, steel, Cable(-ManhattanSide + ManhattanSide * k / sideSteps), Cable(-ManhattanSide + ManhattanSide * (k + 1) / sideSteps), 0.6f);
                for (int k = 0; k < steps; k++) m.Ribbon(0, steel, Cable(main * k / steps), Cable(main * (k + 1) / steps), 0.6f);
                for (int k = 0; k < sideSteps; k++) m.Ribbon(0, steel, Cable(main + ManhattanSide * k / sideSteps), Cable(main + ManhattanSide * (k + 1) / sideSteps), 0.6f);
                if (Mathf.Abs(x) > 10f)
                    for (float s = 32f; s < main - 16f; s += 32f)
                    {
                        var top = Cable(s);
                        m.Ribbon(0, steel, new Vector3(top.x, ManhattanDeck, top.z), top, 0.15f);
                    }
            }
            return m.ToMesh("Manhattan Bridge");
        }

        // ---------- Dubai Opera ----------

        // Dubai Opera (Atkins, 2016): a 2,000-seat hall shaped like a dhow, 44 m tall in all (Werner Sobek, its facade and roof
        // engineers), its glass bow holding the stage and the seats, its long hull the foyers and the drop-off; on the Burj
        // Khalifa's lake (Wikipedia; Construction Management). The map gives its outline, 132 by 84 m; its bow is turned to
        // the Burj Khalifa here.
        public const float OperaTop = 44f;

        /// <summary>Dubai Opera round its middle: walls up the map's outline (round <paramref name="origin"/>), rising along
        /// <paramref name="bow"/> from 16 m at the stern to 42 m at the bow, a ridge along its middle to 44 m; the bow's last
        /// third glass: part 0 the hull, part 1 the glass.</summary>
        public static Mesh DubaiOpera(Vector2[] ring, Vector2 origin, Vector2 bow)
        {
            var m = new RealShapes.Builder(2);
            const int n = 40;
            bow = bow.normalized;
            var pts = Resample(ring, origin, bow, n);
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var q in pts) { float d = Vector2.Dot(q, bow); lo = Mathf.Min(lo, d); hi = Mathf.Max(hi, d); }
            float T(Vector2 q) => Mathf.InverseLerp(lo, hi, Vector2.Dot(q, bow));
            float Height(float t) => Mathf.Lerp(16f, OperaTop - 2f, t * t);
            var hull = new Color(0.035f, 0.04f, 0.05f);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var e = pts[j] - pts[i];
                float ti = T(pts[i]), tj = T(pts[j]);
                bool glass = ti > 0.66f && tj > 0.66f;
                m.FaceToward(glass ? 1 : 0, glass ? new Color(0.05f, 0.24f, 0.22f) : hull, new Vector3(e.y, 0f, -e.x), P(pts[i], 0f), P(pts[j], 0f), P(pts[j], Height(tj)), P(pts[i], Height(ti)));
                Vector2 ri = bow * Vector2.Dot(pts[i], bow), rj = bow * Vector2.Dot(pts[j], bow);
                m.FaceToward(0, hull * 1.2f, Vector3.up, P(pts[i], Height(ti)), P(pts[j], Height(tj)), P(rj, Height(tj) + 2f), P(ri, Height(ti) + 2f));
            }
            return m.ToMesh("Dubai Opera");
        }

        // ---------- the Dubai Fountain ----------

        // The Dubai Fountain (WET, 2009): 275 m (902 ft) long on the Burj Khalifa's lake, in five rings of jets and two arcs in
        // the middle, its tallest shooting about 140 to 150 m (WET; The National; Wikipedia). The map has only the lake.
        public const float FountainTop = 150f;

        /// <summary>The fountain's jets round its middle, its length along <paramref name="u"/>, mid-show: part 1 the water,
        /// lit (part 0 holds nothing).</summary>
        public static Mesh DubaiFountain(Vector2 u)
        {
            var m = new RealShapes.Builder(2);
            u = u.normalized;
            var v = new Vector2(-u.y, u.x);
            var water = new Color(0.35f, 0.65f, 1.4f);
            var jets = new List<(Vector2 at, float h)>();
            foreach (float x in new[] { -110f, -55f, 0f, 55f, 110f })
                for (int k = 0; k < 6; k++)
                {
                    float a = k * Mathf.PI / 3f;
                    float h = Mathf.Abs(x) < 1f ? (k % 2 == 0 ? FountainTop : 90f) : 40f + 25f * ((k + Mathf.RoundToInt(Mathf.Abs(x) / 55f)) % 3);
                    jets.Add((u * (x + Mathf.Cos(a) * 14f) + v * (Mathf.Sin(a) * 14f), h));
                }
            for (int k = 0; k <= 8; k++)
            {
                float a = Mathf.PI * k / 8f;
                jets.Add((u * (-35f + 70f * k / 8f) + v * (Mathf.Sin(a) * 22f), 30f + 20f * (k % 2)));
                jets.Add((u * (-35f + 70f * k / 8f) - v * (Mathf.Sin(a) * 22f), 30f + 20f * ((k + 1) % 2)));
            }
            foreach (var (at, h) in jets)
                foreach (var w in new[] { u, v })
                {
                    var side = new Vector2(-w.y, w.x);
                    m.FaceToward(1, water, P(side, 0f), P(at - w * 0.7f, 0.3f), P(at + w * 0.7f, 0.3f), P(at + w * 2.2f, h), P(at - w * 2.2f, h));
                    m.FaceToward(1, water, P(-side, 0f), P(at - w * 0.7f, 0.3f), P(at + w * 0.7f, 0.3f), P(at + w * 2.2f, h), P(at - w * 2.2f, h));
                }
            return m.ToMesh("Dubai Fountain");
        }

        // ---------- San Francisco City Hall's dome ----------

        // San Francisco City Hall (Arthur Brown Jr., 1915): its dome 93.7 m (307.5 ft) to the top of its lantern and 34 m
        // (112 ft) across, over a granite block that fills two city blocks; gilt details (Wikipedia; sf.gov; the Skyscraper
        // Center). The map has the block in its own outline and the dome as a stack of drums; this is the dome: its drum and
        // colonnade, the dome, the gilt lantern.
        public const float CityHallTop = 93.7f, CityHallDomeRadius = 17f;

        /// <summary>The dome round its middle, from <paramref name="foot"/> (the block's roof) up: part 0 the granite and the
        /// dome, part 1 the drum's lit colonnade and the gilt lantern.</summary>
        public static Mesh CityHallDome(float foot)
        {
            var m = new RealShapes.Builder(2);
            var granite = Stone * 1.4f;
            Ring(m, 0, granite, 16, 0f, foot, 20.5f, foot + 5f, 20.5f);
            Lid(m, 0, granite, 16, 0f, foot + 5f, 20.5f, true);
            float d0 = foot + 5f, d1 = d0 + 18f;
            Ring(m, 0, granite, 16, 0f, d0, 18.5f, d1, 18.5f);
            for (int i = 0; i < 16; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 16f;
                var n = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var t = new Vector2(-n.y, n.x);
                var c = n * (18.5f * Mathf.Cos(Mathf.PI / 16f) + 0.05f);
                m.FaceToward(1, Warm * 0.55f, P(n, 0f), P(c - t * 1.6f, d0 + 3f), P(c + t * 1.6f, d0 + 3f), P(c + t * 1.6f, d1 - 3f), P(c - t * 1.6f, d1 - 3f));
            }
            Ring(m, 0, granite, 16, 0f, d1, 19.5f, d1 + 2f, 19.5f);
            Lid(m, 0, granite, 16, 0f, d1, 19.5f, false);
            float dome0 = d1 + 2f, domeTop = 81f;
            for (int k = 0; k < 5; k++)
            {
                float a0 = k * Mathf.PI * 0.5f / 5f, a1 = (k + 1) * Mathf.PI * 0.5f / 5f;
                Ring(m, 0, granite * 1.1f, 16, 0f, dome0 + (domeTop - dome0) * Mathf.Sin(a0), CityHallDomeRadius * Mathf.Cos(a0) + 0.01f,
                     dome0 + (domeTop - dome0) * Mathf.Sin(a1), Mathf.Max(4f, CityHallDomeRadius * Mathf.Cos(a1)));
            }
            Ring(m, 1, Warm * 0.9f, 8, 0f, domeTop, 4f, domeTop + 7f, 3.4f);
            Ring(m, 1, Warm * 1.2f, 8, 0f, domeTop + 7f, 3.4f, CityHallTop, 0f);
            return m.ToMesh("San Francisco City Hall's dome");
        }

        // ---------- Grace Cathedral, San Francisco ----------

        // Grace Cathedral (Lewis P. Hobart, 1928-1964): 100 m (329 ft) long and 49 m (162 ft) wide at its transepts; its twin
        // towers 53 m (174 ft) and its central flèche 75 m (247 ft) above the street; its nave 27.7 m (91 ft) high inside
        // (Wikipedia, after Structurae; the cathedral). Reinforced concrete cast in the Gothic details; turned round, the altar
        // west and the front with the towers east (Jay Hulme's survey). The map has its outline, its towers and its flèche.
        public const float GraceTop = 75f;

        /// <summary>Grace Cathedral round its middle, half <paramref name="hl"/> long, its towers toward <paramref name="front"/>
        /// (east) and <paramref name="towers"/> apart, its transepts half <paramref name="hs"/> across, its flèche at
        /// <paramref name="fleche"/> along it: part 0 the concrete, part 1 its lit windows.</summary>
        public static Mesh GraceCathedral(Vector2 front, float hl, float hs, float towers, float fleche)
        {
            var m = new RealShapes.Builder(2);
            var f = front.normalized;
            var s = new Vector2(-f.y, f.x);
            var stone = Stone * 1.4f;
            float hw = Mathf.Max(7f, towers * 0.5f - 1.5f);
            Hall(m, 0, stone, Vector2.zero, f, hl, hw, 27f, 35f);
            var cross = f * fleche;
            Hall(m, 0, stone, cross, s, Mathf.Max(hw + 5f, hs), 10f, 27f, 35f);
            Block(m, 0, stone, cross, f, s, 3.5f, 3.5f, 33f, 40f);
            Spire(m, 0, stone, cross, 8, 3.2f, 40f, GraceTop, Mathf.PI / 8f);
            foreach (float k in new[] { 1f, -1f })
            {
                var t = f * (hl - 5f) + s * (towers * 0.5f * k);
                Block(m, 0, stone, t, f, s, 5.2f, 4.8f, 0f, 49f);
                foreach (var (a, b) in new[] { (1f, 1f), (1f, -1f), (-1f, 1f), (-1f, -1f) })
                    Spire(m, 0, stone, t + f * (4.4f * a) + s * (4f * b), 4, 0.8f, 49f, 53f, Mathf.PI / 4f);
                m.FaceToward(1, Warm * 0.45f, P(f, 0f), P(t + f * 5.25f - s * 1f, 30f), P(t + f * 5.25f + s * 1f, 30f), P(t + f * 5.25f + s * 1f, 42f), P(t + f * 5.25f - s * 1f, 42f));
            }
            Rose(m, 1, Warm * 0.6f, P(f, 0f), f * (hl + 0.05f), s, 4.6f, 18f);
            return m.ToMesh("Grace Cathedral");
        }

        // ---------- El Palo Alto ----------

        // El Palo Alto, the coast redwood the city is named for (about 1,085 years old): about 33.5 m (110 ft) tall, its trunk
        // 2.29 m (90 in) across, its crown 12.2 m (40 ft) wide (the city arborist's report; Wikipedia). The map has only its
        // park.
        public const float RedwoodTop = 33.5f;

        /// <summary>The redwood round its trunk: part 0 its bark, part 1 its crown.</summary>
        public static Mesh ElPaloAlto()
        {
            var m = new RealShapes.Builder(2);
            Ring(m, 0, new Color(0.05f, 0.025f, 0.015f), 7, 0f, 0f, 1.15f, 24f, 0.55f);
            var green = new Color(0.01f, 0.09f, 0.03f);
            foreach (var (y0, r, y1) in new[] { (7f, 6.1f, 17f), (13f, 5.3f, 23f), (19f, 4.3f, 28.5f), (24.5f, 3.1f, RedwoodTop) })
            {
                Ring(m, 1, green, 9, y0 * 0.7f, y0, r, y1, 0f);
                Lid(m, 1, green * 0.8f, 9, y0 * 0.7f, y0, r, false);
            }
            return m.ToMesh("El Palo Alto");
        }

        // ---------- the HP Garage ----------

        // The HP Garage at 367 Addison Avenue, where Bill Hewlett and Dave Packard started in 1939: a one-car garage 3.7 by
        // 5.5 m (12 by 18 ft), behind the house (HP's history pages; Wikipedia). Its walls and roof aren't published: a gabled
        // shed, 2.5 m to the eaves and 3.9 m to the ridge, here. The map has the houses round it, not the garage.
        public const float GarageTop = 3.9f;

        /// <summary>The garage round its middle, its door toward <paramref name="front"/>: part 0 its siding and roof, part 1
        /// the light round its door.</summary>
        public static Mesh HPGarage(Vector2 front)
        {
            var m = new RealShapes.Builder(2);
            var f = front.normalized;
            var s = new Vector2(-f.y, f.x);
            Hall(m, 0, Stone * 1.8f, Vector2.zero, f, 2.75f, 1.85f, 2.5f, GarageTop);
            var d = f * 2.8f;
            m.FaceToward(1, Warm * 0.7f, P(f, 0f), P(d - s * 1.3f, 0.05f), P(d + s * 1.3f, 0.05f), P(d + s * 1.3f, 2.1f), P(d - s * 1.3f, 2.1f));
            return m.ToMesh("HP Garage");
        }

        // ---------- Stanford Stadium ----------

        // Stanford Stadium (rebuilt 2006; Wikipedia; Construction Equipment Guide; Stanford Magazine): 50,424 seats in a
        // rectangular bowl on the old one's footprint, its field 8.8 m below the ground; a concrete lower bowl in San Diego
        // buff, an upper deck of bleachers, the press box over the west side. The map gives its outline; its stands' height
        // isn't published: their rim 20 m up here, the press box 16 m over that (the map's tallest part there is 37 m).
        public const float StadiumRim = 20f, StadiumTop = 36f;

        /// <summary>Stanford Stadium round its middle: its outer wall up the map's outline (round <paramref name="origin"/>),
        /// its stands down to the field, the press box along the side furthest toward <paramref name="pressSide"/>: part 0
        /// the concrete, part 1 the press box's glass and the rim's lights.</summary>
        public static Mesh StanfordStadium(Vector2[] ring, Vector2 origin, Vector2 axis, Vector2 pressSide)
        {
            var m = new RealShapes.Builder(2);
            const int n = 40;
            var outer = Resample(ring, origin, axis, n);
            var buff = new Color(0.06f, 0.05f, 0.035f);
            Walls(m, 0, buff, outer, 0f, StadiumRim);
            Walls(m, 1, Lit * 0.35f, Scaled(outer, 1.003f), StadiumRim - 1.2f, StadiumRim - 0.6f);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                m.FaceToward(0, buff * 1.2f, Vector3.up, P(outer[i], StadiumRim), P(outer[j], StadiumRim), P(outer[j] * 0.64f, 1f), P(outer[i] * 0.64f, 1f));
            }
            var field = new Vector3[n];
            for (int i = 0; i < n; i++) field[i] = P(outer[i] * 0.64f, 1f);
            m.FaceToward(0, new Color(0.01f, 0.05f, 0.02f), Vector3.up, field);
            pressSide = pressSide.normalized;
            float best = float.MinValue;
            int at = 0;
            for (int i = 0; i < n; i++) { float d = Vector2.Dot(outer[i], pressSide); if (d > best) { best = d; at = i; } }
            var mid = outer[at] * 0.95f;
            var along = new Vector2(-pressSide.y, pressSide.x);
            Block(m, 0, buff, mid, along, pressSide, 45f, 5f, StadiumRim, StadiumTop);
            var glassAt = mid - pressSide * 5.05f;
            m.FaceToward(1, Lit * 0.5f, P(-pressSide, 0f), P(glassAt - along * 44f, StadiumRim + 4f), P(glassAt + along * 44f, StadiumRim + 4f),
                         P(glassAt + along * 44f, StadiumTop - 3f), P(glassAt - along * 44f, StadiumTop - 3f));
            return m.ToMesh("Stanford Stadium");
        }

        // ---------- the Hangzhou Olympic Sports Centre Stadium, "Big Lotus" ----------

        // The Hangzhou Olympic Sports Centre Stadium (NBBJ, 2018), the "Big Lotus": 80,000 seats under a shell of steel-tube
        // petals, 28 large and 27 small, 59.4 m tall at their tips (Metalocus; Hangzhou News; Wikipedia), clad in aluminium
        // panels; its north stands open to the Qiantang river. The map gives its footprint, 331 by 278 m.
        public const float LotusTop = 59.4f;

        /// <summary>The Big Lotus round its middle: 28 large petals and 27 small ones round the map's outline (round
        /// <paramref name="origin"/>), curling in over the stands: part 0 the petals, part 1 the stands' lights inside.</summary>
        public static Mesh BigLotus(Vector2[] ring, Vector2 origin, Vector2 axis)
        {
            var m = new RealShapes.Builder(2);
            const int large = 28, n = large * 4;
            var outer = Resample(ring, origin, axis, n);
            var shell = new Color(0.045f, 0.05f, 0.055f);
            float[,] big = { { 1f, 0f }, { 1.02f, 18f }, { 0.97f, 38f }, { 0.86f, 52f }, { 0.72f, LotusTop } };
            float[,] small = { { 1f, 0f }, { 1.03f, 14f }, { 1.0f, 28f }, { 0.94f, 38f } };
            for (int p = 0; p < large; p++)
            {
                // A large petal over four of the outline's points: whole at its foot, a point at its tip.
                Vector2 a = outer[p * 4], b = outer[(p * 4 + 4) % n], c = outer[p * 4 + 2];
                for (int k = 0; k + 1 < big.GetLength(0); k++)
                {
                    float w0 = 1f - k / 4f, w1 = 1f - (k + 1) / 4f;
                    Vector2 L(float w, float f) => Vector2.Lerp(a, b, 0.5f - 0.5f * w) * f;
                    Vector2 R(float w, float f) => Vector2.Lerp(a, b, 0.5f + 0.5f * w) * f;
                    float f0 = big[k, 0], f1 = big[k + 1, 0], y0 = big[k, 1], y1 = big[k + 1, 1];
                    m.FaceToward(0, shell, P(c, 0.3f), P(L(w0, f0), y0), P(R(w0, f0), y0), P(R(w1, f1), y1), P(L(w1, f1), y1));
                }
                if (p == large - 1) continue; // (27 small ones: none where the stands open to the river)
                Vector2 sa = outer[(p * 4 + 3) % n], sb = outer[(p * 4 + 5) % n], sc = outer[(p * 4 + 4) % n];
                for (int k = 0; k + 1 < small.GetLength(0); k++)
                {
                    float w0 = 1f - k / 3f, w1 = 1f - (k + 1) / 3f;
                    float f0 = small[k, 0], f1 = small[k + 1, 0], y0 = small[k, 1], y1 = small[k + 1, 1];
                    Vector2 SL(float w, float f) => Vector2.Lerp(sc, sa, 0.5f * w) * f * 1.01f;
                    Vector2 SR(float w, float f) => Vector2.Lerp(sc, sb, 0.5f * w) * f * 1.01f;
                    m.FaceToward(0, shell * 1.25f, P(sc, 0.3f), P(SL(w0, f0), y0), P(SR(w0, f0), y0), P(SR(w1, f1), y1), P(SL(w1, f1), y1));
                }
            }
            const int rim = 28;
            var bowl = Resample(ring, origin, axis, rim);
            for (int i = 0; i < rim; i++)
            {
                int j = (i + 1) % rim;
                m.FaceToward(1, Lit * 0.25f, Vector3.up, P(bowl[i] * 0.8f, 30f), P(bowl[j] * 0.8f, 30f), P(bowl[j] * 0.45f, 1f), P(bowl[i] * 0.45f, 1f));
            }
            return m.ToMesh("Hangzhou Olympic Sports Expo Centre Stadium");
        }

        // ---------- tier 3: markers ----------

        /// <summary>A monument's marker where the map has nothing at its point (a memorial, a statue, a fountain): a plinth
        /// 3 m square and 1.2 m high, a lit line round its top, a slab on it to 4.2 m, its face toward <paramref name="front"/>:
        /// part 0 the stone, part 1 the line.</summary>
        public static Mesh MonumentMarker(Vector2 front)
        {
            var m = new RealShapes.Builder(2);
            var f = front.normalized;
            var s = new Vector2(-f.y, f.x);
            Block(m, 0, Stone * 1.4f, Vector2.zero, f, s, 1.5f, 1.5f, 0f, 1.2f);
            Block(m, 1, Lit * 0.3f, Vector2.zero, f, s, 1.53f, 1.53f, 1.05f, 1.2f, false);
            Block(m, 0, Stone * 1.4f, Vector2.zero, f, s, 0.3f, 0.9f, 1.2f, 4.2f);
            return m.ToMesh("Monument marker");
        }

        /// <summary>A building's plain block where the map gave no outline: half <paramref name="hw"/> along <paramref name="u"/>
        /// and <paramref name="hd"/> across, <paramref name="h"/> tall, a lit band of windows round it: part 0 its walls and roof,
        /// part 1 the band.</summary>
        public static Mesh PlainBlock(Vector2 u, float hw, float hd, float h)
        {
            var m = new RealShapes.Builder(2);
            u = u.normalized;
            var v = new Vector2(-u.y, u.x);
            Block(m, 0, Stone * 1.2f, Vector2.zero, u, v, hw, hd, 0f, h);
            Block(m, 1, Lit * 0.3f, Vector2.zero, u, v, hw + 0.05f, hd + 0.05f, h * 0.45f, h * 0.45f + 1.2f, false);
            return m.ToMesh("Plain block");
        }
    }
}
