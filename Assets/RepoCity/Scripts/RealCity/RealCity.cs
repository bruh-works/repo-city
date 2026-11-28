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
        /// <summary>What the last build couldn't download, after its tries ("" none): the trip then builds nothing.</summary>
        public string FailedDownload { get; private set; } = "";

        /// <summary>A download's tries, the wait before each retry (seconds, times the try), and its timeout (seconds).</summary>
        public const int FetchTries = 3;
        public const float RetryWait = 0.6f;
        public const int FetchTimeout = 15;
        /// <summary>For tests: requests that failed (every try counted), and how many in all.</summary>
        public static int FetchFailures { get; private set; }
        /// <summary>For tests: this city's downloads fail on purpose (its slug; "" none), from this request of its on (0: the
        /// manifest; n: its manifest and n-1 tiles come, then the rest don't).</summary>
        public static string TestFailCity = "";
        public static int TestFailFrom;
        static int testRequests;
        /// <summary>The code skin (the characters' material): a landmark built to its own shape wears it.</summary>
        public Material CodeSkin { get; set; }
        /// <summary>What the last build filled in under parts the map left floating (RealSupport.Ground).</summary>
        public RealSupport.Report Support { get; private set; }
        /// <summary>For tests: keep the last city's parts, its hidden outlines and its towers (off: they're let go).</summary>
        public static bool KeepParts;
        public List<RealBuilding> Parts { get; private set; }
        public List<RealBuilding> PartOutlines { get; private set; }
        public List<RealBuilding> Towers { get; private set; }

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
            FailedDownload = "";
            testRequests = 0;
            Doors.Clear();
            DoorClearance.Clear();
            groundGrid = null;
            DoorOut.Clear();
            DoorOpensClear.Clear();

            RealCityManifest manifest = null;
            bool got = false;
            yield return Fetch($"RealCities/{slug}/manifest.json", bytes =>
            {
                got = bytes != null;
                if (got) manifest = JsonUtility.FromJson<RealCityManifest>(Encoding.UTF8.GetString(bytes));
            });
            if (!got)
            {
                FailedDownload = $"RealCities/{slug}/manifest.json";
                Manifest = null;
                Debug.LogWarning($"Repo City: couldn't download {FailedDownload} after {FetchTries} tries: nothing built");
                yield break;
            }
            if (manifest == null) { Debug.LogError($"Repo City: real city '{slug}' isn't baked (Tools/bake/realcity.mjs)"); yield break; }
            Manifest = manifest;

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var proj = new RealProjection(manifest.lat, manifest.lon, manifest.zoom);
            Projection = proj;
            var buildings = new List<RealBuilding>();
            RealCityBuilder.Outlines.Clear();
            var streets = new List<RealLine>();
            var areas = new List<RealArea>();
            var streetNames = new List<RealStreetName>();
            var pois = new List<RealPoi>();
            var allNames = new HashSet<string>();
            int tiles = manifest.tileX.Length;
            for (int t = 0; t < tiles; t++)
            {
                byte[] data = null;
                string tilePath = $"RealCities/{slug}/{manifest.zoom}_{manifest.tileX[t]}_{manifest.tileY[t]}.pbf";
                yield return Fetch(tilePath, b => data = b);
                if (data == null)
                {
                    // A city with a hole in it (maybe a contract's tower missing) is worse than none: nothing is built.
                    FailedDownload = tilePath;
                    Manifest = null;
                    RealCityBuilder.Outlines.Clear();
                    Debug.LogWarning($"Repo City: couldn't download {tilePath} after {FetchTries} tries: nothing built");
                    yield break;
                }
                try { RealCityBuilder.Read(data, t, manifest.tileX[t], manifest.tileY[t], proj, buildings, streets, areas, streetNames, pois, allNames); }
                catch (Exception e) { Debug.LogWarning($"Repo City: tile {t} of {slug} didn't read: {e.Message}"); }
                yield return null;
            }

            Roads = streets;
            var towers = Adopt(manifest, city, proj, buildings, streets);
            var landmarks = RealLandmarks.Choose(pois, allNames, Origin);
            var shaped = Reshape(landmarks, buildings);
            // Parts the map left floating (a tower on a podium mapped only as its outline: the Nov 26 playtest's Hangzhou),
            // filled in down to what's under them; after the towers and their doors, so none of those moves.
            Support = RealSupport.Ground(buildings, RealCityBuilder.Outlines, streets, towers);
            Debug.Log($"Repo City: {manifest.name}'s floating parts: {Support}");
            Parts = KeepParts ? buildings : null;
            PartOutlines = KeepParts ? new List<RealBuilding>(RealCityBuilder.Outlines) : null;
            Towers = KeepParts ? towers : null;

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
            ClearDoors(buildings);
            AddShapes(shaped, glow);
            AddMarkers(landmarks, buildings, glow);
            var namesGo = new GameObject("Street names");
            namesGo.transform.SetParent(root.transform, false);
            Names = namesGo.AddComponent<RealStreets>();
            Names.Build(streetNames, Origin, glow);
            var landmarksGo = new GameObject("Landmarks");
            landmarksGo.transform.SetParent(root.transform, false);
            Landmarks = landmarksGo.AddComponent<RealLandmarks>();
            Landmarks.Build(landmarks, towers, Names, Origin, glow);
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
        /// <summary>The towers (and their doors' open ground) were picked on doubled heights until Nov 24, 2026, when the
        /// tile reader was fixed to read them right: they still are, so no repo's tower, door or mission moves.</summary>
        public const float PickedHeights = 2f;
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
                    // On the heights the towers were first picked with (the tile reader doubled them until Nov 24), so every
                    // repo keeps the tower, door and missions it had.
                    float top = b.top * PickedHeights, bottom = b.bottom * PickedHeights;
                    if (b.repo >= 0 || b.area < 120f || top < 5f || bottom > 0.5f) continue;
                    float d = (b.center - target).magnitude;
                    if (d > 900f) continue;
                    scored.Add((top * 1.5f + Mathf.Sqrt(b.area) * 0.5f - d * 0.04f, b));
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
                    if (b.bottom * PickedHeights > 2.5f) continue; // a part held up off the ground: Repo Man walks under it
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

        /// <summary>
        /// Per door (as <see cref="Doors"/>): how far out of it the ground is clear of every building, in metres (2.2 at the
        /// least, where he comes out of a tower; -1 if not within 30 m, and then <see cref="DoorAway"/>: the nearest clear
        /// ground around it, in the city's local metres), and whether it's clear right outside it, out to where an arrival
        /// puts him (3 m). The Nov 26 evening playtest: many doors open inside another building's outline (a podium the tower
        /// stands in, another part of the same building), whose walls draw only from outside, so he came out inside it. The
        /// doors stay where they are (towers and missions don't move): arrivals take one that opens clear, and coming out of
        /// one that doesn't puts him past what it opens into.
        /// </summary>
        public readonly List<float> DoorOut = new List<float>();
        public readonly List<Vector2> DoorAway = new List<Vector2>();
        public readonly List<bool> DoorOpensClear = new List<bool>();

        /// <summary>The door opens straight onto clear ground (a door that isn't this city's: yes).</summary>
        public bool OpensClear(CityDoors.Door door)
        {
            int i = Doors.FindIndex(d => d.repoIndex == door.repoIndex);
            return i < 0 || i >= DoorOpensClear.Count || DoorOpensClear[i];
        }

        /// <summary>Where coming out of the door puts him (world, on the ground), and the way he faces there: out of it, at
        /// least <paramref name="least"/> metres and past anything it opens into; or, where its way out stays inside a
        /// building, at the nearest clear ground around it, facing away from the door.</summary>
        public Vector3 ExitSpot(CityDoors.Door door, float least, out Vector3 facing)
        {
            facing = door.outward;
            int i = Doors.FindIndex(d => d.repoIndex == door.repoIndex);
            if (i < 0 || i >= DoorOut.Count) return door.position + door.outward * least;
            if (DoorOut[i] >= 0f) return door.position + door.outward * Mathf.Max(least, DoorOut[i]);
            var at = Origin + new Vector3(DoorAway[i].x, 0f, DoorAway[i].y);
            at.y = door.position.y;
            var away = at - door.position;
            away.y = 0f;
            if (away.sqrMagnitude > 0.01f) facing = away.normalized;
            return at;
        }

        // The city's buildings on the ground about a person (from under his head to over his knees), by 40 m cell: for the
        // doors' way out, and for where a free-roam uplink can open (InBuilding).
        const float GroundCell = 40f;
        Dictionary<long, List<RealBuilding>> groundGrid;
        static long GroundKey(int x, int y) => ((long)x << 32) ^ (uint)y;

        /// <summary>A person here (world) would stand inside one of this city's buildings: within its outline (a courtyard
        /// counts as the building's: it's walled in all round), the building on the ground about him.</summary>
        public bool InBuilding(Vector3 world)
        {
            if (groundGrid == null) return false;
            var p = new Vector2(world.x - Origin.x, world.z - Origin.z);
            if (!groundGrid.TryGetValue(GroundKey(Mathf.FloorToInt(p.x / GroundCell), Mathf.FloorToInt(p.y / GroundCell)), out var list)) return false;
            foreach (var b in list) if (Contains(b.rings[0], p)) return true;
            return false;
        }

        // Each door's way out to clear ground, on the city as built (its floating parts filled in): along the door's outward
        // line, the first spot a person would stand on with nothing of any building's around them, and staying clear a step
        // further on.
        void ClearDoors(List<RealBuilding> buildings)
        {
            DoorOut.Clear();
            DoorAway.Clear();
            DoorOpensClear.Clear();
            const float Cell = GroundCell;
            var grid = groundGrid = new Dictionary<long, List<RealBuilding>>();
            long Key(int x, int y) => GroundKey(x, y);
            foreach (var b in buildings)
            {
                // (on the ground about him: from under his head to over his knees; a part held up higher, he walks under)
                if (b.rings.Count == 0 || b.bottom > 1.8f || b.top < 0.3f) continue;
                var min = b.rings[0][0]; var max = min;
                foreach (var p in b.rings[0]) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
                for (int x = Mathf.FloorToInt(min.x / Cell); x <= Mathf.FloorToInt(max.x / Cell); x++)
                    for (int y = Mathf.FloorToInt(min.y / Cell); y <= Mathf.FloorToInt(max.y / Cell); y++)
                    {
                        if (!grid.TryGetValue(Key(x, y), out var list)) grid[Key(x, y)] = list = new List<RealBuilding>();
                        list.Add(b);
                    }
            }
            bool Inside(Vector2 p)
            {
                if (!grid.TryGetValue(Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell)), out var list)) return false;
                // (a courtyard, a hole in an outline, counts as the building's: it's walled in all round)
                foreach (var b in list) if (Contains(b.rings[0], p)) return true;
                return false;
            }
            foreach (var door in Doors)
            {
                var at = new Vector2(door.position.x - Origin.x, door.position.z - Origin.z);
                var n = new Vector2(door.outward.x, door.outward.z).normalized;
                var side = new Vector2(-n.y, n.x) * 0.35f;
                bool ClearAt(Vector2 p, Vector2 across) => !Inside(p) && !Inside(p + across) && !Inside(p - across);
                bool Clear(float d) => ClearAt(at + n * d, side);
                DoorOpensClear.Add(Clear(0.3f) && Clear(1.2f) && Clear(2.2f) && Clear(3f));
                float clearAt = -1f;
                for (float d = 2.2f; d <= 30f; d += 0.4f)
                    if (Clear(d) && Clear(d + 0.8f)) { clearAt = d; break; }
                DoorOut.Add(clearAt);
                // Its way out stays inside a building (a door deep in a podium): the nearest clear ground around it, the
                // nearest ring out first and, on each, the ways nearest its own outward first.
                var away = at + n * 30f;
                if (clearAt < 0f)
                {
                    bool found = false;
                    for (float r = 3f; r <= 90f && !found; r += 1.5f)
                        for (int k = 0; k <= 18 && !found; k++)
                            for (int sign = 1; sign >= -1 && !found; sign -= 2)
                            {
                                if (k == 0 && sign < 0) continue;
                                float a = sign * k * 10f * Mathf.Deg2Rad;
                                var dir = new Vector2(n.x * Mathf.Cos(a) - n.y * Mathf.Sin(a), n.x * Mathf.Sin(a) + n.y * Mathf.Cos(a));
                                var p = at + dir * r;
                                var across = new Vector2(-dir.y, dir.x) * 0.35f;
                                if (ClearAt(p, across) && ClearAt(p + dir * 0.8f, across)) { away = p; found = true; }
                            }
                }
                DoorAway.Add(away);
            }
        }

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
                float crown = b.crownTop > 0f ? b.crownTop : b.top;
                var over = b.crownTop > 0f ? b.crownAt : b.center;
                kit.Box(new Vector3(over.x, crown + 56f, over.y), new Vector3(1.2f, 80f, 1.2f), color * 0.9f); // starts above the name

                var repo = city.City.repos[b.repo];
                var label = InteriorBuilder.Label(root.transform, $"{repo.id}\n{repo.stars:N0} stars", new Vector3(over.x, crown + 7f, over.y),
                                                  Quaternion.identity, 2.6f, Color.Lerp(b.tint, Color.white, 0.35f), TextAnchor.LowerCenter);
                label.gameObject.AddComponent<FaceCamera>();
            }
            if (kit.VertexCount > 0) kit.Spawn("Repo towers", root.transform, glow);
        }

        // ---------- landmarks in their own shape ----------

        /// <summary>
        /// Landmarks built to their real shape instead of their map outline's box, by the name the map gives them (as
        /// RealLandmarks labels it; research/Landmarks by city.md). Only the outside changes: a repo's tower there keeps
        /// its door and interior, its beam and label, its collisions, the Overwriters' paths around it and its place on
        /// the map. The shapes themselves are in RealShapes.
        /// </summary>
        public static readonly string[] Shapes = { "Washington Monument", "Sydney Tower", "Burj Khalifa", "CN Tower", "Hoover Tower", "Coit Tower",
                                                   "Brooklyn Bridge", "Hangzhou Grand Theatre",
                                                   // (tier 2 of the Nov 26 evening playtest's, in its order: RealLandmarkShapes.Tier2)
                                                   "Rogers Centre", "Toronto City Hall", "Lincoln Memorial", "White House", "Jefferson Memorial",
                                                   "Old Post Office Tower", "ANZAC Bridge", "St Mary's Cathedral", "Manhattan Bridge", "Dubai Opera",
                                                   "Dubai Fountain", "San Francisco City Hall", "Grace Cathedral", "El Palo Alto", "HP Garage",
                                                   "Stanford Stadium", "Hangzhou Olympic Sports Expo Centre Stadium" };
        /// <summary>The ones the map models as their own 3D parts (the Nov 26 evening playtest: they read as office towers):
        /// the parts give way to the landmark's real shape, sized from them (RealLandmarkShapes).</summary>
        static readonly string[] FromParts = { "CN Tower", "Hoover Tower", "Coit Tower", "Brooklyn Bridge", "Hangzhou Grand Theatre",
                                               "Rogers Centre", "Toronto City Hall", "Lincoln Memorial", "White House", "Jefferson Memorial",
                                               "ANZAC Bridge", "St Mary's Cathedral", "Manhattan Bridge", "Dubai Opera", "Dubai Fountain",
                                               "San Francisco City Hall", "Grace Cathedral", "El Palo Alto", "HP Garage", "Stanford Stadium",
                                               "Hangzhou Olympic Sports Expo Centre Stadium" };

        // What a landmark built from its parts is built from: where, which way, its legs, its span, its slices.
        sealed class ShapePlan
        {
            public Vector2 center, u, span;
            public Vector2[] legs;
            public List<(float y, Vector2[] ring)> slices;
            // (tier 2: its outline, the way its front faces, its foot's height, its half length and half span, its towers'
            // distance apart and its flèche's place along it)
            public Vector2[] ring;
            public Vector2 front;
            public float foot, hl, hs, towers, fleche;
        }
        readonly Dictionary<string, ShapePlan> plans = new Dictionary<string, ShapePlan>();

        /// <summary>For tests: each landmark built to its own shape: its name, its top and its width at the street (m), and
        /// its object (null for one drawn by its own map parts, the Burj Khalifa).</summary>
        public readonly List<(string name, float top, float baseWidth, GameObject shape)> Shaped = new List<(string, float, float, GameObject)>();

        // Each shaped landmark's building: the tallest standing on the street that holds the landmark's point (Sydney
        // Tower's point is also inside the shopping centre it stands on); its parts are the others whose middle is within
        // reach of the point, high off the street or small (a tile's edge can split one: Sydney Tower's turret is in two;
        // the shopping centre stays). The building takes the landmark's real footprint and height (its door moves to the
        // face that looks the way the old one did); the parts give way to the shape. The Burj Khalifa is already its parts
        // (ShapeFromParts).
        List<RealBuilding> Reshape(List<RealLandmarks.Landmark> landmarks, List<RealBuilding> buildings)
        {
            var list = new List<RealBuilding>();
            Shaped.Clear();
            plans.Clear();
            foreach (var l in landmarks)
            {
                if (Array.IndexOf(Shapes, l.name) < 0) continue;
                var at = new Vector2(l.position.x - Origin.x, l.position.z - Origin.z);
                if (Array.IndexOf(FromParts, l.name) >= 0)
                {
                    var made = BuildFromParts(l.name, at, buildings, landmarks);
                    if (made != null) list.Add(made);
                    continue;
                }
                if (l.name == "Burj Khalifa")
                {
                    var tower = ShapeFromParts(l.name, at, buildings);
                    if (tower != null) list.Add(tower);
                    continue;
                }
                RealBuilding main = null;
                foreach (var b in buildings)
                    if (b.bottom < 0.5f && b.shape == null && Contains(b.rings[0], at) && (main == null || b.top > main.top)) main = b;
                if (main == null) { Debug.LogWarning($"Repo City: no building holds the {l.name} to build its shape on"); continue; }
                float reach = l.name == "Sydney Tower" ? 18f : 0f;
                var parts = new List<RealBuilding>();
                foreach (var b in buildings)
                    if (b != main && b.shape == null && (b.center - at).magnitude < reach && (b.bottom > 100f || b.area < main.area * 3f)) parts.Add(b);
                string was = $"the map's {main.rings[0].Length}-point outline ({main.area:0} m², {main.top:0} m tall; {parts.Count} parts; " +
                             $"repo {main.repo}, door edge {main.doorEdge})";
                if (l.name == "Washington Monument") ShapeObelisk(main);
                else if (l.name == "Old Post Office Tower") main.shapeSize = RealLandmarkShapes.PostTowerTop; // (its own outline: a repo's tower, door and all)
                else ShapeSydneyTower(main, parts);
                main.shape = l.name;
                Debug.Log($"Repo City: the {l.name} is built to its real shape: {was} becomes {main.top:0.0} m tall");
                list.Add(main);
            }
            return list;
        }

        // The Washington Monument: its 16.80 m square, centered where the map's outline was and turned the same way.
        void ShapeObelisk(RealBuilding b)
        {
            var ring = b.rings[0];
            Vector2 u = Vector2.right;
            float longest = 0f;
            for (int i = 0; i < ring.Length; i++)
            {
                var e = ring[(i + 1) % ring.Length] - ring[i];
                if (e.magnitude > longest) { longest = e.magnitude; u = e.normalized; }
            }
            var v = new Vector2(-u.y, u.x);
            var center = Centroid(ring, out float signed);
            float h = RealShapes.ObeliskBase * 0.5f;
            Refoot(b, new[] { center + (u + v) * h, center + (-u + v) * h, center + (-u - v) * h, center + (u - v) * h }, signed);
            b.center = center;
            b.area = RealShapes.ObeliskBase * RealShapes.ObeliskBase;
            b.top = RealShapes.ObeliskTop;
        }

        // Sydney Tower: the map's parts (a 15 m shaft, the turret, the mast) give way to its real shaft, 6.7 m round, which
        // takes the door; the turret's outline, if the map has it, sets the turret's width.
        void ShapeSydneyTower(RealBuilding b, List<RealBuilding> parts)
        {
            var center = Centroid(b.rings[0], out float signed);
            float turret = RealShapes.SydneyShaft * 2.5f;
            float widest = 0f;
            foreach (var p in parts)
            {
                p.shape = "Sydney Tower";
                if (p.bottom > 100f && p.area > widest) // the turret, high off the street (the biggest piece of it): its half width
                {
                    widest = p.area;
                    float far = 0f;
                    foreach (var q in p.rings[0]) far = Mathf.Max(far, (q - center).magnitude);
                    turret = far;
                }
            }
            const int sides = 24;
            var round = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                round[i] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (RealShapes.SydneyShaft * 0.5f);
            }
            Refoot(b, round, signed);
            b.center = center;
            b.area = Mathf.PI * RealShapes.SydneyShaft * RealShapes.SydneyShaft * 0.25f;
            b.top = RealShapes.SydneyTop;
            b.shapeSize = turret;
        }

        // The Burj Khalifa: the map already draws it as its parts (its 27 setbacks, each from the street to its height; the
        // outline over them all is hidden, hide_3d), so nothing of it is hidden here. They take the repo's tower look (its
        // district color in a band at the top of each one, the tower's lit windows, the map's search) from whichever of them
        // is the repo's tower, whose beam and label go over the spire; and the spire's last stretch, too thin for the map
        // (under 6 m²), is built to its tip at 828 m (AddShapes). Returns the tallest part (where the spire stands).
        RealBuilding ShapeFromParts(string name, Vector2 at, List<RealBuilding> buildings)
        {
            RealBuilding outline = null;
            foreach (var o in RealCityBuilder.Outlines)
                if (Contains(o.rings[0], at) && (outline == null || o.area > outline.area)) outline = o;
            if (outline == null) { Debug.LogWarning($"Repo City: no outline holds the {name}"); return null; }
            var parts = new List<RealBuilding>();
            RealBuilding tower = null, tallest = null;
            foreach (var b in buildings)
            {
                if (b.shape != null || !Contains(outline.rings[0], b.center)) continue;
                parts.Add(b);
                if (b.repo >= 0 && tower == null) tower = b;
                if (tallest == null || b.top > tallest.top) tallest = b;
            }
            if (tallest == null) return null;
            if (tower != null)
                foreach (var p in parts)
                    if (p != tower && p.repo < 0) { p.repo = tower.repo; p.tint = tower.tint; }
            float top = Mathf.Max(outline.top, RealShapes.BurjTop);
            if (tower != null) { tower.crownTop = top; tower.crownAt = tallest.center; }
            tallest.shape = name; // (marks it; it's still drawn, as one of the parts)
            tallest.shapeSize = top;
            Debug.Log($"Repo City: the {name} is built to its real shape: its {parts.Count} parts (the tallest {tallest.top:0} m; the outline over them " +
                      $"{outline.top:0} m, not drawn), the spire to {top:0} m; the repo's tower among them: {(tower != null ? tower.repo.ToString() : "none")}");
            return tallest;
        }

        // A landmark the map models as its own 3D parts (boxes in the window facade that read as office towers): the parts
        // give way (a shaped part isn't drawn as a box: RealCityBuilder), and it's built to its real shape where they were,
        // sized and turned from them (AddShapes, RealLandmarkShapes). Returns the part that stands for it.
        RealBuilding BuildFromParts(string name, Vector2 at, List<RealBuilding> buildings, List<RealLandmarks.Landmark> landmarks)
        {
            var plan = new ShapePlan();
            var parts = new List<RealBuilding>();
            RealBuilding main = null;
            switch (name)
            {
                case "CN Tower":
                {
                    // Everything over 100 m tall within 25 m of its label: the core, the legs, the pod's pieces, the shaft,
                    // the SkyPod, the antenna's steps (the low buildings round its foot stay).
                    parts = buildings.FindAll(b => b.shape == null && b.rings.Count > 0 && (b.center - at).magnitude < 25f && b.top > 100f);
                    main = parts.Find(b => b.bottom < 1f && b.area > 150f && b.area < 600f && b.top > 400f);
                    if (main == null) break;
                    var core = main;
                    var legs = parts.FindAll(b => b != core && b.bottom < 1f && b.top > 250f && b.top < 350f && b.area > 50f);
                    plan.legs = legs.Count == 3 ? legs.ConvertAll(b => b.center - core.center).ToArray()
                                                : new[] { new Vector2(0.29f, -0.96f), new Vector2(-0.96f, 0.27f), new Vector2(0.76f, 0.65f) }; // (Toronto's)
                    plan.center = main.center;
                    main.shapeSize = RealLandmarkShapes.CNTop;
                    break;
                }
                case "Hoover Tower":
                    // Its tower's parts over 50 m (the shaft, the belfry, the drum, the lantern; the wings at its foot stay).
                    parts = buildings.FindAll(b => b.shape == null && b.rings.Count > 0 && (b.center - at).magnitude < 4f && b.top > 50f);
                    main = parts.Find(b => b.top > 60f && b.top < 70f) ?? (parts.Count > 0 ? parts[0] : null);
                    if (main == null) break;
                    plan.center = main.center;
                    plan.u = LongestEdge(main.rings[0]);
                    main.shapeSize = RealLandmarkShapes.HooverTop;
                    break;
                case "Coit Tower":
                    // Its column's parts (over 30 m; the lobby and the terrace at its foot stay).
                    parts = buildings.FindAll(b => b.shape == null && b.rings.Count > 0 && (b.center - at).magnitude < 4f && b.top > 30f);
                    main = parts.Find(b => b.top > 40f && b.top < 55f) ?? (parts.Count > 0 ? parts[0] : null);
                    if (main == null) break;
                    plan.center = main.center;
                    main.shapeSize = RealLandmarkShapes.CoitTop;
                    break;
                case "Brooklyn Bridge":
                    // Its two towers: 70 to 100 m tall, 300 to 700 m², either side of its label over the river, the main span
                    // apart.
                    parts = buildings.FindAll(b => b.shape == null && b.rings.Count > 0 && b.top > 70f && b.top < 100f && b.area > 300f && b.area < 700f &&
                                                   (b.center - at).magnitude < 600f);
                    if (parts.Count != 2 || (parts[1].center - parts[0].center).magnitude < 400f || (parts[1].center - parts[0].center).magnitude > 560f)
                    {
                        Debug.LogWarning($"Repo City: the Brooklyn Bridge's towers: {parts.Count} found");
                        parts.Clear();
                        break;
                    }
                    main = parts[0];
                    plan.center = parts[0].center;
                    plan.span = parts[1].center - parts[0].center;
                    main.shapeSize = RealLandmarkShapes.BridgeTop;
                    break;
                case "Hangzhou Grand Theatre":
                {
                    // Its shell's slices: off the ground (from 3 m up), big, within 60 m of its label (its base stays).
                    parts = buildings.FindAll(b => b.shape == null && b.rings.Count > 0 && b.bottom >= 2.5f && b.area > 1000f && (b.center - at).magnitude < 60f);
                    if (parts.Count < 3) { parts.Clear(); break; }
                    parts.Sort((x, y) => x.bottom.CompareTo(y.bottom));
                    main = parts[0];
                    plan.center = main.center;
                    plan.u = PrincipalAxis(main.rings[0], main.center);
                    plan.slices = parts.ConvertAll(b => (b.bottom, b.rings[0]));
                    float top = 0f;
                    foreach (var b in parts) top = Mathf.Max(top, b.top);
                    main.shapeSize = top;
                    break;
                }
                // ---- tier 2 ----
                case "Rogers Centre":
                {
                    // The one drum the map draws it as, 86 m tall on its own outline.
                    main = Holding(at, buildings, 15000f);
                    if (main == null) break;
                    var m0 = main;
                    parts = buildings.FindAll(b => b.shape == null && b.rings.Count > 0 && b.top > 20f && Contains(m0.rings[0], b.center));
                    plan.center = Centroid(main.rings[0], out _);
                    plan.ring = main.rings[0];
                    main.shapeSize = RealLandmarkShapes.RogersTop;
                    break;
                }
                case "Toronto City Hall":
                    // The council chamber: the map's drum from 13 to 25 m on its column (the towers and the column stay).
                    main = buildings.Find(b => b.shape == null && b.rings.Count > 0 && b.bottom > 5f && b.area > 1000f && b.area < 3000f && Contains(b.rings[0], at));
                    if (main == null) break;
                    parts.Add(main);
                    plan.center = Centroid(main.rings[0], out _);
                    plan.foot = main.bottom;
                    main.shapeSize = RealLandmarkShapes.SaucerTop;
                    break;
                case "Lincoln Memorial":
                case "White House":
                case "Jefferson Memorial":
                case "St Mary's Cathedral":
                case "Grace Cathedral":
                case "Dubai Opera":
                {
                    // Its building: the biggest part from the street holding its point; its pieces: the map's parts inside its
                    // outline or near its middle (Grace Cathedral's towers and flèche too, just outside it).
                    main = Holding(at, buildings, 500f, 30f);
                    if (main == null) break;
                    var m0 = main;
                    var c = Centroid(main.rings[0], out _);
                    float near = name == "White House" ? 22f : name == "Lincoln Memorial" ? 12f : 0f;
                    parts = buildings.FindAll(b => b.shape == null && b.rings.Count > 0 && (Contains(m0.rings[0], b.center) || (b.center - c).magnitude < near ||
                                                   (name == "Grace Cathedral" && b.top > 40f && b.area < 150f && (b.center - c).magnitude < 60f)));
                    var u = name == "White House" || name == "Lincoln Memorial" ? LongestEdge(main.rings[0]) : PrincipalAxis(main.rings[0], c);
                    var (hl, hs) = Extents(main.rings[0], c, u);
                    plan.center = c;
                    plan.u = u;
                    plan.hl = hl;
                    plan.hs = hs;
                    plan.ring = main.rings[0];
                    if (name == "Jefferson Memorial")
                    {
                        // (its middle: its dome's, the tallest of its parts)
                        RealBuilding dome = null;
                        foreach (var b in parts) if (dome == null || b.top > dome.top) dome = b;
                        if (dome != null) plan.center = dome.center;
                    }
                    if (name == "St Mary's Cathedral") plan.front = u.y >= 0f ? u : -u; // (north-south: its spires at the south end)
                    if (name == "Grace Cathedral")
                    {
                        var towers = parts.FindAll(b => b.top > 45f && b.top < 60f && b.area < 150f);
                        var fleche = parts.Find(b => b.top > 60f && b.area < 50f);
                        var mid = Vector2.zero;
                        foreach (var tw in towers) mid += tw.center;
                        plan.front = towers.Count > 0 && Vector2.Dot(mid / towers.Count - c, u) < 0f ? -u : u;
                        plan.towers = towers.Count == 2 ? (towers[0].center - towers[1].center).magnitude : 19f;
                        plan.fleche = fleche != null ? Vector2.Dot(fleche.center - c, plan.front) : -hl * 0.2f;
                    }
                    if (name == "Dubai Opera")
                    {
                        // (its bow to the Burj Khalifa)
                        var burj = landmarks.Find(x => x.name == "Burj Khalifa");
                        var to = burj != null ? new Vector2(burj.position.x - Origin.x, burj.position.z - Origin.z) - c : u;
                        plan.front = to.sqrMagnitude > 1f ? to.normalized : u;
                    }
                    main.shapeSize = name == "Lincoln Memorial" ? RealLandmarkShapes.LincolnTop : name == "White House" ? RealLandmarkShapes.WhiteHouseTop
                                   : name == "Jefferson Memorial" ? RealLandmarkShapes.JeffersonTop : name == "St Mary's Cathedral" ? RealLandmarkShapes.StMarysTop
                                   : name == "Grace Cathedral" ? RealLandmarkShapes.GraceTop : RealLandmarkShapes.OperaTop;
                    break;
                }
                case "Manhattan Bridge":
                    // Its two towers: 90 to 115 m tall, 150 to 400 m², the main span apart.
                    parts = buildings.FindAll(b => b.shape == null && b.rings.Count > 0 && b.top > 90f && b.top < 115f && b.area > 150f && b.area < 400f &&
                                                   (b.center - at).magnitude < 600f);
                    if (parts.Count != 2 || (parts[1].center - parts[0].center).magnitude < 400f || (parts[1].center - parts[0].center).magnitude > 500f)
                    {
                        Debug.LogWarning($"Repo City: the Manhattan Bridge's towers: {parts.Count} found");
                        parts.Clear();
                        break;
                    }
                    main = parts[0];
                    plan.center = parts[0].center;
                    plan.span = parts[1].center - parts[0].center;
                    main.shapeSize = RealLandmarkShapes.ManhattanTop;
                    break;
                case "ANZAC Bridge":
                {
                    // Nothing of it in the map but its road: along that, its main span either side of its point.
                    var way = RoadWay(at, 80f, 10f);
                    if (way == Vector2.zero) way = Vector2.right;
                    plan.span = way * RealLandmarkShapes.AnzacSpan;
                    return StandIn(name, at - way * (RealLandmarkShapes.AnzacSpan * 0.5f), RealLandmarkShapes.AnzacTop, plan);
                }
                case "Dubai Fountain":
                {
                    // In the lake, broadside to the Burj Khalifa.
                    var burj = landmarks.Find(x => x.name == "Burj Khalifa");
                    var to = burj != null ? new Vector2(burj.position.x - Origin.x, burj.position.z - Origin.z) - at : Vector2.up;
                    plan.u = to.sqrMagnitude > 1f ? new Vector2(-to.y, to.x).normalized : Vector2.right;
                    return StandIn(name, at, RealLandmarkShapes.FountainTop, plan);
                }
                case "El Palo Alto":
                    return StandIn(name, at, RealLandmarkShapes.RedwoodTop, plan);
                case "HP Garage":
                    // Its door to the nearest street.
                    plan.front = NearestRoad(at, 80f, out var road) && (road - at).sqrMagnitude > 1f ? (road - at).normalized : Vector2.up;
                    return StandIn(name, at, RealLandmarkShapes.GarageTop, plan);
                case "San Francisco City Hall":
                    // Its dome: the map's stack of drums over its block (from 32 m up, each under 1,400 m²); the block stays.
                    parts = buildings.FindAll(b => b.shape == null && b.rings.Count > 0 && b.bottom > 31.5f && b.area < 1400f && (b.center - at).magnitude < 25f);
                    if (parts.Count == 0) break;
                    parts.Sort((x, y) => x.bottom.CompareTo(y.bottom));
                    main = parts[0];
                    plan.center = main.center;
                    plan.foot = main.bottom;
                    main.shapeSize = RealLandmarkShapes.CityHallTop;
                    break;
                case "Stanford Stadium":
                {
                    // Its bowl: the biggest part holding its point, and every part inside it.
                    main = Holding(at, buildings, 20000f);
                    if (main == null) break;
                    var m0 = main;
                    parts = buildings.FindAll(b => b.shape == null && b.rings.Count > 0 && Contains(m0.rings[0], b.center));
                    plan.center = Centroid(main.rings[0], out _);
                    plan.ring = main.rings[0];
                    plan.u = PrincipalAxis(main.rings[0], plan.center);
                    main.shapeSize = RealLandmarkShapes.StadiumTop;
                    break;
                }
                case "Hangzhou Olympic Sports Expo Centre Stadium":
                {
                    // Its footprint: the map's base under it all, 331 by 278 m (it stays); its stands' parts give way to the bowl.
                    var foot = Holding(at, buildings, 40000f);
                    if (foot == null) break;
                    var c = Centroid(foot.rings[0], out _);
                    foreach (var s in buildings.FindAll(x => x != foot && x.shape == null && x.rings.Count > 0 && x.bottom > 1f && Contains(foot.rings[0], x.center)))
                        s.shape = name;
                    plan.ring = foot.rings[0];
                    plan.u = PrincipalAxis(foot.rings[0], c);
                    return StandIn(name, c, RealLandmarkShapes.LotusTop, plan);
                }
            }
            if (main == null || parts.Count == 0) { Debug.LogWarning($"Repo City: the map has no parts of the {name} to build its shape from"); return null; }
            foreach (var b in parts) b.shape = name;
            plans[name] = plan;
            Debug.Log($"Repo City: the {name} is built to its real shape in place of the map's {parts.Count} parts (to {main.shapeSize:0.0} m)");
            return main;
        }

        // The biggest part from the street holding a point (at least <minArea>), or, with a reach, the nearest such part's
        // whose middle is within it; never one already shaped.
        static RealBuilding Holding(Vector2 at, List<RealBuilding> buildings, float minArea, float reach = 0f)
        {
            RealBuilding best = null;
            foreach (var b in buildings)
                if (b.shape == null && b.rings.Count > 0 && b.bottom < 1f && b.area >= minArea && Contains(b.rings[0], at) && (best == null || b.area > best.area)) best = b;
            if (best != null || reach <= 0f) return best;
            float d = reach;
            foreach (var b in buildings)
                if (b.shape == null && b.rings.Count > 0 && b.bottom < 1f && b.area >= minArea && (b.center - at).magnitude < d) { d = (b.center - at).magnitude; best = b; }
            return best;
        }

        // An outline's half extents along <u> and across it, round <center>.
        static (float along, float across) Extents(Vector2[] ring, Vector2 center, Vector2 u)
        {
            var v = new Vector2(-u.y, u.x);
            float a = 0f, b = 0f;
            foreach (var q in ring) { a = Mathf.Max(a, Mathf.Abs(Vector2.Dot(q - center, u))); b = Mathf.Max(b, Mathf.Abs(Vector2.Dot(q - center, v))); }
            return (a, b);
        }

        // The way the widest road near a point runs (its nearest segment within <reach>, at least <minWidth> wide), or zero.
        Vector2 RoadWay(Vector2 at, float reach, float minWidth)
        {
            var way = Vector2.zero;
            float best = reach, widest = minWidth;
            foreach (var r in Roads)
            {
                if (r.points == null || r.width < widest - 0.01f) continue;
                for (int i = 0; i + 1 < r.points.Length; i++)
                {
                    float d = SegmentDistance(at, r.points[i], r.points[i + 1], out _);
                    if (d < best || (r.width > widest + 0.01f && d < reach)) { best = d; widest = r.width; way = (r.points[i + 1] - r.points[i]).normalized; }
                }
            }
            return way;
        }

        // The nearest point on any road within <reach>.
        bool NearestRoad(Vector2 at, float reach, out Vector2 point)
        {
            point = at;
            float best = reach;
            foreach (var r in Roads)
            {
                if (r.points == null) continue;
                for (int i = 0; i + 1 < r.points.Length; i++)
                {
                    float d = SegmentDistance(at, r.points[i], r.points[i + 1], out var q);
                    if (d < best) { best = d; point = q; }
                }
            }
            return best < reach;
        }

        static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b, out Vector2 nearest)
        {
            var ab = b - a;
            float f = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            nearest = a + ab * f;
            return (p - nearest).magnitude;
        }

        // A landmark built where the map has nothing that stands for it (a tree, a fountain, a bridge on its road; the Big
        // Lotus over its base): a stand-in for AddShapes only, never in the city's buildings (nothing of it is drawn as a
        // box; nothing moves).
        RealBuilding StandIn(string name, Vector2 at, float top, ShapePlan plan)
        {
            var s = new RealBuilding { bottom = 0f, top = top, center = at, shape = name, shapeSize = top, tile = -1 };
            s.rings.Add(new[] { at + new Vector2(1f, 1f), at + new Vector2(-1f, 1f), at + new Vector2(-1f, -1f), at + new Vector2(1f, -1f) });
            plan.center = at;
            plans[name] = plan;
            Debug.Log($"Repo City: the {name} is built to its real shape at ({at.x:0}, {at.y:0}), to {top:0.0} m");
            return s;
        }

        // An outline's longest edge's way (flat, normalized).
        static Vector2 LongestEdge(Vector2[] ring)
        {
            var u = Vector2.right;
            float longest = 0f;
            for (int i = 0; i < ring.Length; i++)
            {
                var e = ring[(i + 1) % ring.Length] - ring[i];
                if (e.magnitude > longest) { longest = e.magnitude; u = e.normalized; }
            }
            return u;
        }

        // An outline's long way: the principal axis of its points round <center>.
        static Vector2 PrincipalAxis(Vector2[] ring, Vector2 center)
        {
            double sxx = 0, syy = 0, sxy = 0;
            foreach (var q in ring) { var d = q - center; sxx += d.x * d.x; syy += d.y * d.y; sxy += d.x * d.y; }
            float a = 0.5f * Mathf.Atan2(2f * (float)sxy, (float)(sxx - syy));
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }

        // A building's new footprint, wound the way its old outline was (its walls face out the same way); its door on the
        // new edge that faces most nearly the way the old door did.
        static void Refoot(RealBuilding b, Vector2[] ring, float oldSigned)
        {
            Centroid(ring, out float signed);
            if (Mathf.Sign(signed) != Mathf.Sign(oldSigned)) Array.Reverse(ring);
            var old = b.rings[0];
            if (b.doorEdge >= 0)
            {
                var d0 = (old[(b.doorEdge + 1) % old.Length] - old[b.doorEdge]).normalized;
                var oldOut = new Vector2(d0.y, -d0.x);
                int pick = 0;
                float best = float.MinValue;
                for (int i = 0; i < ring.Length; i++)
                {
                    var d = (ring[(i + 1) % ring.Length] - ring[i]).normalized;
                    float s = Vector2.Dot(new Vector2(d.y, -d.x), oldOut);
                    if (s > best) { best = s; pick = i; }
                }
                b.doorEdge = pick;
            }
            b.rings[0] = ring;
            b.cut[0] = new bool[ring.Length];
        }

        /// <summary>The point is inside the ring (an outline, in the city's local metres: world minus Origin, x and z).</summary>
        public static bool Contains(Vector2[] ring, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
                if ((ring[i].y > p.y) != (ring[j].y > p.y) &&
                    p.x < (ring[j].x - ring[i].x) * (p.y - ring[i].y) / (ring[j].y - ring[i].y) + ring[i].x) inside = !inside;
            return inside;
        }

        // The outline's center of area, and its signed area (positive: counter-clockwise).
        static Vector2 Centroid(Vector2[] ring, out float signedArea)
        {
            double a = 0, cx = 0, cy = 0;
            for (int i = 0; i < ring.Length; i++)
            {
                var p = ring[i]; var q = ring[(i + 1) % ring.Length];
                double cross = (double)p.x * q.y - (double)q.x * p.y;
                a += cross;
                cx += (p.x + q.x) * cross;
                cy += (p.y + q.y) * cross;
            }
            signedArea = (float)(a * 0.5);
            if (Math.Abs(a) < 1e-6) { var sum = Vector2.zero; foreach (var p in ring) sum += p; return sum / ring.Length; }
            return new Vector2((float)(cx / (3.0 * a)), (float)(cy / (3.0 * a)));
        }

        // Pale code, in the consoles' text green: what the landmarks in their own shape wear.
        static readonly Color ShapeGlyphs = new Color(0.7f, 1f, 0.76f) * 0.85f;

        // The shapes, built: each in the Glow material by its vertex colors, its stone in the characters' code skin, and
        // colliders of its own where the city's tiles no longer have its walls.
        void AddShapes(List<RealBuilding> shaped, Material glow)
        {
            foreach (var b in shaped)
            {
                var at = new Vector3(b.center.x, b.bottom, b.center.y);
                if (b.shape == "Washington Monument")
                {
                    var ring = b.rings[0];
                    var u = (ring[1] - ring[0]).normalized;
                    var mesh = RealShapes.Obelisk(u, new Vector2(-u.y, u.x));
                    var go = Shape(b.shape + " (obelisk)", at, mesh, glow, 2);
                    var solid = go.AddComponent<MeshCollider>();
                    solid.convex = true; // (its windows are a hair out from its faces: one convex shape)
                    solid.sharedMesh = mesh;
                    Skin(go, mesh, new Vector2(1.1f, 1.54f));
                    Shaped.Add((b.shape, RealShapes.ObeliskTop, RealShapes.ObeliskBase, go));
                }
                else if (b.shape == "Sydney Tower")
                {
                    var mesh = RealShapes.SydneyTower(b.shapeSize);
                    var go = Shape(b.shape + " (tower)", at, mesh, glow, 4);
                    Solid(go, "Shaft", RealShapes.Prism("Sydney Tower shaft", RealShapes.SydneyShaft * 0.5f, 0f, RealShapes.SydneyTurretRoof));
                    Solid(go, "Turret", RealShapes.Prism("Sydney Tower turret", b.shapeSize, RealShapes.SydneyTurretBottom, RealShapes.SydneyTurretRoof));
                    Skin(go, mesh, new Vector2(0.4f, 0.56f));
                    Shaped.Add((b.shape, RealShapes.SydneyTop, RealShapes.SydneyShaft, go));
                }
                else if (b.shape == "CN Tower" && plans.TryGetValue(b.shape, out var cn))
                {
                    var mesh = RealLandmarkShapes.CNTower(cn.legs);
                    var go = Shape(b.shape, new Vector3(cn.center.x, 0f, cn.center.y), mesh, glow, 3);
                    Solid(go, "Core", RealShapes.Prism("CN Tower core", 10.5f, 0f, 440f, 6));
                    for (int i = 0; i < cn.legs.Length; i++)
                    {
                        var d = cn.legs[i].normalized;
                        Solid(go, $"Leg {i}", RealLandmarkShapes.SolidBox($"CN Tower leg {i}", d * 17f, d, new Vector2(-d.y, d.x), 11f, 4.5f, 0f, 120f));
                    }
                    Solid(go, "Pod", RealShapes.Prism("CN Tower pod", RealLandmarkShapes.CNPodWidest, RealLandmarkShapes.CNPodBottom, RealLandmarkShapes.CNPodTop));
                    Skin(go, mesh, new Vector2(1.6f, 2.24f));
                    Shaped.Add((b.shape, RealLandmarkShapes.CNTop, 56f, go));
                }
                else if (b.shape == "Hoover Tower" && plans.TryGetValue(b.shape, out var hoover))
                {
                    var mesh = RealLandmarkShapes.HooverTower(hoover.u);
                    var go = Shape(b.shape, new Vector3(hoover.center.x, 0f, hoover.center.y), mesh, glow, 3);
                    var v = new Vector2(-hoover.u.y, hoover.u.x);
                    float h = RealLandmarkShapes.HooverShaft * 0.5f;
                    Solid(go, "Shaft", RealLandmarkShapes.SolidBox("Hoover Tower shaft", Vector2.zero, hoover.u.normalized, v.normalized, h, h, 0f, 65f));
                    Solid(go, "Belfry", RealShapes.Prism("Hoover Tower belfry", RealLandmarkShapes.HooverBelfry * 0.54f, 65f, 81f, 8));
                    Skin(go, mesh, new Vector2(0.6f, 0.84f));
                    Shaped.Add((b.shape, RealLandmarkShapes.HooverTop, RealLandmarkShapes.HooverShaft, go));
                }
                else if (b.shape == "Coit Tower" && plans.TryGetValue(b.shape, out var coit))
                {
                    var mesh = RealLandmarkShapes.CoitTower();
                    var go = Shape(b.shape, new Vector3(coit.center.x, 0f, coit.center.y), mesh, glow, 2);
                    Solid(go, "Column", RealShapes.Prism("Coit Tower column", RealLandmarkShapes.CoitRadius, 0f, RealLandmarkShapes.CoitTop));
                    Skin(go, mesh, new Vector2(0.45f, 0.63f));
                    Shaped.Add((b.shape, RealLandmarkShapes.CoitTop, RealLandmarkShapes.CoitRadius * 2f, go));
                }
                else if (b.shape == "Brooklyn Bridge" && plans.TryGetValue(b.shape, out var bridge))
                {
                    var mesh = RealLandmarkShapes.BrooklynBridge(bridge.span);
                    var go = Shape(b.shape, new Vector3(bridge.center.x, 0f, bridge.center.y), mesh, glow, 2);
                    var along = bridge.span.normalized;
                    var across = new Vector2(-along.y, along.x);
                    foreach (var (tower, at0) in new[] { ("near", Vector2.zero), ("far", bridge.span) })
                    {
                        Solid(go, $"Tower ({tower}) base", RealLandmarkShapes.SolidBox("Bridge tower base", at0, across, along, 21.5f, 8.5f, 0f, 36f));
                        Solid(go, $"Tower ({tower}) middle pier", RealLandmarkShapes.SolidBox("Bridge pier", at0, across, along, 3.7f, 8.5f, 36f, 84f));
                        Solid(go, $"Tower ({tower}) top", RealLandmarkShapes.SolidBox("Bridge tower top", at0, across, along, 21.9f, 8.9f, 73f, 84f));
                        foreach (float s in new[] { 1f, -1f })
                            Solid(go, $"Tower ({tower}) outer pier", RealLandmarkShapes.SolidBox("Bridge pier", at0 + across * (17.7f * s), across, along, 3.8f, 8.5f, 36f, 84f));
                    }
                    Skin(go, mesh, new Vector2(1.1f, 1.54f));
                    Shaped.Add((b.shape, RealLandmarkShapes.BridgeTop, 43f, go));
                }
                else if (b.shape == "Hangzhou Grand Theatre" && plans.TryGetValue(b.shape, out var theatre))
                {
                    var mesh = RealLandmarkShapes.Loft(theatre.slices, theatre.center, theatre.u, b.shapeSize);
                    var go = Shape(b.shape, new Vector3(theatre.center.x, 0f, theatre.center.y), mesh, glow, 2);
                    var solid = go.AddComponent<MeshCollider>(); // (the shell itself: a crescent isn't convex)
                    solid.sharedMesh = mesh;
                    Skin(go, mesh, new Vector2(1.4f, 1.96f));
                    float wide = 0f;
                    foreach (var q in theatre.slices[0].ring) wide = Mathf.Max(wide, (q - theatre.center).magnitude * 2f);
                    Shaped.Add((b.shape, b.shapeSize, wide, go));
                }
                else if (AddTier2(b, glow)) { }
                else
                {
                    // The spire's last stretch, from the tallest part's roof to the tip, over that part's middle.
                    var ring = b.rings[0];
                    float half = 0f;
                    foreach (var p in ring) half = Mathf.Max(half, (p - b.center).magnitude);
                    var mesh = RealShapes.Spire(Mathf.Clamp(half * 0.6f, 0.4f, 2.2f), b.top, b.shapeSize);
                    var go = Shape(b.shape + " (spire)", new Vector3(b.center.x, 0f, b.center.y), mesh, glow, 2);
                    Shaped.Add((b.shape, b.shapeSize, half * 2f, go));
                }
            }
        }

        /// <summary>For tests: tier 3's account of every label not built to its own shape (the Nov 26 evening playtest: "no
        /// sign may point at empty ground"): its name, what's at its point, and the marker built there, if one was.</summary>
        public readonly List<(string name, string at, GameObject marker)> Markers = new List<(string, string, GameObject)>();

        // An attraction or monument by its name that's a street, square, park, district, garden or campus: the sign alone is
        // right (a building's name may hold a park's: Menlo Park City Hall, Oracle Park). And whatever its kind, an open-air
        // bowl, a turntable in the road, a lab on a pier.
        static readonly System.Text.RegularExpressions.Regex SignAlone = new System.Text.RegularExpressions.Regex(
            @"\b(street|square|park|harbour|chinatown|seaport|campus|district|gardens?|plaza|university)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly System.Text.RegularExpressions.Regex AlwaysAlone = new System.Text.RegularExpressions.Regex(
            @"\b(amphitheat\w*|turntable|wetlab)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // A monument by its name: a memorial, a statue, a fountain, the anchors on show, a well's structure.
        static readonly System.Text.RegularExpressions.Regex MonumentLike = new System.Text.RegularExpressions.Regex(
            @"\b(monument|memorial|statue|fountain|anchors|well|salute)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        // Tier 3: every other labelled building or monument has something solid at its point. Most already do: the map's own
        // building holds it (for a building, its walls within 15 m of its label count). Where nothing does, a monument gets a
        // plinth and a slab, a building a plain block of about its kind's size, in the code skin, never on a road, at a door or
        // in another building (it moves off them, up to 20 m, or its sign stands alone). Streets, squares, parks, districts,
        // gardens and campuses, and open-air fields, keep their sign alone.
        void AddMarkers(List<RealLandmarks.Landmark> landmarks, List<RealBuilding> buildings, Material glow)
        {
            Markers.Clear();
            foreach (var l in landmarks)
            {
                if (Array.IndexOf(Shapes, l.name) >= 0) continue;
                var at = new Vector2(l.position.x - Origin.x, l.position.z - Origin.z);
                bool monument = l.kind == "monument" || MonumentLike.IsMatch(l.name);
                bool named = l.kind == "attraction" || l.kind == "monument"; // (the kinds whose names say what they are)
                if (l.kind == "park" || l.kind == "college" || AlwaysAlone.IsMatch(l.name) || (named && SignAlone.IsMatch(l.name) && !MonumentLike.IsMatch(l.name)))
                {
                    Markers.Add((l.name, "its sign alone (a street, square, park, district, garden or campus, or an open-air place)", null));
                    continue;
                }
                RealBuilding holder = null;
                float nearest = float.MaxValue;
                foreach (var b in buildings)
                {
                    if (b.shape != null || b.rings.Count == 0 || b.bottom > 1f || b.top < 2.5f || (b.center - at).sqrMagnitude > 250f * 250f) continue;
                    if (Contains(b.rings[0], at)) { holder = b; break; }
                    if (!monument) nearest = Mathf.Min(nearest, RingDistance(b.rings[0], at));
                }
                if (holder != null || nearest <= 15f)
                {
                    Markers.Add((l.name, holder != null ? "its building" : $"its building, {nearest:0} m off", null));
                    continue;
                }
                if (!monument && l.kind == "stadium")
                {
                    Markers.Add((l.name, "its sign alone (an open-air field)", null));
                    continue;
                }
                float hw = 10f, hd = 7f, h = 10f;
                if (l.kind == "government" || l.kind == "townhall") { hw = 15f; hd = 10f; h = 18f; }
                else if (l.kind == "worship") { hw = 12f; hd = 8f; h = 16f; }
                else if (l.kind == "museum" || l.kind == "arts" || l.kind == "theatre") { hw = 14f; hd = 10f; h = 14f; }
                float clear = monument ? 3f : Mathf.Sqrt(hw * hw + hd * hd) + 2f;
                // Off the roads and the doors: straight away from the nearest one, a step at a time, up to 20 m.
                var spot = at;
                for (int k = 0; k < 8; k++)
                {
                    float road = RoadClearance(spot, out var offRoad), door = DoorGap(spot, out var offDoor);
                    if (road >= clear && door >= clear) break;
                    spot += road < clear ? offRoad * (clear - road + 0.5f) : offDoor * (clear - door + 0.5f);
                }
                if ((spot - at).magnitude > 20f || RoadClearance(spot, out _) < clear - 0.01f || DoorGap(spot, out _) < clear - 0.01f ||
                    buildings.Exists(b => b.shape == null && b.rings.Count > 0 && b.bottom < 1f && b.top > 2.5f && (b.center - spot).sqrMagnitude < 250f * 250f &&
                                          (Contains(b.rings[0], spot) || RingDistance(b.rings[0], spot) < (monument ? 1.6f : Mathf.Max(hw, hd)))))
                {
                    Markers.Add((l.name, "its sign alone (no room for a marker off the road)", null));
                    continue;
                }
                // Turned to the nearest road, its face to it.
                var way = RoadWay(spot, 80f, 0f);
                if (way == Vector2.zero) way = Vector2.right;
                RoadClearance(spot, out var fromRoad);
                var mesh = monument ? RealLandmarkShapes.MonumentMarker(-fromRoad) : RealLandmarkShapes.PlainBlock(way, hw, hd, h);
                var go = Shape(l.name + " (marker)", new Vector3(spot.x, 0f, spot.y), mesh, glow, 2);
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                Skin(go, mesh, monument ? new Vector2(0.12f, 0.17f) : new Vector2(0.3f, 0.42f));
                Markers.Add((l.name, monument ? "a monument's plinth and slab" : "a plain block", go));
            }
            Debug.Log($"Repo City: tier 3's labels: {string.Join("; ", Markers.ConvertAll(x => $"{x.name}: {x.at}"))}");
        }

        // How far a point is from the edge of the nearest road (negative: on it), and the way straight off it.
        float RoadClearance(Vector2 p, out Vector2 away)
        {
            away = Vector2.right;
            float best = float.MaxValue;
            foreach (var r in Roads)
            {
                if (r.points == null) continue;
                for (int i = 0; i + 1 < r.points.Length; i++)
                {
                    Vector2 a = r.points[i], b = r.points[i + 1];
                    if ((a - p).sqrMagnitude > 600f * 600f && (b - p).sqrMagnitude > 600f * 600f) continue;
                    float d = SegmentDistance(p, a, b, out var q) - r.width * 0.5f;
                    if (d < best)
                    {
                        best = d;
                        away = (p - q).sqrMagnitude > 1e-4f ? (p - q).normalized : new Vector2(-(b - a).y, (b - a).x).normalized;
                    }
                }
            }
            return best;
        }

        // How far a point is from the nearest tower's door, and the way straight away from it.
        float DoorGap(Vector2 p, out Vector2 away)
        {
            away = Vector2.right;
            float best = float.MaxValue;
            foreach (var d in Doors)
            {
                var q = new Vector2(d.position.x - Origin.x, d.position.z - Origin.z);
                float g = (p - q).magnitude;
                if (g < best) { best = g; away = g > 1e-3f ? (p - q) / g : Vector2.right; }
            }
            return best;
        }

        // How far a point is from an outline's nearest edge.
        static float RingDistance(Vector2[] ring, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < ring.Length; i++) best = Mathf.Min(best, SegmentDistance(p, ring[i], ring[(i + 1) % ring.Length], out _));
            return best;
        }

        // Tier 2's shapes (RealLandmarkShapes.Tier2): each built where its plan puts it, a collider of its own mesh (the
        // tree: its trunk; the fountain: none), its code skin. False for a shape that isn't one of them.
        bool AddTier2(RealBuilding b, Material glow)
        {
            plans.TryGetValue(b.shape, out var p);
            if (p == null && b.shape != "Old Post Office Tower") return false;
            Mesh mesh;
            var at = p != null ? p.center : b.center;
            float top, wide;
            var cell = new Vector2(0.32f, 0.45f);
            switch (b.shape)
            {
                case "Rogers Centre":
                    mesh = RealLandmarkShapes.RogersCentre(p.ring, p.center, Vector2.up);
                    top = RealLandmarkShapes.RogersTop;
                    wide = Extents(p.ring, p.center, Vector2.right).along * 2f;
                    cell = new Vector2(0.8f, 1.12f);
                    break;
                case "Toronto City Hall":
                    mesh = RealLandmarkShapes.CouncilSaucer(p.foot);
                    top = RealLandmarkShapes.SaucerTop;
                    wide = RealLandmarkShapes.SaucerRadius * 2f;
                    break;
                case "Lincoln Memorial":
                    mesh = RealLandmarkShapes.LincolnMemorial(p.u, Vector2.right);
                    top = RealLandmarkShapes.LincolnTop;
                    wide = 61.5f;
                    break;
                case "White House":
                    mesh = RealLandmarkShapes.WhiteHouse(p.u, Vector2.up);
                    top = RealLandmarkShapes.WhiteHouseTop;
                    wide = 51.2f;
                    break;
                case "Jefferson Memorial":
                    mesh = RealLandmarkShapes.JeffersonMemorial(Vector2.up);
                    top = RealLandmarkShapes.JeffersonTop;
                    wide = (RealLandmarkShapes.JeffersonRadius + 9f) * 2f;
                    break;
                case "Old Post Office Tower":
                {
                    var u = LongestEdge(b.rings[0]);
                    var (hu, hv) = Extents(b.rings[0], b.center, u);
                    mesh = RealLandmarkShapes.PostOfficeTower(u, hu, hv);
                    top = RealLandmarkShapes.PostTowerTop;
                    wide = hu * 2f;
                    cell = new Vector2(0.36f, 0.5f);
                    break;
                }
                case "ANZAC Bridge":
                    mesh = RealLandmarkShapes.AnzacBridge(p.span);
                    top = RealLandmarkShapes.AnzacTop;
                    wide = 32.2f;
                    cell = new Vector2(0.55f, 0.77f);
                    break;
                case "St Mary's Cathedral":
                    mesh = RealLandmarkShapes.StMarysCathedral(p.front, p.hl, p.hs);
                    top = RealLandmarkShapes.StMarysTop;
                    wide = p.hl * 2f;
                    break;
                case "Manhattan Bridge":
                    mesh = RealLandmarkShapes.ManhattanBridge(p.span);
                    top = RealLandmarkShapes.ManhattanTop;
                    wide = 37f;
                    cell = new Vector2(0.55f, 0.77f);
                    break;
                case "Dubai Opera":
                    mesh = RealLandmarkShapes.DubaiOpera(p.ring, p.center, p.front);
                    top = RealLandmarkShapes.OperaTop;
                    wide = p.hl * 2f;
                    break;
                case "Dubai Fountain":
                    mesh = RealLandmarkShapes.DubaiFountain(p.u);
                    top = RealLandmarkShapes.FountainTop;
                    wide = 275f;
                    break;
                case "San Francisco City Hall":
                    mesh = RealLandmarkShapes.CityHallDome(p.foot);
                    top = RealLandmarkShapes.CityHallTop;
                    wide = RealLandmarkShapes.CityHallDomeRadius * 2f;
                    break;
                case "Grace Cathedral":
                    mesh = RealLandmarkShapes.GraceCathedral(p.front, p.hl, p.hs, p.towers, p.fleche);
                    top = RealLandmarkShapes.GraceTop;
                    wide = p.hl * 2f;
                    break;
                case "El Palo Alto":
                    mesh = RealLandmarkShapes.ElPaloAlto();
                    top = RealLandmarkShapes.RedwoodTop;
                    wide = 2.3f;
                    cell = new Vector2(0.14f, 0.2f);
                    break;
                case "HP Garage":
                    mesh = RealLandmarkShapes.HPGarage(p.front);
                    top = RealLandmarkShapes.GarageTop;
                    wide = 3.7f;
                    cell = new Vector2(0.14f, 0.2f);
                    break;
                case "Stanford Stadium":
                    mesh = RealLandmarkShapes.StanfordStadium(p.ring, p.center, p.u, Vector2.left);
                    top = RealLandmarkShapes.StadiumTop;
                    wide = Extents(p.ring, p.center, p.u).along * 2f;
                    cell = new Vector2(0.8f, 1.12f);
                    break;
                case "Hangzhou Olympic Sports Expo Centre Stadium":
                    mesh = RealLandmarkShapes.BigLotus(p.ring, p.center, p.u);
                    top = RealLandmarkShapes.LotusTop;
                    wide = Extents(p.ring, p.center, p.u).along * 2f;
                    cell = new Vector2(0.8f, 1.12f);
                    break;
                default:
                    return false;
            }
            var go = Shape(b.shape, new Vector3(at.x, 0f, at.y), mesh, glow, 2);
            // (no collider for the fountain's water, nor for the ANZAC Bridge: the map's road runs on the water where its deck is,
            // so its pylons' feet would stand in the road)
            if (b.shape == "El Palo Alto") Solid(go, "Trunk", RealShapes.Prism("El Palo Alto's trunk", 1.15f, 0f, 24f, 7));
            else if (b.shape != "Dubai Fountain" && b.shape != "ANZAC Bridge") go.AddComponent<MeshCollider>().sharedMesh = mesh;
            if (b.shape != "Dubai Fountain") Skin(go, mesh, cell);
            Shaped.Add((b.shape, top, wide, go));
            return true;
        }

        GameObject Shape(string name, Vector3 at, Mesh mesh, Material glow, int parts)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            var mats = new Material[parts];
            for (int i = 0; i < parts; i++) mats[i] = glow;
            r.sharedMaterials = mats;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        static void Solid(GameObject shape, string name, Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(shape.transform, false);
            var c = go.AddComponent<MeshCollider>();
            c.convex = true;
            c.sharedMesh = mesh;
        }

        // The code skin over a shape's stone (its mesh's first part): the characters' glyphs, a stone's size.
        void Skin(GameObject shape, Mesh mesh, Vector2 cell)
        {
            if (CodeSkin == null) return;
            var skin = new GameObject("Code skin");
            skin.transform.SetParent(shape.transform, false);
            skin.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = skin.AddComponent<MeshRenderer>();
            var mat = new Material(CodeSkin) { name = $"{shape.name} code skin" };
            mat.SetTexture("_GlyphTex", GlyphAtlas.Texture);
            mat.SetColor("_Color", ShapeGlyphs);
            mat.SetVector("_CellSize", new Vector4(cell.x, cell.y, 0f, 0f));
            mat.SetFloat("_Density", 0.7f);
            mat.SetFloat("_FlickerRate", 1.5f);
            mat.SetFloat("_Fill", 0.05f);
            mat.SetFloat("_RimStrength", 0.25f);
            mat.SetFloat("_PulseSpeed", 0.05f);
            mat.SetFloat("_Integrity", 1f);
            mat.SetVector("_UpAxis", new Vector4(0f, 0f, 1f, 0f));
            mat.SetFloat("_FarAverage", 1f); // far off, the glyphs blend into an even glow instead of flickering
            r.sharedMaterials = new[] { mat }; // the first part only: the stone
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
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

        // A file of the build's (the web build: a download from its server): tried a few times, each with a timeout so a
        // stalled one can't hold a trip behind the black fade; null if every try failed.
        static IEnumerator Fetch(string relative, Action<byte[]> done)
        {
            string path = Application.streamingAssetsPath + "/" + relative;
            if (!path.Contains("://")) path = new Uri(path).AbsoluteUri; // the editor and desktop: a file path
            bool failOnPurpose = TestFailCity.Length > 0 && relative.StartsWith($"RealCities/{TestFailCity}/") && ++testRequests > TestFailFrom;
            for (int attempt = 1; attempt <= FetchTries; attempt++)
            {
                using (var req = UnityWebRequest.Get(failOnPurpose ? path + ".unreachable" : path))
                {
                    req.timeout = FetchTimeout;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success) { done(req.downloadHandler.data); yield break; }
                    FetchFailures++;
                    Debug.LogWarning($"Repo City: download {attempt} of {FetchTries} failed: {relative} ({req.error})");
                }
                if (attempt < FetchTries) yield return new WaitForSecondsRealtime(RetryWait * attempt);
            }
            done(null);
        }
    }
}
