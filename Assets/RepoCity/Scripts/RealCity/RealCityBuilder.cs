using System;
using System.Collections.Generic;
using Mapbox.VectorTile;
using Mapbox.VectorTile.Geometry;
using UnityEngine;
using UnityEngine.Rendering;

namespace RepoCity
{
    /// <summary>A real building: footprint rings in local meters (x east, y north), the outline first, then courtyards.</summary>
    public class RealBuilding
    {
        public readonly List<Vector2[]> rings = new List<Vector2[]>();
        public readonly List<bool[]> cut = new List<bool[]>(); // per edge: true where a tile edge cut the shape (no wall)
        public float bottom, top, area;
        public Vector2 center;
        public int tile;
        public int repo = -1; // a repo placed in this city that has taken the building as its tower
        public Color tint = new Color(0.12f, 0.35f, 0.2f);
        public int doorEdge = -1; // a tower's door: the outline edge it's on, and the open ground in front of it (m)
        public float doorClear;
        public string shape;      // a landmark built to its own shape (RealCity.Shapes), not as its footprint's box
        public float shapeSize;   // the shape's own measure (Sydney Tower: its turret's radius)
        public float crownTop = -1f; // a tower's beam and label go over this height, at crownAt, not over its own roof
        public Vector2 crownAt;
        public float filledFrom = -1f; // a part that floated, filled in down to its bottom (RealSupport): where the map had it start
    }

    public class RealLine { public Vector2[] points; public float width, lift; public int tile; }

    /// <summary>A named point of interest from a tile's poi layer (OpenMapTiles): its names, what it is and where.</summary>
    public class RealPoi
    {
        public string local, en, intl; // name (local script), name:en, name_int (Latin)
        public string cls, sub;        // OpenMapTiles class and subclass: "monument"/"memorial", "office"/"government"
        public int rank;               // its place among the named points in its patch of the map (1 first)
        public Vector2 at;             // local meters
    }

    /// <summary>A named street (OpenMapTiles transportation_name): its real name, how big a road it is, its line.</summary>
    public class RealStreetName
    {
        public string name;
        public int rank;    // 0 motorway, 1 trunk, 2 primary, 3 secondary, 4 tertiary, 5 minor
        public float width; // the road's width in meters
        public Vector2[] points;
        public int tile;
    }

    public class RealArea { public readonly List<Vector2[]> rings = new List<Vector2[]>(); public Color color; public float lift; public int tile; }

    /// <summary>Web Mercator tile coordinates to local meters around a city's center (accurate to a few cm over a few km).</summary>
    public class RealProjection
    {
        readonly double gx0, gy0, metersPerTile;
        readonly int zoom;

        public RealProjection(double lat, double lon, int zoom)
        {
            this.zoom = zoom;
            (gx0, gy0) = Global(lat, lon);
            metersPerTile = 40075016.686 * Math.Cos(lat * Math.PI / 180.0) / (1 << zoom);
        }

        (double, double) Global(double lat, double lon)
        {
            double n = 1 << zoom, r = lat * Math.PI / 180.0;
            return ((lon + 180.0) / 360.0 * n, (1.0 - Math.Log(Math.Tan(r) + 1.0 / Math.Cos(r)) / Math.PI) / 2.0 * n);
        }

        public Vector2 FromTile(int tx, int ty, double px, double py, double extent) =>
            new Vector2((float)((tx + px / extent - gx0) * metersPerTile), (float)(-(ty + py / extent - gy0) * metersPerTile));

        public Vector2 FromLatLon(double lat, double lon)
        {
            var (gx, gy) = Global(lat, lon);
            return new Vector2((float)((gx - gx0) * metersPerTile), (float)(-(gy - gy0) * metersPerTile));
        }
    }

    /// <summary>
    /// Reads OpenStreetMap vector tiles (OpenMapTiles schema: building, transportation, water, park, landcover)
    /// and turns them into meshes: extruded buildings at their real heights, road ribbons, water and green areas.
    /// </summary>
    public static class RealCityBuilder
    {
        public static readonly Color WaterColor = new Color(0.0f, 0.035f, 0.06f);
        public static readonly Color GreenColor = new Color(0.006f, 0.03f, 0.014f);

