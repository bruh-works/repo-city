using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    /// <summary>One glowing door per building, on the wall that faces the city center.</summary>
    public static class CityDoors
    {
        public const float Width = 2.4f;
        public const float Height = 3.2f;

        public struct Door
        {
            public int repoIndex;
            public Vector3 position;   // on the ground, at the middle of the doorway
            public Vector3 outward;    // points away from the building
        }

        public static List<Door> Compute(CityLayout layout)
        {
            var doors = new List<Door>(layout.lots.Count);
            foreach (var lot in layout.lots)
            {
                var outward = Quaternion.Euler(0f, lot.yawDegrees, 0f) * Vector3.forward;
                doors.Add(new Door
                {
                    repoIndex = lot.repoIndex,
                    position = lot.position + outward * (lot.footprint * 0.5f),
                    outward = outward,
                });
            }
            return doors;
        }

        /// <summary>Door frames and dark doorways, in each district's color (HDR, so they bloom).</summary>
        public static Mesh BuildMesh(CityLayout layout, List<Door> doors)
        {
            var kit = new MeshKit();
            var dark = new Color(0.01f, 0.015f, 0.02f);
            for (int i = 0; i < doors.Count; i++)
            {
                var d = doors[i];
                var color = layout.wedges[layout.lots[i].wedge].color.linear * 2.4f;
                color.a = 1f;
                var rot = Quaternion.LookRotation(d.outward, Vector3.up);
                var basePos = d.position + d.outward * 0.04f;
                float w = Width, h = Height, t = 0.16f;

                kit.Box(basePos + Vector3.up * (h * 0.5f), new Vector3(w, h, 0.02f), rot, dark);
                kit.Box(basePos + Vector3.up * (h + t * 0.5f) + d.outward * 0.03f, new Vector3(w + 2 * t, t, 0.08f), rot, color);
                kit.Box(basePos + rot * new Vector3(-(w + t) * 0.5f, h * 0.5f, 0f) + d.outward * 0.03f, new Vector3(t, h, 0.08f), rot, color);
                kit.Box(basePos + rot * new Vector3((w + t) * 0.5f, h * 0.5f, 0f) + d.outward * 0.03f, new Vector3(t, h, 0.08f), rot, color);
                // A short glowing strip on the ground leading to the door.
                kit.Box(d.position + d.outward * 1.6f + Vector3.up * 0.04f, new Vector3(w * 0.7f, 0.03f, 2.4f), rot, color * 0.6f);
            }
            return kit.ToMesh("RepoCity Doors");
        }

        /// <summary>Index into <paramref name="doors"/> of the closest door within reach, or -1.</summary>
        public static int Nearest(List<Door> doors, Vector3 position, float reach)
        {
            int best = -1;
            float bestSqr = reach * reach;
            for (int i = 0; i < doors.Count; i++)
            {
                var delta = doors[i].position - position;
                delta.y = 0f;
                float sqr = delta.sqrMagnitude;
                if (sqr < bestSqr) { bestSqr = sqr; best = i; }
            }
            return best;
        }
    }
}
