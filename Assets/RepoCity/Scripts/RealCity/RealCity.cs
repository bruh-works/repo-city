using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace RepoCity
{
    [Serializable] public class RealCityIndex { public RealCityEntry[] cities; }
    [Serializable] public class RealCityEntry { public string slug; public string name; public string place; public string[] repoIds; }

    [Serializable]
    public class RealCityManifest
    {
        public int version;
        public string name, slug, place;
        public double lat, lon;
        public int zoom;
        public int[] tileX, tileY;
        public string source, attribution, bakedAt;
        public RealCityRepo[] repos;
    }

    [Serializable] public class RealCityRepo { public string id, place, from; public double lat, lon; }

    /// <summary>
    /// Real cities: a repo's own city, rebuilt in code style from OpenStreetMap tiles that Tools/bake/realcity.mjs froze
    /// into StreamingAssets/RealCities. Real streets, water and every building at its real height, all walkable.
    /// The repos placed in the city take real towers near their city's center, with doors you can walk into.
    /// Built far from Repo City (at Origin), one city at a time, and shown while Repo Man is there.
    /// </summary>
    public class RealCity : MonoBehaviour
    {
        public static readonly Vector3 Origin = new Vector3(0f, 0f, 30000f);

        public RealCityIndex Index { get; private set; }
        public RealCityManifest Manifest { get; private set; }
        public readonly List<CityDoors.Door> Doors = new List<CityDoors.Door>();
        /// <summary>Open ground in front of each door (meters, up to 24): how far Repo Man can see when he walks out.</summary>
        public readonly List<float> DoorClearance = new List<float>();
        public int BuildingCount { get; private set; }
        public int StreetCount { get; private set; }
        /// <summary>The city's street names (OpenStreetMap): which street a spot is on, the map's labels, the signs.</summary>
        public RealStreets Names { get; private set; }
        /// <summary>The city's named landmarks (OpenStreetMap points of interest) and their street signs.</summary>
        public RealLandmarks Landmarks { get; private set; }
        /// <summary>Latitude and longitude to the city's local meters (add Origin for the world).</summary>
        public RealProjection Projection { get; private set; }
        /// <summary>Its roads as lines (local meters), for routes along the streets (StreetGraph).</summary>
        public List<RealLine> Roads { get; private set; } = new List<RealLine>();
        public Vector2 Size { get; private set; }
        /// <summary>The ground the baked tiles cover, in world X and Z (the map pans within it).</summary>
        public Rect Area { get; private set; }
        public bool Built => root != null;

        GameObject root;

        /// <summary>Reads the list of baked cities. Call once at start.</summary>
        public IEnumerator LoadIndex()
        {
            yield return Fetch("RealCities/index.json", bytes =>
            {
                if (bytes != null) Index = JsonUtility.FromJson<RealCityIndex>(Encoding.UTF8.GetString(bytes));
            });
        }

        /// <summary>The baked city a repo lives in, or null.</summary>
        public RealCityEntry CityOf(string repoId)
        {
            if (Index?.cities == null) return null;
            foreach (var c in Index.cities)
                if (c.repoIds != null && Array.IndexOf(c.repoIds, repoId) >= 0) return c;
            return null;
        }

        public void SetVisible(bool visible) { if (root != null) root.SetActive(visible); }

        public bool TryDoor(int repo, out CityDoors.Door door)
        {
            foreach (var d in Doors) if (d.repoIndex == repo) { door = d; return true; }
            door = default;
            return false;
        }

        /// <summary>Builds a baked city (if it isn't the one already built). Takes a second or two; yields between tiles.</summary>
        public IEnumerator Build(string slug, CityBuilder city, Material facade, Material road, Material ground, Material glow)
        {
            if (root != null && Manifest != null && Manifest.slug == slug) yield break;
            if (root != null) { Destroy(root); root = null; }
            Doors.Clear();
            DoorClearance.Clear();

            RealCityManifest manifest = null;
            yield return Fetch($"RealCities/{slug}/manifest.json", bytes =>
            {
                if (bytes != null) manifest = JsonUtility.FromJson<RealCityManifest>(Encoding.UTF8.GetString(bytes));
            });
            if (manifest == null) { Debug.LogError($"Repo City: real city '{slug}' isn't baked (Tools/bake/realcity.mjs)"); yield break; }
            Manifest = manifest;

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var proj = new RealProjection(manifest.lat, manifest.lon, manifest.zoom);
            Projection = proj;
            var buildings = new List<RealBuilding>();
            var streets = new List<RealLine>();
            var areas = new List<RealArea>();
            var streetNames = new List<RealStreetName>();
            var pois = new List<RealPoi>();
            var allNames = new HashSet<string>();
            int tiles = manifest.tileX.Length;
            for (int t = 0; t < tiles; t++)
            {
                byte[] data = null;
                yield return Fetch($"RealCities/{slug}/{manifest.zoom}_{manifest.tileX[t]}_{manifest.tileY[t]}.pbf", b => data = b);
                if (data == null) { Debug.LogWarning($"Repo City: tile {t} of {slug} is missing"); continue; }
                try { RealCityBuilder.Read(data, t, manifest.tileX[t], manifest.tileY[t], proj, buildings, streets, areas, streetNames, pois, allNames); }
                catch (Exception e) { Debug.LogWarning($"Repo City: tile {t} of {slug} didn't read: {e.Message}"); }
                yield return null;
            }

            Roads = streets;
            var towers = Adopt(manifest, city, proj, buildings, streets);

            root = new GameObject($"Real city: {manifest.name}");
            root.transform.position = Origin;
            for (int t = 0; t < tiles; t++)
            {
                int tile = t;
                var tb = buildings.FindAll(b => b.tile == tile);
                if (tb.Count > 0)
                {
                    var go = Part($"Buildings {t}", RealCityBuilder.BuildingMesh(tb, $"Real buildings {t}"), facade);
                    go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
                }
                var ts = streets.FindAll(s => s.tile == tile);
                if (ts.Count > 0) Part($"Streets {t}", RealCityBuilder.RoadMesh(ts, $"Real streets {t}"), road);
                var ta = areas.FindAll(a => a.tile == tile);
                if (ta.Count > 0) Part($"Water and green {t}", RealCityBuilder.AreaMesh(ta, $"Real water and green {t}"), glow);
                yield return null;
            }
            AddGround(manifest, proj, ground);
            AddTowers(towers, city, glow);
            var namesGo = new GameObject("Street names");
            namesGo.transform.SetParent(root.transform, false);
            Names = namesGo.AddComponent<RealStreets>();
            Names.Build(streetNames, Origin, glow);
            var landmarksGo = new GameObject("Landmarks");
            landmarksGo.transform.SetParent(root.transform, false);
            Landmarks = landmarksGo.AddComponent<RealLandmarks>();
            Landmarks.Build(RealLandmarks.Choose(pois, allNames, Origin), towers, Names, Origin, glow);
            var onTowers = Landmarks.Landmarks.FindAll(l => l.towerRepo >= 0)
                                              .ConvertAll(l => $"{l.name} is {city.City.repos[l.towerRepo].id}'s tower");
            Debug.Log($"Repo City: {manifest.name}'s landmarks: {string.Join(", ", Landmarks.Landmarks.ConvertAll(l => l.name))}" +
                      (onTowers.Count > 0 ? $" ({string.Join("; ", onTowers)})" : ""));

            BuildingCount = buildings.Count;
            StreetCount = streets.Count;
            Debug.Log($"Repo City: real {manifest.name}: {buildings.Count} buildings, {streets.Count} streets " +
                      $"({Names.NameCount} street names, {Names.Corners.Count} named corners), {areas.Count} water and green areas, " +
                      $"{Doors.Count} repo towers (open ground in front of their doors: {string.Join(", ", DoorClearance.ConvertAll(c => c.ToString("0")))} m; " +
                      $"{PassedOver} buildings passed over for want of it), " +
                      $"{Size.x / 1000f:0.0} x {Size.y / 1000f:0.0} km, built in {watch.Elapsed.TotalSeconds:0.0} s");
        }

        GameObject Part(string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        const float MinDoorClear = 8f;
        /// <summary>Buildings a repo would have taken as its tower but passed over: no wall opens onto open ground.</summary>
        public int PassedOver { get; private set; }

        // Each repo placed here takes a tower near its own city's center: tall and big, and close, with a door that opens
        // onto open ground (downtown, buildings packed wall to wall or facing an alley are passed over). Most stars choose first.
        List<RealBuilding> Adopt(RealCityManifest m, CityBuilder city, RealProjection proj, List<RealBuilding> buildings, List<RealLine> streets)
        {
            var lookup = new Lookup(buildings, streets);
            var indexOf = new Dictionary<string, int>();
            for (int i = 0; i < city.City.repos.Length; i++) indexOf[city.City.repos[i].id] = i;
            var order = new List<(int index, RealCityRepo repo)>();
            foreach (var r in m.repos ?? Array.Empty<RealCityRepo>())
                if (indexOf.TryGetValue(r.id, out int i)) order.Add((i, r));
            order.Sort((a, b) => city.City.repos[b.index].stars.CompareTo(city.City.repos[a.index].stars));
            var towers = new List<RealBuilding>();
            var scored = new List<(float score, RealBuilding b)>();
            PassedOver = 0;
            foreach (var (index, r) in order)
            {
                var target = proj.FromLatLon(r.lat, r.lon);
                scored.Clear();
                foreach (var b in buildings)
                {
                    if (b.repo >= 0 || b.area < 120f || b.top < 5f || b.bottom > 0.5f) continue;
                    float d = (b.center - target).magnitude;
                    if (d > 900f) continue;
                    scored.Add((b.top * 1.5f + Mathf.Sqrt(b.area) * 0.5f - d * 0.04f, b));
                }
                scored.Sort((x, y) => y.score.CompareTo(x.score));
                RealBuilding chosen = null;
                for (int k = 0; k < scored.Count && k < 60; k++)
                {
                    var b = scored[k].b;
                    if (FindDoor(b, lookup) && b.doorClear >= MinDoorClear) { chosen = b; break; }
                    PassedOver++;
                }
                if (chosen == null) continue;
                chosen.repo = index;
                var wedge = city.Layout.wedges.Find(w => w.key == city.City.repos[index].group);
                chosen.tint = (wedge != null ? wedge.color : Color.green).linear;
                towers.Add(chosen);
            }
            return towers;
        }

        // The door: on the outline wall that faces the street and opens onto the most open ground. Looks out from the
        // middle of each wall, straight and 30 degrees to each side: a wall into a notch or a courtyard, or up against
        // the next building, sees another wall close by.
        static bool FindDoor(RealBuilding b, Lookup lookup)
        {
            var ring = b.rings[0];
            var cut = b.cut[0];
            var toStreet = lookup.TowardStreet(b.center);
            var near = lookup.Near(b, ClearReach + 2f);
            b.doorEdge = -1;
            float bestScore = float.MinValue;
            for (int i = 0; i < ring.Length; i++)
            {
                var p = ring[i]; var q = ring[(i + 1) % ring.Length];
                float len = (q - p).magnitude;
                if (cut[i] || len < 3.5f) continue;
                var d = (q - p) / len;
                var n = new Vector2(d.y, -d.x);
                var from = (p + q) * 0.5f + n * 0.1f;
                float clear = Mathf.Min(Clearance(from, n, near), Mathf.Min(Clearance(from, Turn(n, 30f), near), Clearance(from, Turn(n, -30f), near)));
                float score = Vector2.Dot(n, toStreet) + Mathf.Min(len, 20f) * 0.01f + clear / ClearReach * 1.5f - (clear < MinDoorClear ? 3f : 0f);
                if (score > bestScore) { bestScore = score; b.doorEdge = i; b.doorClear = clear; }
            }
            return b.doorEdge >= 0;
        }

        // Grids over the city's buildings and street lines, so a tower's neighbors and its nearest street are quick to find.
        class Lookup
        {
            const float Cell = 60f;
            readonly Dictionary<long, List<RealBuilding>> buildingCells = new Dictionary<long, List<RealBuilding>>();
            readonly Dictionary<long, List<(Vector2 p, Vector2 q)>> streetCells = new Dictionary<long, List<(Vector2, Vector2)>>();
            readonly HashSet<RealBuilding> seen = new HashSet<RealBuilding>();

            static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;
            static int C(float v) => Mathf.FloorToInt(v / Cell);

            static List<T> At<T>(Dictionary<long, List<T>> cells, int x, int y)
            {
                long k = Key(x, y);
                if (!cells.TryGetValue(k, out var list)) cells[k] = list = new List<T>();
                return list;
            }

            static void Bounds(Vector2[] ring, out Vector2 min, out Vector2 max)
            {
                min = max = ring[0];
                foreach (var p in ring) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            }

            public Lookup(List<RealBuilding> buildings, List<RealLine> streets)
            {
                foreach (var b in buildings)
                {
                    if (b.bottom > 2.5f) continue; // a part held up off the ground: Repo Man walks under it
                    Bounds(b.rings[0], out var min, out var max);
                    for (int x = C(min.x); x <= C(max.x); x++)
                        for (int y = C(min.y); y <= C(max.y); y++) At(buildingCells, x, y).Add(b);
                }
                foreach (var s in streets)
                    for (int i = 0; i + 1 < s.points.Length; i++)
                    {
                        var p = s.points[i]; var q = s.points[i + 1];
                        var min = Vector2.Min(p, q); var max = Vector2.Max(p, q);
                        for (int x = C(min.x); x <= C(max.x); x++)
                            for (int y = C(min.y); y <= C(max.y); y++) At(streetCells, x, y).Add((p, q));
                    }
            }

            /// <summary>The buildings (the tower too) with walls within reach of the tower's outline.</summary>
            public List<RealBuilding> Near(RealBuilding tower, float reach)
            {
                Bounds(tower.rings[0], out var min, out var max);
                seen.Clear();
                var near = new List<RealBuilding>();
                for (int x = C(min.x - reach); x <= C(max.x + reach); x++)
                    for (int y = C(min.y - reach); y <= C(max.y + reach); y++)
                        if (buildingCells.TryGetValue(Key(x, y), out var list))
                            foreach (var b in list) if (seen.Add(b)) near.Add(b);
                return near;
            }

            /// <summary>The way to the nearest street (north if there's none within about 200 m).</summary>
            public Vector2 TowardStreet(Vector2 from)
            {
                var best = Vector2.zero;
                float bestSqr = float.MaxValue;
                int cx = C(from.x), cy = C(from.y), stop = 3;
                for (int r = 0; r <= stop; r++)
                {
                    for (int x = cx - r; x <= cx + r; x++)
                        for (int y = cy - r; y <= cy + r; y++)
                        {
                            if (Mathf.Max(Mathf.Abs(x - cx), Mathf.Abs(y - cy)) != r || !streetCells.TryGetValue(Key(x, y), out var list)) continue;
                            foreach (var (p, q) in list)
                            {
                                var pq = q - p;
                                float k = pq.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(from - p, pq) / pq.sqrMagnitude);
                                var at = p + pq * k;
                                float sqr = (at - from).sqrMagnitude;
                                if (sqr < bestSqr) { bestSqr = sqr; best = at; }
                            }
                        }
                    if (bestSqr < float.MaxValue) stop = Mathf.Min(stop, r + 1); // one more ring can still hold a nearer one
                }
                var dir = best - from;
                return bestSqr < float.MaxValue && dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector2.up;
            }
        }

        void AddGround(RealCityManifest m, RealProjection proj, Material template)
        {
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            for (int t = 0; t < m.tileX.Length; t++)
                foreach (var corner in new[] { proj.FromTile(m.tileX[t], m.tileY[t], 0, 0, 1), proj.FromTile(m.tileX[t] + 1, m.tileY[t] + 1, 0, 0, 1) })
                {
                    min = Vector2.Min(min, corner);
                    max = Vector2.Max(max, corner);
                }
            Size = max - min;
            Area = new Rect(Origin.x + min.x, Origin.z + min.y, Size.x, Size.y);
            min -= Vector2.one * 300f;
            max += Vector2.one * 300f;
            var kit = new MeshKit();
            kit.Quad(new Vector3(min.x, 0f, min.y), new Vector3(max.x, 0f, min.y), new Vector3(max.x, 0f, max.y), new Vector3(min.x, 0f, max.y), Vector3.up, Color.white);
            var mat = new Material(template) { name = "Real city ground" };
            mat.SetFloat("_PlazaRadius", 0f);
            mat.SetFloat("_GridSize", 8f);
            var go = kit.Spawn("Ground", root.transform, mat);
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3((min.x + max.x) * 0.5f, -0.1f, (min.y + max.y) * 0.5f);
            box.size = new Vector3(max.x - min.x, 0.2f, max.y - min.y);
        }

        const float ClearReach = 24f;

        // Doors (on the wall Adopt picked: facing the street, onto open ground), a light rising from each tower's roof,
        // and its repo's name.
        void AddTowers(List<RealBuilding> towers, CityBuilder city, Material glow)
        {
            var kit = new MeshKit();
            var dark = new Color(0.01f, 0.015f, 0.02f);
            foreach (var b in towers)
            {
                var ring = b.rings[0];
                int edge = b.doorEdge;
                float bestClear = b.doorClear;
                if (edge < 0) continue;
                var a = ring[edge]; var c = ring[(edge + 1) % ring.Length];
                var mid = (a + c) * 0.5f;
                var dir = (c - a).normalized;
                var outward = new Vector3(dir.y, 0f, -dir.x);
                var local = new Vector3(mid.x, 0f, mid.y) + outward * 0.05f;
                Doors.Add(new CityDoors.Door { repoIndex = b.repo, position = Origin + local, outward = outward });
                DoorClearance.Add(bestClear);

                var color = b.tint * 2.4f;
                color.a = 1f;
                var rot = Quaternion.LookRotation(outward, Vector3.up);
                float w = CityDoors.Width, h = CityDoors.Height, t = 0.16f;
                kit.Box(local + outward * 0.04f + Vector3.up * (h * 0.5f), new Vector3(w, h, 0.02f), rot, dark);
                kit.Box(local + outward * 0.07f + Vector3.up * (h + t * 0.5f), new Vector3(w + 2 * t, t, 0.08f), rot, color);
                kit.Box(local + outward * 0.07f + rot * new Vector3(-(w + t) * 0.5f, h * 0.5f, 0f), new Vector3(t, h, 0.08f), rot, color);
                kit.Box(local + outward * 0.07f + rot * new Vector3((w + t) * 0.5f, h * 0.5f, 0f), new Vector3(t, h, 0.08f), rot, color);
                kit.Box(local + outward * 1.6f + Vector3.up * 0.05f, new Vector3(w * 0.7f, 0.03f, 2.4f), rot, color * 0.6f);
                kit.Box(new Vector3(b.center.x, b.top + 56f, b.center.y), new Vector3(1.2f, 80f, 1.2f), color * 0.9f); // starts above the name

                var repo = city.City.repos[b.repo];
                var label = InteriorBuilder.Label(root.transform, $"{repo.id}\n{repo.stars:N0} stars", new Vector3(b.center.x, b.top + 7f, b.center.y),
                                                  Quaternion.identity, 2.6f, Color.Lerp(b.tint, Color.white, 0.35f), TextAnchor.LowerCenter);
                label.gameObject.AddComponent<FaceCamera>();
            }
            if (kit.VertexCount > 0) kit.Spawn("Repo towers", root.transform, glow);
        }

        static Vector2 Turn(Vector2 v, float degrees)
        {
            float rad = degrees * Mathf.Deg2Rad, cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
        }

        // How far a ray runs over open ground before it meets a wall (up to ClearReach). Edges a tile cut aren't walls.
        static float Clearance(Vector2 from, Vector2 dir, List<RealBuilding> near)
        {
            float best = ClearReach;
            foreach (var b in near)
                for (int r = 0; r < b.rings.Count; r++)
                {
                    var ring = b.rings[r];
                    var cut = b.cut[r];
                    for (int i = 0; i < ring.Length; i++)
                    {
                        if (cut[i]) continue;
                        var p = ring[i];
                        var e = ring[(i + 1) % ring.Length] - p;
                        float den = dir.x * e.y - dir.y * e.x;
                        if (Mathf.Abs(den) < 1e-6f) continue;
                        var w = p - from;
                        float t = (w.x * e.y - w.y * e.x) / den;
                        float s = (w.x * dir.y - w.y * dir.x) / den;
                        if (t > 0.02f && t < best && s >= 0f && s <= 1f) best = t;
                    }
                }
            return best;
        }

        static IEnumerator Fetch(string relative, Action<byte[]> done)
        {
            string path = Application.streamingAssetsPath + "/" + relative;
            if (!path.Contains("://")) path = new Uri(path).AbsoluteUri; // the editor and desktop: a file path
            using (var req = UnityWebRequest.Get(path))
            {
                yield return req.SendWebRequest();
                done(req.result == UnityWebRequest.Result.Success ? req.downloadHandler.data : null);
            }
        }
    }
}