        static readonly Dictionary<string, (float width, int order)> Roads = new Dictionary<string, (float, int)>
        {
            { "motorway", (16f, 8) }, { "trunk", (14f, 7) }, { "primary", (12f, 6) }, { "secondary", (10f, 5) },
            { "tertiary", (9f, 4) }, { "minor", (7f, 3) }, { "busway", (6f, 3) }, { "service", (4.5f, 2) },
            { "raceway", (6f, 2) }, { "track", (3f, 1) }, { "path", (2f, 0) },
        };

        // ---------- reading ----------

        public static void Read(byte[] data, int tile, int tx, int ty, RealProjection proj,
                                List<RealBuilding> buildings, List<RealLine> roads, List<RealArea> areas, List<RealStreetName> streetNames,
                                List<RealPoi> pois = null, HashSet<string> allNames = null)
        {
            var vt = new VectorTile(data, false);
            var names = new HashSet<string>(vt.LayerNames());
            if (pois != null && names.Contains("poi")) ReadPois(vt.GetLayer("poi"), tx, ty, proj, pois);
            if (allNames != null)
                foreach (var layerName in new[] { "poi", "park", "transportation_name" })
                    if (names.Contains(layerName)) CollectNames(vt.GetLayer(layerName), allNames);
            if (names.Contains("building")) ReadBuildings(vt.GetLayer("building"), tile, tx, ty, proj, buildings);
            if (names.Contains("transportation")) ReadRoads(vt.GetLayer("transportation"), tile, tx, ty, proj, roads);
            if (names.Contains("transportation_name")) ReadStreetNames(vt.GetLayer("transportation_name"), tile, tx, ty, proj, streetNames);
            if (names.Contains("water")) ReadAreas(vt.GetLayer("water"), f => true, WaterColor, 0.02f, tile, tx, ty, proj, areas);
            if (names.Contains("park")) ReadAreas(vt.GetLayer("park"), f => true, GreenColor, 0.012f, tile, tx, ty, proj, areas);
            if (names.Contains("landcover"))
                ReadAreas(vt.GetLayer("landcover"), f => Prop(f, "class") is string c && (c == "grass" || c == "wood"), GreenColor, 0.01f, tile, tx, ty, proj, areas);
        }

        // A feature's property, or null. (VectorTileFeature.GetValue throws on keys the layer lacks.)
        static object Prop(VectorTileFeature f, string key)
        {
            var layer = f.Layer;
            for (int i = 0; i + 1 < f.Tags.Count; i += 2)
                if (layer.Keys[f.Tags[i]] == key) return layer.Values[f.Tags[i + 1]];
            return null;
        }

