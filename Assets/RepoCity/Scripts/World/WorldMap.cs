using System;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// The world outline for in-game maps: Natural Earth 1:110m coastlines and land borders (public domain,
    /// github.com/nvkelso/natural-earth-vector), baked into Data/world.json by Tools/bake.
    /// Maps are flat (longitude across, latitude up), centered on (0, 0), and leave out Antarctica.
    /// </summary>
    public static class WorldMap
    {
        public const float LatMin = -58f, LatMax = 84f;

#pragma warning disable 0649 // filled in by JsonUtility
        [Serializable]
        class WorldFile
        {
            public string source;
            public float[] points; // lon, lat, lon, lat, ...
            public int[] starts;   // where each line starts, counted in points
        }
#pragma warning restore 0649

        static float[] points;
        static int[] starts;

        public static bool Loaded => points != null && points.Length > 0 && starts != null;

        public static void Load(TextAsset json)
        {
            if (json == null) return;
            var file = JsonUtility.FromJson<WorldFile>(json.text);
            points = file?.points;
            starts = file?.starts;
        }

        /// <summary>The map's height for a given width.</summary>
        public static float Height(float width) => (LatMax - LatMin) * width / 360f;

        /// <summary>A place on a map <paramref name="width"/> wide, centered on (0, 0): x is east, y is north.</summary>
        public static Vector2 Project(float lat, float lon, float width)
        {
            float k = width / 360f;
            return new Vector2(lon * k, (Mathf.Clamp(lat, LatMin, LatMax) - (LatMin + LatMax) * 0.5f) * k);
        }

        /// <summary>
        /// Adds the outline, and a faint grid every 30 degrees, as thin ribbons in the kit's XY plane around
        /// <paramref name="center"/>, facing -Z.
        /// </summary>
        public static void AddOutline(MeshKit kit, Vector3 center, float width, float lineWidth, Color line, Color grid)
        {
            float h = Height(width);
            for (int lon = -180; lon <= 180; lon += 30)
                Segment(kit, center, new Vector2(lon * width / 360f, -h / 2), new Vector2(lon * width / 360f, h / 2), lineWidth * 0.6f, grid);
            for (int lat = -30; lat <= 60; lat += 30)
                Segment(kit, center, Project(lat, -180f, width), Project(lat, 180f, width), lineWidth * 0.6f, grid);
            if (!Loaded) return;

            for (int s = 0; s < starts.Length; s++)
            {
                int from = starts[s], to = s + 1 < starts.Length ? starts[s + 1] : points.Length / 2;
                for (int i = from; i + 1 < to; i++)
                {
                    float lon0 = points[2 * i], lat0 = points[2 * i + 1], lon1 = points[2 * i + 2], lat1 = points[2 * i + 3];
                    if (lat0 < LatMin || lat1 < LatMin || Mathf.Abs(lon1 - lon0) > 180f) continue; // Antarctica, date line
                    Segment(kit, center, Project(lat0, lon0, width), Project(lat1, lon1, width), lineWidth, line);
                }
            }
        }

        static void Segment(MeshKit kit, Vector3 c, Vector2 a, Vector2 b, float w, Color color)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-10f) return;
            var along = d.normalized * (w * 0.5f);   // overlap the joints a little so lines don't break up
            var side = new Vector2(-along.y, along.x);
            Vector3 P(Vector2 p) => c + new Vector3(p.x, p.y, 0f);
            kit.Quad(P(a - along + side), P(b + along + side), P(b + along - side), P(a - along - side), Vector3.back, color);
        }
    }
}
