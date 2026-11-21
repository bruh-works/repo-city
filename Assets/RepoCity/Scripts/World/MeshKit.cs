using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RepoCity
{
    /// <summary>Small mesh builder for doors, interiors and props: colored quads and boxes, winding fixed automatically.</summary>
    public class MeshKit
    {
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> tris = new List<int>();

        public int VertexCount => verts.Count;

        /// <summary>A quad from four corners in order around its edge, facing <paramref name="normal"/>.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color color)
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
            for (int k = 0; k < 4; k++) { normals.Add(normal); colors.Add(color); }
            Triangle(i, i + 1, i + 2, normal);
            Triangle(i, i + 2, i + 3, normal);
        }

        /// <summary>An axis-aligned box (before <paramref name="rotation"/>) around <paramref name="center"/>.</summary>
        public void Box(Vector3 center, Vector3 size, Quaternion rotation, Color color)
        {
            var h = size * 0.5f;
            Vector3 P(float x, float y, float z) => center + rotation * new Vector3(x * h.x, y * h.y, z * h.z);
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), rotation * Vector3.forward, color);
            Quad(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), rotation * Vector3.back, color);
            Quad(P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), rotation * Vector3.right, color);
            Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), rotation * Vector3.left, color);
            Quad(P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), rotation * Vector3.up, color);
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), rotation * Vector3.down, color);
        }

        public void Box(Vector3 center, Vector3 size, Color color) => Box(center, size, Quaternion.identity, color);

        // Unity draws a triangle's front where its corners run clockwise, which makes
        // cross(b - a, c - a) point toward the viewer. Flip any triangle that faces away.
        void Triangle(int a, int b, int c, Vector3 wanted)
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
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0, true);
            return mesh;
        }

        /// <summary>Adds the mesh to a new child object with the given material.</summary>
        public GameObject Spawn(string name, Transform parent, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = ToMesh(name);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }
    }
}