        static float Number(object v, float fallback)
        {
            try { return v == null ? fallback : Convert.ToSingle(v, System.Globalization.CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        static void ReadBuildings(VectorTileLayer layer, int tile, int tx, int ty, RealProjection proj, List<RealBuilding> list)
        {
            double extent = layer.Extent;
            for (int i = 0; i < layer.FeatureCount(); i++)
            {
                var f = layer.GetFeature(i, 0);
                if (f.GeometryType != GeomType.POLYGON) continue;
                // An outline the map draws as its parts instead (hide_3d) isn't drawn; it's kept apart (Outlines), to tell
                // which parts make up one building (RealCity's landmarks in their own shape).
                bool hidden = Prop(f, "hide_3d") is bool hide && hide;
                float top = Number(Prop(f, "render_height"), 6f), bottom = Number(Prop(f, "render_min_height"), 0f);
                if (top - bottom < 2f) top = bottom + 3f;
                foreach (var poly in Polygons(f.Geometry<long>(0)))
                {
                    var b = new RealBuilding { bottom = bottom, top = top, tile = tile };
                    for (int r = 0; r < poly.Count; r++) AddRing(b.rings, b.cut, poly[r], r == 0, extent, tx, ty, proj);
                    if (b.rings.Count == 0) continue;
                    b.area = Mathf.Abs(SignedArea(b.rings[0]));
                    if (b.area < 6f) continue;
                    b.center = Centroid(b.rings[0]);
                    (hidden ? Outlines : list).Add(b);
                }
            }
        }

        static void ReadRoads(VectorTileLayer layer, int tile, int tx, int ty, RealProjection proj, List<RealLine> list)
        {
            double extent = layer.Extent;
            for (int i = 0; i < layer.FeatureCount(); i++)
            {
                var f = layer.GetFeature(i, 0);
                if (f.GeometryType != GeomType.LINESTRING) continue;
                if (!(Prop(f, "class") is string cls) || !Roads.TryGetValue(cls, out var kind)) continue;
                if (Prop(f, "brunnel") is string brunnel && brunnel == "tunnel") continue;
                foreach (var line in f.Geometry<long>(0))
                {
                    if (line.Count < 2) continue;
                    var pts = new Vector2[line.Count];
                    for (int k = 0; k < line.Count; k++) pts[k] = proj.FromTile(tx, ty, line[k].X, line[k].Y, extent);
                    list.Add(new RealLine { points = pts, width = kind.width, lift = 0.03f + kind.order * 0.004f, tile = tile });
                }
            }
        }

        // Street names: the roads people drive and walk (not service lanes or paths), in Latin letters where the map has them.
        static readonly string[] StreetClasses = { "motorway", "trunk", "primary", "secondary", "tertiary", "minor" };

        static void ReadStreetNames(VectorTileLayer layer, int tile, int tx, int ty, RealProjection proj, List<RealStreetName> list)
        {
            double extent = layer.Extent;
            for (int i = 0; i < layer.FeatureCount(); i++)
            {
                var f = layer.GetFeature(i, 0);
                if (f.GeometryType != GeomType.LINESTRING) continue;
                if (!(Prop(f, "class") is string cls)) continue;
                int rank = Array.IndexOf(StreetClasses, cls);
                if (rank < 0) continue;
                string name = (Prop(f, "name:latin") ?? Prop(f, "name_en") ?? Prop(f, "name")) as string;
                if (string.IsNullOrWhiteSpace(name) || RightToLeft(name)) continue;
                float width = Roads.TryGetValue(cls, out var kind) ? kind.width : 8f;
                foreach (var line in f.Geometry<long>(0))
                {
                    if (line.Count < 2) continue;
                    var pts = new Vector2[line.Count];
                    for (int k = 0; k < line.Count; k++) pts[k] = proj.FromTile(tx, ty, line[k].X, line[k].Y, extent);
                    list.Add(new RealStreetName { name = name.Trim(), rank = rank, width = width, points = pts, tile = tile });
                }
            }
        }

        // Named points of interest (the poi layer), each where its tile puts it: points in a tile's buffer belong to the
        // next tile, or to no tile of this city (the Capitol, just past Washington's edge).
        static void ReadPois(VectorTileLayer layer, int tx, int ty, RealProjection proj, List<RealPoi> list)
        {
            double extent = layer.Extent;
            for (int i = 0; i < layer.FeatureCount(); i++)
            {
                var f = layer.GetFeature(i, 0);
                if (f.GeometryType != GeomType.POINT || !(Prop(f, "class") is string cls)) continue;
                var geometry = f.Geometry<long>(0);
                if (geometry.Count == 0 || geometry[0].Count == 0) continue;
                var p = geometry[0][0];
                if (p.X < 0 || p.Y < 0 || p.X >= extent || p.Y >= extent) continue;
                // name_en falls back to the local name when the map has no English one: only a different name_en is English.
                string local = Prop(f, "name") as string;
                string en = Prop(f, "name:en") as string ?? (Prop(f, "name_en") is string ne && ne != local ? ne : null);
                list.Add(new RealPoi
                {
                    local = local,
                    en = en,
                    intl = Prop(f, "name_int") as string,
                    cls = cls,
                    sub = Prop(f, "subclass") as string,
                    rank = Mathf.RoundToInt(Number(Prop(f, "rank"), 40f)),
                    at = proj.FromTile(tx, ty, p.X, p.Y, extent),
                });
            }
        }

        // Every name in a layer, lower case (to count how many other names on the map mention a landmark).
        static void CollectNames(VectorTileLayer layer, HashSet<string> into)
        {
            for (int i = 0; i < layer.FeatureCount(); i++)
            {
                var f = layer.GetFeature(i, 0);
                if (Prop(f, "name") is string n && n.Length > 0) into.Add(n.ToLowerInvariant());
                if (Prop(f, "name:en") is string e && e.Length > 0) into.Add(e.ToLowerInvariant());
            }
        }

        // Arabic or Hebrew: Unity's text can't join those letters or run them right to left, so such a name (one the
        // map has in no Latin spelling) is left off rather than drawn broken.
        public static bool RightToLeft(string s)
        {
            foreach (char c in s)
                if ((c >= '֐' && c <= 'ࣿ') || (c >= 'יִ' && c <= '﷿') || (c >= 'ﹰ' && c <= '﻿')) return true;
            return false;
        }

        static readonly Dictionary<string, string> SignWords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Street", "ST" }, { "Avenue", "AVE" }, { "Road", "RD" }, { "Boulevard", "BLVD" }, { "Drive", "DR" },
            { "Lane", "LN" }, { "Place", "PL" }, { "Court", "CT" }, { "Crescent", "CRES" }, { "Terrace", "TER" },
            { "Parkway", "PKWY" }, { "Highway", "HWY" }, { "Expressway", "EXPY" }, { "Square", "SQ" }, { "Circle", "CIR" },
            { "Way", "WAY" }, { "Trail", "TRL" }, { "Gardens", "GDNS" }, { "Park", "PK" },
            { "West", "W" }, { "East", "E" }, { "North", "N" }, { "South", "S" },
        };

        /// <summary>A street's name as a street sign shows it: capitals, with Street, Avenue, West and the like shortened.</summary>
        public static string SignName(string name)
        {
            var words = name.Split(' ');
            for (int i = 1; i < words.Length; i++) // never the first word: "West Street" stays WEST ST
                if (SignWords.TryGetValue(words[i], out var shortWord)) words[i] = shortWord;
            return string.Join(" ", words).ToUpperInvariant();
        }

        static void ReadAreas(VectorTileLayer layer, Func<VectorTileFeature, bool> keep, Color color, float lift,
                              int tile, int tx, int ty, RealProjection proj, List<RealArea> list)
        {
            double extent = layer.Extent;
            for (int i = 0; i < layer.FeatureCount(); i++)
            {
                var f = layer.GetFeature(i, 0);
                if (f.GeometryType != GeomType.POLYGON || !keep(f)) continue;
                foreach (var poly in Polygons(f.Geometry<long>(0)))
                {
                    var a = new RealArea { color = color, lift = lift, tile = tile };
                    var cuts = new List<bool[]>();
                    for (int r = 0; r < poly.Count; r++) AddRing(a.rings, cuts, poly[r], r == 0, extent, tx, ty, proj);
                    if (a.rings.Count > 0) list.Add(a);
                }
            }
        }

        // Group a feature's rings into polygons: the rings turning the way the biggest one turns are outlines;
        // the others are holes, each given to the outline that contains it. (Clipping can reorder rings.)
        static List<List<List<Point2d<long>>>> Polygons(List<List<Point2d<long>>> rings)
        {
            var outers = new List<List<List<Point2d<long>>>>();
            if (rings == null || rings.Count == 0) return outers;
            double biggest = 0;
            foreach (var r in rings) { double a = TileArea(r); if (Math.Abs(a) > Math.Abs(biggest)) biggest = a; }
            if (biggest == 0) return outers;
            var holes = new List<List<Point2d<long>>>();
            foreach (var r in rings)
            {
                if (r.Count < 3) continue;
                double a = TileArea(r);
                if (a == 0) continue;
                if (Math.Sign(a) == Math.Sign(biggest)) outers.Add(new List<List<Point2d<long>>> { r });
                else holes.Add(r);
            }
            foreach (var h in holes)
                foreach (var o in outers)
                    if (Inside(o[0], h[0].X, h[0].Y)) { o.Add(h); break; }
            return outers;
        }

        static double TileArea(List<Point2d<long>> r)
        {
            double s = 0;
            for (int i = 0, j = r.Count - 1; i < r.Count; j = i++) s += (double)r[j].X * r[i].Y - (double)r[i].X * r[j].Y;
            return s * 0.5;
        }

        static bool Inside(List<Point2d<long>> ring, long x, long y)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                var a = ring[i]; var b = ring[j];
                if ((a.Y > y) != (b.Y > y) && x < (double)(b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        // Adds a ring in local meters, turning counter-clockwise for an outline and clockwise for a hole, and marks the
        // edges that run along the tile's edge (where the tile cut a bigger shape: no wall belongs there).
        static void AddRing(List<Vector2[]> rings, List<bool[]> cuts, List<Point2d<long>> ring, bool outline,
                            double extent, int tx, int ty, RealProjection proj)
        {
            int n = ring.Count;
            if (n > 1 && ring[0].X == ring[n - 1].X && ring[0].Y == ring[n - 1].Y) n--; // drop a closing point
            if (n < 3) return;
            var pts = new Vector2[n];
            var tilePts = new Point2d<long>[n];
            for (int i = 0; i < n; i++) { tilePts[i] = ring[i]; pts[i] = proj.FromTile(tx, ty, ring[i].X, ring[i].Y, extent); }
            bool ccw = SignedArea(pts) > 0f;
            if (ccw != outline) { Array.Reverse(pts); Array.Reverse(tilePts); }
            long e = (long)extent;
            var cut = new bool[n];
            for (int i = 0; i < n; i++)
            {
                var a = tilePts[i]; var b = tilePts[(i + 1) % n];
                cut[i] = (a.X <= 0 && b.X <= 0) || (a.X >= e && b.X >= e) || (a.Y <= 0 && b.Y <= 0) || (a.Y >= e && b.Y >= e);
            }
            rings.Add(pts);
            cuts.Add(cut);
        }

        public static float SignedArea(Vector2[] p)
        {
            float s = 0f;
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++) s += p[j].x * p[i].y - p[i].x * p[j].y;
            return s * 0.5f;
        }

        static Vector2 Centroid(Vector2[] p)
        {
            var c = Vector2.zero;
            foreach (var v in p) c += v;
            return c / p.Length;
        }

        // ---------- meshes ----------

        class Buffers
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Color> c = new List<Color>();
            public readonly List<Vector2> uv0 = new List<Vector2>();
            public readonly List<Vector2> uv1 = new List<Vector2>();
            public readonly List<int> t = new List<int>();

            public int Add(Vector3 pos, Vector3 normal, Color color, Vector2 a, Vector2 b)
            {
                v.Add(pos); n.Add(normal); c.Add(color); uv0.Add(a); uv1.Add(b);
                return v.Count - 1;
            }

            // Front faces where cross(b - a, c - a) points at the viewer (see MeshKit); flip the ones that face away.
            public void Tri(int a, int b, int d, Vector3 wanted)
            {
                if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[d] - v[a]), wanted) < 0f) { t.Add(a); t.Add(d); t.Add(b); }
                else { t.Add(a); t.Add(b); t.Add(d); }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetColors(c); mesh.SetUVs(0, uv0); mesh.SetUVs(1, uv1);
                mesh.SetTriangles(t, 0, true);
                return mesh;
            }
        }

