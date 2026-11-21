using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RepoCity
{
    /// <summary>Builds the city's combined meshes and the activity texture the facade shader reads.</summary>
    public static class CityMeshes
    {
        public const int DaysShown = 364; // 52 weeks x 7 days; each wall shows 13 weeks

        /// <summary>One row per repo, one texel per day: level 0..4 stored as 0..255.</summary>
        public static Texture2D BuildActivityTexture(CityFile city)
        {
            int rows = city.repos.Length;
            var tex = new Texture2D(DaysShown, rows, TextureFormat.R8, false, true)
            {
                name = "RepoCity Activity",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            var data = new byte[DaysShown * rows];
            for (int r = 0; r < rows; r++)
            {
                var repo = city.repos[r];
                for (int d = 0; d < DaysShown; d++)
                    data[r * DaysShown + d] = (byte)Mathf.RoundToInt(repo.Level(d) * 63.75f);
            }
            tex.SetPixelData(data, 0);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>
        /// All buildings as one mesh. UV0 runs across each face (0..1 wide, 0..1 tall).
        /// UV1 = (repo index, face): faces 0-3 are walls (13 weeks each, front faces the center), 4 is the roof.
        /// Vertex color = district color; alpha 0 marks archived repos.
        /// </summary>
        public static Mesh BuildBuildings(CityFile city, CityLayout layout)
        {
            var b = new MeshBuilder();
            foreach (var lot in layout.lots)
            {
                var repo = city.repos[lot.repoIndex];
                var color = layout.wedges[lot.wedge].color;
                color.a = repo.archived ? 0f : 1f;
                var rot = Quaternion.Euler(0f, lot.yawDegrees, 0f);
                float h = lot.height, f = lot.footprint * 0.5f;
                Vector3 P(float x, float y, float z) => lot.position + rot * new Vector3(x, y, z);

                // Corners listed as bottom-left, bottom-right, top-right, top-left, seen from outside.
                b.Quad(P(f, 0, f), P(-f, 0, f), P(-f, h, f), P(f, h, f), rot * Vector3.forward, color, lot.repoIndex, 0);
                b.Quad(P(f, 0, -f), P(f, 0, f), P(f, h, f), P(f, h, -f), rot * Vector3.right, color, lot.repoIndex, 1);
                b.Quad(P(-f, 0, -f), P(f, 0, -f), P(f, h, -f), P(-f, h, -f), rot * Vector3.back, color, lot.repoIndex, 2);
                b.Quad(P(-f, 0, f), P(-f, 0, -f), P(-f, h, -f), P(-f, h, f), rot * Vector3.left, color, lot.repoIndex, 3);
                b.Quad(P(-f, h, -f), P(f, h, -f), P(f, h, f), P(-f, h, f), Vector3.up, color, lot.repoIndex, 4);
            }
            return b.ToMesh("RepoCity Buildings");
        }

        /// <summary>Ring roads and avenues. UV0.x runs across the road (0..1), UV0.y along it in meters / 10.</summary>
        public static Mesh BuildRoads(CityLayout layout, LayoutSettings s)
        {
            var b = new MeshBuilder();
            const float y = 0.03f;
            var white = Color.white;

            foreach (var road in layout.RingRoads())
            {
                float mid = (road.inner + road.outer) * 0.5f;
                int segments = Mathf.Clamp(Mathf.CeilToInt(2f * Mathf.PI * mid / 6f), 48, 1024);
                for (int i = 0; i < segments; i++)
                {
                    float a0 = 2f * Mathf.PI * i / segments, a1 = 2f * Mathf.PI * (i + 1) / segments;
                    var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                    var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                    float v0 = mid * a0 / 10f, v1 = mid * a1 / 10f;
                    b.FlatQuad(d0 * road.inner + Vector3.up * y, d0 * road.outer + Vector3.up * y,
                               d1 * road.outer + Vector3.up * y, d1 * road.inner + Vector3.up * y,
                               new Vector2(0, v0), new Vector2(1, v0), new Vector2(1, v1), new Vector2(0, v1), white);
                }
            }

            float hw = s.avenueWidth * 0.5f;
            foreach (var w in layout.wedges)
            {
                var dir = new Vector3(Mathf.Cos(w.startRad), 0f, Mathf.Sin(w.startRad));
                var side = new Vector3(-dir.z, 0f, dir.x) * hw;
                // Avenue segments between ring roads, so they don't overlap the rings.
                foreach (var ring in layout.rings)
                    AvenueSegment(b, dir, side, ring.roadOuter, ring.bandOuter, y + 0.005f, white);
            }
            return b.ToMesh("RepoCity Roads");
        }

        static void AvenueSegment(MeshBuilder b, Vector3 dir, Vector3 side, float r0, float r1, float y, Color c)
        {
            if (r1 - r0 < 0.5f) return;
            var up = Vector3.up * y;
            b.FlatQuad(dir * r0 - side + up, dir * r0 + side + up, dir * r1 + side + up, dir * r1 - side + up,
                       new Vector2(0, r0 / 10f), new Vector2(1, r0 / 10f), new Vector2(1, r1 / 10f), new Vector2(0, r1 / 10f), c);
        }

        /// <summary>A ground disc under the whole city, with the plaza at the center.</summary>
        public static Mesh BuildGround(CityLayout layout, float margin = 400f)
        {
            var b = new MeshBuilder();
            float radius = layout.outerRadius + margin;
            const int segments = 128;
            for (int i = 0; i < segments; i++)
            {
                float a0 = 2f * Mathf.PI * i / segments, a1 = 2f * Mathf.PI * (i + 1) / segments;
                var p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius;
                var p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius;
                b.FlatTriangle(Vector3.zero, p0, p1, Color.white);
            }
            return b.ToMesh("RepoCity Ground");
        }

        /// <summary>Collects vertices; fixes triangle winding so every face points the way it should.</summary>
        class MeshBuilder
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<Vector2> uv0 = new List<Vector2>();
            readonly List<Vector2> uv1 = new List<Vector2>();
            readonly List<Color> colors = new List<Color>();
            readonly List<int> tris = new List<int>();

            public void Quad(Vector3 bl, Vector3 br, Vector3 tr, Vector3 tl, Vector3 normal, Color c, int repo, int face)
            {
                int i = verts.Count;
                verts.Add(bl); verts.Add(br); verts.Add(tr); verts.Add(tl);
                for (int k = 0; k < 4; k++) { normals.Add(normal); colors.Add(c); uv1.Add(new Vector2(repo, face)); }
                uv0.Add(new Vector2(0, 0)); uv0.Add(new Vector2(1, 0)); uv0.Add(new Vector2(1, 1)); uv0.Add(new Vector2(0, 1));
                AddTriangle(i, i + 3, i + 2, normal);
                AddTriangle(i, i + 2, i + 1, normal);
            }

            public void FlatQuad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
                                 Vector2 t0, Vector2 t1, Vector2 t2, Vector2 t3, Color c)
            {
                int i = verts.Count;
                verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
                uv0.Add(t0); uv0.Add(t1); uv0.Add(t2); uv0.Add(t3);
                for (int k = 0; k < 4; k++) { normals.Add(Vector3.up); colors.Add(c); uv1.Add(Vector2.zero); }
                AddTriangle(i, i + 1, i + 2, Vector3.up);
                AddTriangle(i, i + 2, i + 3, Vector3.up);
            }

            public void FlatTriangle(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                for (int k = 0; k < 3; k++) { normals.Add(Vector3.up); colors.Add(color); uv1.Add(Vector2.zero); uv0.Add(new Vector2(verts[i + k].x, verts[i + k].z)); }
                AddTriangle(i, i + 1, i + 2, Vector3.up);
            }

            // Unity draws a triangle's front where its corners run clockwise, which makes
            // cross(b - a, c - a) point toward the viewer. Flip any triangle that faces away.
            void AddTriangle(int a, int b, int c, Vector3 wanted)
            {
                var n = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
                if (Vector3.Dot(n, wanted) < 0f) { tris.Add(a); tris.Add(c); tris.Add(b); }
                else { tris.Add(a); tris.Add(b); tris.Add(c); }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uv0);
                mesh.SetUVs(1, uv1);
                mesh.SetColors(colors);
                mesh.SetTriangles(tris, 0, true);
                return mesh;
            }
        }
    }
}
