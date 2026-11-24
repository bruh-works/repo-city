using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// The meshes of the landmarks built to their real shape (RealCity.Shapes), around the middle of their base, in local
    /// meters (x east, z north, y up). They're lit by their vertex colors (the Glow material); the parts that wear the
    /// characters' code skin also carry, in UV2 and UV3, every point's place and facing in a z-up frame, the way the code
    /// skin lays its glyphs out on a character's rest pose.
    /// </summary>
    public static class RealShapes
    {
        // ---------- colors (linear vertex colors), from the game's own ----------

        /// <summary>Stone: dark, as the city's walls are (a little warmer below the monument's line where the marble
        /// changes).</summary>
        public static readonly Color StoneUpper = new Color(0.020f, 0.023f, 0.027f), StoneLower = new Color(0.026f, 0.024f, 0.021f);
        /// <summary>A lit window, in the city's window green (RealFacade's #39d353, lit).</summary>
        public static readonly Color WindowLit = new Color(0.12f, 1.9f, 0.26f);
        // The uplink ring's gold (RunDirector.Gold), linear.
        static Color Gold => new Color(1f, 0.78f, 0.25f).linear;

        // ---------- the Washington Monument ----------

        // The Washington Monument: 555 ft 5 1/8 in tall and 55 ft wide at the base (National Park Service,
        // nps.gov/wamo/faqs.htm; the National Geodetic Survey's 2013-14 measurement is 554 ft 7 11/32 in, 169.046 m), a
        // 500 ft shaft under a 55 ft pyramidion (Wikipedia, "Washington Monument"); the shaft 55 ft 1.5 in across at its
        // base, tapering evenly to 34 ft 5.5 in at 500 ft. The marble changes tone about 150 ft up, where building stopped
        // in 1854. Eight observation windows, two on each side of the pyramidion at the 500 ft deck (NPS).
        public const float ObeliskBase = 16.80f, ObeliskShaftTop = 152.40f, ObeliskShaftWidth = 10.50f, ObeliskTop = 169.29f, ObeliskToneAt = 46f;

        /// <summary>
        /// The obelisk: the shaft in two parts (below and above the change of tone) and the pyramidion, flat-shaded (part
        /// 0, the stone, wears the code skin); its eight windows (part 1). <paramref name="u"/> and <paramref name="v"/> are
        /// its footprint's axes (x east, y north).
        /// </summary>
        public static Mesh Obelisk(Vector2 u, Vector2 v)
        {
            var m = new Builder(2);
            Vector3 P(Vector2 flat, float y) => new Vector3(flat.x, y, flat.y);
            Vector2[] signs = { new Vector2(1f, 1f), new Vector2(-1f, 1f), new Vector2(-1f, -1f), new Vector2(1f, -1f) };
            Vector2 Corner(int i, float half) => (u * signs[i & 3].x + v * signs[i & 3].y) * half;
            float Half(float y) => y >= ObeliskShaftTop
                ? ObeliskShaftWidth * 0.5f * (1f - (y - ObeliskShaftTop) / (ObeliskTop - ObeliskShaftTop))
                : Mathf.Lerp(ObeliskBase * 0.5f, ObeliskShaftWidth * 0.5f, y / ObeliskShaftTop);
            float[] levels = { 0f, ObeliskToneAt, ObeliskShaftTop };
            for (int i = 0; i < 4; i++)
            {
                for (int k = 0; k + 1 < levels.Length; k++)
                {
                    float y0 = levels[k], y1 = levels[k + 1];
                    m.Face(0, k == 0 ? StoneLower : StoneUpper,
                           P(Corner(i, Half(y0)), y0), P(Corner(i + 1, Half(y0)), y0), P(Corner(i + 1, Half(y1)), y1), P(Corner(i, Half(y1)), y1));
                }
                m.Face(0, StoneUpper, P(Corner(i, Half(ObeliskShaftTop)), ObeliskShaftTop), P(Corner(i + 1, Half(ObeliskShaftTop)), ObeliskShaftTop),
                       new Vector3(0f, ObeliskTop, 0f));
                // Two small windows on this face of the pyramidion, just above the 500 ft line, a hair out from the stone.
                var a = Corner(i, 1f);
                var b = Corner(i + 1, 1f);
                var outward = ((a + b) * 0.5f).normalized;
                var along = (b - a).normalized;
                foreach (float t in new[] { -1.3f, 1.3f })
                {
                    const float w = 0.55f, tall = 0.85f, yc = ObeliskShaftTop + 1.2f;
                    Vector3 W(float dt, float dy)
                    {
                        float y = yc + dy;
                        return P(outward * (Half(y) + 0.04f) + along * (t + dt), y);
                    }
                    m.Face(1, WindowLit, W(-w * 0.5f, -tall * 0.5f), W(w * 0.5f, -tall * 0.5f), W(w * 0.5f, tall * 0.5f), W(-w * 0.5f, tall * 0.5f));
                }
            }
            return m.ToMesh("Obelisk");
        }

        // ---------- Sydney Tower ----------

        // Sydney Tower (the operator's fact sheet, sydneytowereye.com.au; structurae; Wikipedia, "Sydney Tower"): 309 m to
        // the tip of its spire; a slender round shaft 6.7 m across; 56 cables around it; the golden turret about 31 m tall,
        // from about 237 m to its roof at 268 m (the Skywalk), with the observation deck at 250 m; the mast above it.
        // No width is published for the turret: the map's outline of it (29.3 m across) sets it, else five shafts' width.
        public const float SydneyTop = 309f, SydneyShaft = 6.7f, SydneyTurretBottom = 237f, SydneyTurretRoof = 268f, SydneyDeck = 250f;
        public const int SydneyCables = 56;
        const int Sides = 24;

        /// <summary>
        /// Sydney Tower around its shaft's middle: part 0 the shaft and the mast (they wear the code skin), part 1 the
        /// golden turret, part 2 its lit window bands and the mast's light, part 3 the 56 cables (thin crossed ribbons, seen
        /// from either side). <paramref name="turret"/> is the turret's radius.
        /// </summary>
        public static Mesh SydneyTower(float turret)
        {
            var m = new Builder(4);
            float r = SydneyShaft * 0.5f;
            // The shaft, from the street to the turret's roof (its top is inside the turret).
            m.Band(0, StoneUpper, Sides, 0f, r, SydneyTurretRoof, r);
            // The mast: tapering from the roof to the tip.
            m.Band(0, StoneUpper, 12, SydneyTurretRoof, 1.6f, 300f, 0.6f);
            m.Band(0, StoneUpper, 12, 300f, 0.6f, SydneyTop - 1.2f, 0.12f);
            // The turret: a golden drum, its underside drawn in like a bowl, its roof's edge a little in from its sides.
            var gold = Gold * 0.2f;
            float[,] profile =
            {
                { SydneyTurretBottom, 0.55f }, { SydneyTurretBottom + 4f, 0.92f }, { SydneyTurretBottom + 7f, 1f },
                { SydneyTurretRoof - 6f, 1f }, { SydneyTurretRoof - 2f, 0.93f }, { SydneyTurretRoof, 0.86f },
            };
            m.Cap(1, gold, Sides, SydneyTurretBottom, turret * 0.55f, false);
            for (int k = 0; k + 1 < profile.GetLength(0); k++)
                m.Band(1, gold, Sides, profile[k, 0], turret * profile[k, 1], profile[k + 1, 0], turret * profile[k + 1, 1]);
            m.Cap(1, gold * 0.7f, Sides, SydneyTurretRoof, turret * 0.86f, true);
            // Its windows: bands of lit gold round the drum, the observation deck's the brightest; the Skywalk's rail.
            foreach (var (y, h, bright) in new[] { (SydneyTurretBottom + 8.5f, 1.4f, 1.1f), (SydneyDeck - 0.8f, 2.4f, 1.8f), (SydneyDeck + 3.5f, 1.4f, 1.1f),
                                                   (SydneyDeck + 7f, 1.4f, 1.1f), (SydneyTurretRoof - 7.5f, 1.2f, 0.9f) })
                m.Band(2, Gold * bright, Sides, y, turret + 0.06f, y + h, turret + 0.06f);
            m.Band(2, Gold * 1.4f, Sides, SydneyTurretRoof - 0.1f, turret * 0.86f + 0.05f, SydneyTurretRoof + 1.1f, turret * 0.86f + 0.05f);
            // A light at the tip, its point the tip itself.
            m.Band(2, new Color(1f, 0.25f, 0.2f) * 2.2f, 8, SydneyTop - 1.2f, 0.35f, SydneyTop, 0.05f);
            // The cables: half turned one way and half the other, so they cross in a net round the shaft, narrowest at
            // its middle; from a ring on the street to the turret's underside.
            float bottomR = 9f, topR = turret * 0.55f - 0.3f, twist = 40f * Mathf.Deg2Rad;
            var cable = Gold * 0.16f; // (fine lines: from down the street they shouldn't read as a sleeve)
            for (int i = 0; i < SydneyCables; i++)
            {
                int set = i % 2;
                float a0 = (i / 2) * Mathf.PI * 2f / (SydneyCables / 2) + set * Mathf.PI / (SydneyCables / 2);
                float a1 = a0 + (set == 0 ? twist : -twist);
                var from = new Vector3(Mathf.Cos(a0) * bottomR, 0.4f, Mathf.Sin(a0) * bottomR);
                var to = new Vector3(Mathf.Cos(a1) * topR, SydneyTurretBottom + 0.2f, Mathf.Sin(a1) * topR);
                m.Ribbon(3, cable, from, to, 0.2f);
            }
            return m.ToMesh("Sydney Tower");
        }

        // ---------- the Burj Khalifa ----------

        /// <summary>The Burj Khalifa's tip (the operator's figure, burjkhalifa.ae; SOM): 828 m, its spire over 200 m of it.</summary>
        public const float BurjTop = 828f;

        /// <summary>A slender steel spire from <paramref name="from"/> up to its tip at <paramref name="to"/> (part 0), with a
        /// warning light at the tip (part 1).</summary>
        public static Mesh Spire(float radius, float from, float to)
        {
            var m = new Builder(2);
            var steel = new Color(0.05f, 0.06f, 0.065f);
            float mid = from + (to - from) * 0.55f;
            m.Band(0, steel, 12, from, radius, mid, radius * 0.45f);
            m.Band(0, steel, 12, mid, radius * 0.45f, to - 1.2f, 0.1f);
            m.Cap(0, steel, 12, to - 1.2f, 0.1f, true);
            m.Band(1, new Color(1f, 0.25f, 0.2f) * 2.2f, 8, to - 1.2f, 0.3f, to, 0.05f);
            return m.ToMesh("Spire");
        }

        /// <summary>A simple solid for colliding with: a round prism (sides around), from y0 to y1.</summary>
        public static Mesh Prism(string name, float radius, float y0, float y1, int sides = 16)
        {
            var m = new Builder(1);
            m.Band(0, Color.black, sides, y0, radius, y1, radius);
            m.Cap(0, Color.black, sides, y0, radius, false);
            m.Cap(0, Color.black, sides, y1, radius, true);
            return m.ToMesh(name);
        }

        // ---------- building them ----------

        /// <summary>A mesh in parts (submeshes), flat-shaded faces with a color each.</summary>
        public sealed class Builder
        {
            readonly List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>(), rest = new List<Vector3>(), restN = new List<Vector3>();
            readonly List<Color> col = new List<Color>();
            readonly List<List<int>> parts = new List<List<int>>();

            public Builder(int partCount)
            {
                for (int i = 0; i < partCount; i++) parts.Add(new List<int>());
            }

            int Add(Vector3 p, Vector3 n, Color c)
            {
                pos.Add(p);
                nrm.Add(n);
                col.Add(c);
                rest.Add(new Vector3(p.x, p.z, p.y)); // z up, for the code skin
                restN.Add(new Vector3(n.x, n.z, n.y));
                return pos.Count - 1;
            }

            /// <summary>One flat face (its points in order round its edge), turned to face away from the shape's axis.</summary>
            public void Face(int part, Color c, params Vector3[] pts) => FaceToward(part, c, Vector3.zero, pts);

            /// <summary>One flat face turned toward <paramref name="away"/> (a cap: up or down; zero: away from the axis).
            /// (Its own name: as an overload of Face, C# picked it for plain faces and took their first point as the way.)</summary>
            public void FaceToward(int part, Color c, Vector3 away, params Vector3[] pts)
            {
                var n = Vector3.Cross(pts[1] - pts[0], pts[2] - pts[0]).normalized;
                var mid = Vector3.zero;
                foreach (var p in pts) mid += p;
                mid /= pts.Length;
                var outward = away != Vector3.zero ? away : new Vector3(mid.x, 0f, mid.z);
                if (Vector3.Dot(n, outward) < 0f) { System.Array.Reverse(pts); n = -n; }
                int a = Add(pts[0], n, c);
                for (int k = 1; k < pts.Length; k++) Add(pts[k], n, c);
                // Front faces in Unity: (a, b, c) with Cross(b - a, c - a) pointing at the viewer, as these now do.
                var into = parts[part];
                for (int k = 1; k + 1 < pts.Length; k++) { into.Add(a); into.Add(a + k); into.Add(a + k + 1); }
            }

            /// <summary>A ring of faces round the axis: from radius <paramref name="r0"/> at <paramref name="y0"/> to
            /// <paramref name="r1"/> at <paramref name="y1"/>.</summary>
            public void Band(int part, Color c, int sides, float y0, float r0, float y1, float r1)
            {
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides, b = (i + 1) * Mathf.PI * 2f / sides;
                    Vector3 At(float ang, float y, float rr) => new Vector3(Mathf.Cos(ang) * rr, y, Mathf.Sin(ang) * rr);
                    if (r1 < 0.001f) Face(part, c, At(a, y0, r0), At(b, y0, r0), At(a, y1, 0f));
                    else Face(part, c, At(a, y0, r0), At(b, y0, r0), At(b, y1, r1), At(a, y1, r1));
                }
            }

            /// <summary>A flat round cap, facing up or down.</summary>
            public void Cap(int part, Color c, int sides, float y, float r, bool up)
            {
                var pts = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    pts[i] = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                }
                FaceToward(part, c, up ? Vector3.up : Vector3.down, pts);
            }

            /// <summary>A thin straight line from <paramref name="a"/> to <paramref name="b"/>: two crossed ribbons, each
            /// seen from both sides.</summary>
            public void Ribbon(int part, Color c, Vector3 a, Vector3 b, float width)
            {
                var along = (b - a).normalized;
                var side = Vector3.Cross(along, Vector3.up);
                if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
                side = side.normalized * (width * 0.5f);
                var other = Vector3.Cross(along, side).normalized * (width * 0.5f);
                foreach (var s in new[] { side, other })
                {
                    var n = Vector3.Cross(s, along).normalized;
                    var into = parts[part];
                    foreach (var face in new[] { n, -n })
                    {
                        int i0 = Add(a - s, face, c), i1 = Add(a + s, face, c), i2 = Add(b + s, face, c), i3 = Add(b - s, face, c);
                        if (Vector3.Dot(Vector3.Cross(pos[i1] - pos[i0], pos[i2] - pos[i0]), face) > 0f)
                        { into.Add(i0); into.Add(i1); into.Add(i2); into.Add(i0); into.Add(i2); into.Add(i3); }
                        else
                        { into.Add(i0); into.Add(i2); into.Add(i1); into.Add(i0); into.Add(i3); into.Add(i2); }
                    }
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (pos.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(pos);
                mesh.SetNormals(nrm);
                mesh.SetColors(col);
                mesh.SetUVs(2, rest);
                mesh.SetUVs(3, restN);
                mesh.subMeshCount = parts.Count;
                for (int i = 0; i < parts.Count; i++) mesh.SetTriangles(parts[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