        /// <summary>Walls and roofs for these buildings, for the RealFacade shader.</summary>
        /// <summary>The outlines the last tiles read had but don't draw (hide_3d: the building is drawn as its parts).
        /// RealCity clears it before each city.</summary>
        public static readonly List<RealBuilding> Outlines = new List<RealBuilding>();

        public static Mesh BuildingMesh(IEnumerable<RealBuilding> buildings, string name)
        {
            var m = new Buffers();
            foreach (var b in buildings)
            {
                if (b.shape != null && b.shape != "Burj Khalifa") continue; // built to its own shape (RealCity.Shapes; the Burj is its parts)
                // A repo's tower carries its repo index (plus a half) as its seed, so the map's search filter can find it
                // (RealFacade); any other building, a random seed below 1.
                float seed = b.repo >= 0 ? b.repo + 0.5f : Mathf.Repeat(Mathf.Sin(b.center.x * 12.9898f + b.center.y * 78.233f) * 43758.5453f, 1f);
                var color = new Color(b.tint.r, b.tint.g, b.tint.b, b.repo >= 0 ? 1f : 0f);
                for (int r = 0; r < b.rings.Count; r++)
                {
                    var ring = b.rings[r];
                    var cut = b.cut[r];
                    float along = 0f;
                    for (int i = 0; i < ring.Length; i++)
                    {
                        var p = ring[i]; var q = ring[(i + 1) % ring.Length];
                        float len = (q - p).magnitude;
                        if (cut[i] || len < 0.05f) { along += len; continue; }
                        var d = (q - p) / len;
                        var normal = new Vector3(d.y, 0f, -d.x); // the right side: the solid is on the left of every edge
                        float u0 = along / 3.2f, u1 = (along + len) / 3.2f;
                        var ids = new Vector2(seed, b.top);
                        // A part that floated, filled in (RealSupport): its walls from where the map had it start, and under
                        // that, down to its new bottom, 4 cm in, so where a lower part's wall stands in the same plane that
                        // one shows instead of the two fighting.
                        float from = b.filledFrom > b.bottom + 0.01f ? b.filledFrom : b.bottom;
                        if (from > b.bottom)
                        {
                            var inset = new Vector2(normal.x, normal.z) * 0.04f;
                            Wall(m, p - inset, q - inset, b.bottom, from, normal, color, u0, u1, ids);
                        }
                        Wall(m, p, q, from, b.top, normal, color, u0, u1, ids);
                        along += len;
                    }
                }
                Flat(m, b.rings, b.top, color, new Vector2(seed, -1f), 6f);
            }
            return m.ToMesh(name);
        }

        // One wall of a building, from p to q (its solid on the left), between two heights; its windows' rows by height.
        static void Wall(Buffers m, Vector2 p, Vector2 q, float bottom, float top, Vector3 normal, Color color, float u0, float u1, Vector2 ids)
        {
            float v0 = bottom / 3.4f, v1 = top / 3.4f;
            int a0 = m.Add(new Vector3(p.x, bottom, p.y), normal, color, new Vector2(u0, v0), ids);
            int a1 = m.Add(new Vector3(q.x, bottom, q.y), normal, color, new Vector2(u1, v0), ids);
            int a2 = m.Add(new Vector3(q.x, top, q.y), normal, color, new Vector2(u1, v1), ids);
            int a3 = m.Add(new Vector3(p.x, top, p.y), normal, color, new Vector2(u0, v1), ids);
            m.Tri(a0, a1, a2, normal);
            m.Tri(a0, a2, a3, normal);
        }

        /// <summary>Roads as flat ribbons for the Road shader (UV.x across, UV.y along in meters / 10).</summary>
        public static Mesh RoadMesh(IEnumerable<RealLine> lines, string name)
        {
            var m = new Buffers();
            foreach (var line in lines)
            {
                float along = 0f, half = line.width * 0.5f;
                for (int i = 0; i + 1 < line.points.Length; i++)
                {
                    var p = line.points[i]; var q = line.points[i + 1];
                    float len = (q - p).magnitude;
                    if (len < 0.01f) continue;
                    var d = (q - p) / len;
                    var side = new Vector2(-d.y, d.x) * half;
                    var over = d * Mathf.Min(half * 0.5f, 2f); // overlap the joints so corners don't gap
                    Vector3 P(Vector2 v) => new Vector3(v.x, line.lift, v.y);
                    int a0 = m.Add(P(p - over - side), Vector3.up, Color.white, new Vector2(0f, (along - over.magnitude) / 10f), Vector2.zero);
                    int a1 = m.Add(P(p - over + side), Vector3.up, Color.white, new Vector2(1f, (along - over.magnitude) / 10f), Vector2.zero);
                    int a2 = m.Add(P(q + over + side), Vector3.up, Color.white, new Vector2(1f, (along + len + over.magnitude) / 10f), Vector2.zero);
                    int a3 = m.Add(P(q + over - side), Vector3.up, Color.white, new Vector2(0f, (along + len + over.magnitude) / 10f), Vector2.zero);
                    m.Tri(a0, a1, a2, Vector3.up);
                    m.Tri(a0, a2, a3, Vector3.up);
                    along += len;
                }
            }
            return m.ToMesh(name);
        }

        /// <summary>Water and green areas, flat, in vertex colors (for the Glow material).</summary>
        public static Mesh AreaMesh(IEnumerable<RealArea> areas, string name)
        {
            var m = new Buffers();
            foreach (var a in areas) Flat(m, a.rings, a.lift, a.color, Vector2.zero, 10f);
            return m.ToMesh(name);
        }

        // A flat polygon (an outline and its holes) at height y, triangulated with earcut (Cutear).
        static void Flat(Buffers m, List<Vector2[]> rings, float y, Color color, Vector2 ids, float uvScale)
        {
            if (rings.Count == 0) return;
            int count = 0;
            foreach (var r in rings) count += r.Length;
            var data = new double[count * 2];
            var holes = new int[rings.Count - 1];
            int k = 0;
            for (int r = 0; r < rings.Count; r++)
            {
                if (r > 0) holes[r - 1] = k / 2;
                foreach (var p in rings[r]) { data[k++] = p.x; data[k++] = p.y; }
            }
            List<int> tris;
            try { tris = global::Cutear.Cutear.Tessellate(new ReadOnlySpan<double>(data), new ReadOnlySpan<int>(holes), 2); }
            catch { return; }
            int start = m.v.Count;
            for (int i = 0; i < count; i++)
            {
                float x = (float)data[i * 2], z = (float)data[i * 2 + 1];
                m.Add(new Vector3(x, y, z), Vector3.up, color, new Vector2(x / uvScale, z / uvScale), ids);
            }
            for (int i = 0; i + 2 < tris.Count; i += 3) m.Tri(start + tris[i], start + tris[i + 1], start + tris[i + 2], Vector3.up);
        }
    }
}
