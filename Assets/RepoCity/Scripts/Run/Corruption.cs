using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RepoCity.Run
{
    /// <summary>
    /// Corruption hazards in a real city during a run: the brief's "localized shader-based hazard volumes". Each is a
    /// red dome (the energy-shield Shader Graph from daniel-ilett/shaders-stylised-shield, MIT) that warns for 3 s with
    /// a ring on the street while it grows, then takes Integrity off Repo Man while he's inside it, then fades.
    /// There are none in the stable window, and more, more often and stronger in each later stage. They come up on open
    /// street ahead of Repo Man, toward his objective, and never over the extraction point, a contract's door or the spot
    /// he came out at. Inside buildings he's safe. Everything runs on scaled time, so pausing freezes it.
    /// It updates before the run director, so a frame's damage is on the HUD (and ends the run) that same frame.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public class CorruptionField : MonoBehaviour
    {
        public const float WarningSeconds = 3f, FadeSeconds = 1f;
        /// <summary>Integrity lost per second inside an active dome, by stage (the stable window has no hazards).</summary>
        public static readonly float[] DamagePerSecond = { 12f, 12f, 15f, 18f };
        static readonly int[] MaxHazards = { 0, 2, 4, 6 };
        static readonly Vector2[] Interval = { default, new Vector2(12f, 18f), new Vector2(7f, 10f), new Vector2(4f, 6f) };
        static readonly Vector2[] Lifetime = { new Vector2(10f, 14f), new Vector2(10f, 14f), new Vector2(12f, 16f), new Vector2(14f, 18f) };
        static readonly Color Red = new Color(0.973f, 0.318f, 0.286f);
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), EmissionId = Shader.PropertyToID("_EmissionColor");

        public enum Phase { Warning, Active, Fading }

        public class Hazard
        {
            public Vector3 center;
            public float radius, age, life;
            public Phase phase;
            public GameObject dome, ring;
            public Material material;
            /// <summary>A rolling dome's street route (empty: it stands), and how far along it is.</summary>
            public readonly List<Vector3> route = new List<Vector3>();
            public int routeAt;
            public float reroute;
        }

        readonly List<Hazard> hazards = new List<Hazard>();
        readonly List<(Vector3 at, float clear)> keepClear = new List<(Vector3, float)>();
        public IReadOnlyList<Hazard> Hazards => hazards;
        /// <summary>A dome came up (the run director's mission lines watch for the first).</summary>
        public event System.Action<Hazard> Spawned;
        /// <summary>Repo Man is inside an active dome this frame, losing Integrity.</summary>
        public bool Hurting { get; private set; }
        /// <summary>The shield material loaded (false: the domes fall back to the plain glow material).</summary>
        public bool ShieldLook => shield != null;
        /// <summary>The city's Noise (CityNoise.Scale): fewer domes, further apart, in a quieter city.</summary>
        public float NoiseScale { get; set; } = 1f;
        /// <summary>Domes roll along the streets toward Repo Man (a mission's rumor storms) instead of standing.</summary>
        public bool Rolling { get; set; }
        /// <summary>No new domes from now on (a mission's storms stop when the mast making them is silenced), and the
        /// storms' walls come down.</summary>
        public bool Calm
        {
            get => calm;
            set { calm = value; if (value) ClearWalls(); }
        }
        bool calm;
        /// <summary>A rolling dome's pace: about a brisk walk, so a run outpaces it and a walk doesn't.</summary>
        public const float RollSpeed = 2.6f;

        RepoCityGame game;
        RunDirector director;
        Material shield;
        float nextSpawn;

        public void Init(RepoCityGame owner, RunDirector runs)
        {
            game = owner;
            director = runs;
            shield = Resources.Load<Material>("HazardShield");
            if (shield == null) Debug.LogWarning("Repo City: Resources/HazardShield is missing (run Set Up City Scene); corruption domes use the plain glow.");
        }

        /// <summary>A spot no dome may cover, with this much room around it (the exit, a contract door, the arrival).</summary>
        public void KeepClear(Vector3 at, float clear)
        {
            keepClear.Add((at, clear));
            for (int i = hazards.Count - 1; i >= 0; i--)
                if (Flat(hazards[i].center - at) < hazards[i].radius + clear) Remove(i);
        }

        /// <summary>No hazards, nothing kept clear: a run ended (or a new one starts).</summary>
        public void Clear()
        {
            Calm = false;
            ClearWalls();
            for (int i = hazards.Count - 1; i >= 0; i--) Remove(i);
            keepClear.Clear();
            Hurting = false;
            nextSpawn = 0f;
        }

        void Remove(int i)
        {
            var h = hazards[i];
            if (h.dome != null) Destroy(h.dome);
            if (h.ring != null) Destroy(h.ring);
            if (h.material != null) Destroy(h.material);
            hazards.RemoveAt(i);
        }

        void Update()
        {
            Hurting = false;
            RiseWalls();
            var s = director.Session;
            if (s == null || !s.ClockRunning || !game.InRealCity) return;
            int stage = s.Stage;
            int most = Mathf.Max(1, Mathf.RoundToInt(MaxHazards[stage] * NoiseScale));
            if (stage > 0 && !Calm && hazards.Count < most && Time.time >= nextSpawn)
            {
                nextSpawn = Time.time + 1f; // set first: a spot not found (or a spawn that fails) tries again in a second, not every frame
                if (TrySpawn(stage)) nextSpawn = Time.time + Random.Range(Interval[stage].x, Interval[stage].y) / Mathf.Max(0.2f, NoiseScale);
            }

            var player = game.Player.transform.position;
            for (int i = hazards.Count - 1; i >= 0; i--)
            {
                var h = hazards[i];
                h.age += Time.deltaTime;
                if (h.phase == Phase.Warning && h.age >= WarningSeconds) h.phase = Phase.Active;
                if (h.phase == Phase.Active && h.age >= WarningSeconds + h.life) h.phase = Phase.Fading;
                if (h.phase == Phase.Fading && h.age >= WarningSeconds + h.life + FadeSeconds) { Remove(i); continue; }
                if (Rolling && h.phase != Phase.Fading) Roll(h, player);
                Animate(h);
                if (h.phase == Phase.Active && !game.Inside && Contains(h, player)) Hurting = true;
            }
            if (Hurting) s.Damage(DamagePerSecond[stage] * Time.deltaTime);
        }

        // A rolling dome follows the street graph toward where Repo Man is, a few seconds at a time, and stops short of
        // the spots kept clear (the uplinks, contract doors, transmitters) and of other domes.
        void Roll(Hazard h, Vector3 player)
        {
            var graph = director.Squad.Graph;
            if (graph == null) return;
            h.reroute -= Time.deltaTime;
            if (h.routeAt >= h.route.Count || h.reroute <= 0f)
            {
                h.reroute = 6f;
                h.routeAt = 0;
                if (!graph.Route(h.center, player, h.route)) h.route.Clear();
            }
            if (h.routeAt >= h.route.Count) return;
            var next = h.route[h.routeAt];
            next.y = h.center.y;
            var step = next - h.center;
            float dist = Flat(step);
            if (dist < 0.3f) { h.routeAt++; return; }
            var moved = h.center + step / dist * Mathf.Min(dist, RollSpeed * Time.deltaTime);
            foreach (var (at, clear) in keepClear)
                if (Flat(moved - at) < h.radius + clear) { h.route.Clear(); return; }
            foreach (var other in hazards)
                if (other != h && Flat(moved - other.center) < (h.radius + other.radius) * 0.8f) { h.route.Clear(); return; }
            var delta = moved - h.center;
            h.center = moved;
            h.dome.transform.position += delta;
            h.ring.transform.position += delta;
        }

        /// <summary>Repo Man (or any point) is inside this dome.</summary>
        public static bool Contains(Hazard h, Vector3 p) => Flat(p - h.center) < h.radius * 0.95f && p.y < h.center.y + h.radius;

        // A spot ahead of Repo Man, toward his objective: on open ground (not a roof, no wall at head height), clear of
        // him, of the spots kept clear and of other domes. A spot on a named street wins, so domes block routes.
        bool TrySpawn(int stage)
        {
            var from = game.OutdoorPosition;
            var dir = director.ObjectivePosition(out bool hasObjective) - from;
            dir.y = 0f;
            if (!hasObjective || dir.sqrMagnitude < 1f) dir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            dir.Normalize();
            var side = new Vector3(dir.z, 0f, -dir.x);
            float radius = Random.Range(6f, 8.5f) + stage;
            bool found = false, onStreet = false;
            Vector3 best = default;
            for (int attempt = 0; attempt < 18 && !(found && onStreet); attempt++)
            {
                var p = from + dir * Random.Range(30f, 110f) + side * Random.Range(-30f, 30f);
                if (!OpenGround(ref p) || !Free(p, radius, from)) continue;
                bool street = game.Real != null && game.Real.Names != null && game.Real.Names.NameAt(p, 8f, out _) != null;
                if (!found || (street && !onStreet)) { best = p; found = true; onStreet = street; }
            }
            if (found) Spawn(best, radius, warning: true);
            return found;
        }

        /// <summary>Street level at p (moved to it), with nothing at head height: not a roof, not in a wall.</summary>
        public static bool OpenGround(ref Vector3 p)
        {
            if (!Physics.Raycast(new Vector3(p.x, 1200f, p.z), Vector3.down, out var hit, 1400f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (hit.point.y > 1f) return false; // a roof
            p.y = hit.point.y;
            return !Physics.CheckSphere(p + Vector3.up * 1.6f, 1.2f, ~0, QueryTriggerInteraction.Ignore); // a wall
        }

        /// <summary>
        /// For tests and shots: a spot on open street outside a dome with a clear view of it, and room behind for the
        /// camera. It searches around the dome, starting from the side facing <paramref name="toward"/>.
        /// </summary>
        public static bool ViewSpot(Hazard h, Vector3 toward, out Vector3 spot)
        {
            var side = toward - h.center;
            side.y = 0f;
            side = side.sqrMagnitude < 0.01f ? Vector3.back : side.normalized;
            foreach (float angle in new[] { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 115f, -115f, 150f, -150f, 180f })
                foreach (float gap in new[] { 14f, 10f, 20f })
                {
                    var dir = Quaternion.Euler(0f, angle, 0f) * side;
                    var p = h.center + dir * (h.radius + gap);
                    var behind = p + dir * 5f;
                    if (!OpenGround(ref p) || !OpenGround(ref behind)) continue;
                    var eye = p + Vector3.up * 1.7f;
                    var to = h.center + Vector3.up * (h.radius * 0.5f) - eye;
                    if (Physics.Raycast(eye, to.normalized, to.magnitude - h.radius * 0.8f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    spot = p;
                    return true;
                }
            spot = h.center + side * (h.radius + 14f);
            return false;
        }

        bool Free(Vector3 p, float radius, Vector3 player)
        {
            if (Flat(p - player) < radius + 6f) return false;
            foreach (var (at, clear) in keepClear) if (Flat(p - at) < radius + clear) return false;
            foreach (var h in hazards) if (Flat(p - h.center) < (radius + h.radius) * 0.8f) return false;
            return true;
        }

        /// <summary>A dome at this spot (the run director, and tests). Without a warning it's active at once.</summary>
        public Hazard Spawn(Vector3 center, float radius, bool warning = true)
        {
            int stage = Mathf.Clamp(director.Session.Stage, 0, Lifetime.Length - 1);
            var h = new Hazard
            {
                center = center, radius = radius, phase = warning ? Phase.Warning : Phase.Active, age = warning ? 0f : WarningSeconds,
                life = Random.Range(Lifetime[stage].x, Lifetime[stage].y),
            };
            h.dome = BuildDome(center, radius, shield != null ? shield : game.glowMaterial, out h.material);
            h.ring = BuildRing(center, radius, game.glowMaterial);
            hazards.Add(h);
            Animate(h);
            Spawned?.Invoke(h);
            return h;
        }

        /// <summary>
        /// A dome: the top of a sphere standing on the street, so the shield's intersection glow draws a ring on the road,
        /// in its own copy of the material (each dome fades on its own). It hurts, it doesn't block: no collider.
        /// </summary>
        public static GameObject BuildDome(Vector3 center, float radius, Material template, out Material instance)
        {
            var dome = new GameObject("Corruption hazard");
            dome.AddComponent<MeshFilter>().sharedMesh = DomeMesh();
            dome.transform.position = center;
            dome.transform.localScale = Vector3.one * radius * 2f;
            var renderer = dome.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            instance = new Material(template) { name = "Hazard shield (instance)" };
            renderer.sharedMaterial = instance;
            return dome;
        }

        static Mesh domeMesh;

        // A unit dome (radius 0.5, like Unity's sphere primitive, with the same UVs: u around, v from the bottom pole to
        // the top, which the shield graph's scan lines follow), from a little under the equator, for sloping streets, to
        // the top; the rest would be underground. Our own mesh because CreatePrimitive adds a SphereCollider, and web
        // builds strip that class out, since nothing else in the game uses it.
        static Mesh DomeMesh()
        {
            if (domeMesh != null) return domeMesh;
            const int around = 48, up = 16;
            const float lowest = -15f;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (int j = 0; j <= up; j++)
            {
                float lat = Mathf.Lerp(lowest, 90f, j / (float)up) * Mathf.Deg2Rad;
                float y = Mathf.Sin(lat), ring = Mathf.Cos(lat);
                for (int i = 0; i <= around; i++)
                {
                    float lon = i * Mathf.PI * 2f / around;
                    var n = new Vector3(Mathf.Cos(lon) * ring, y, Mathf.Sin(lon) * ring);
                    vertices.Add(n * 0.5f);
                    normals.Add(n);
                    uvs.Add(new Vector2(i / (float)around, 0.5f + lat / Mathf.PI));
                }
            }
            for (int j = 0; j < up; j++)
                for (int i = 0; i < around; i++)
                {
                    int a = j * (around + 1) + i, b = a + around + 1;
                    triangles.Add(a); triangles.Add(b); triangles.Add(a + 1);
                    triangles.Add(a + 1); triangles.Add(b); triangles.Add(b + 1);
                }
            domeMesh = new Mesh { name = "Corruption dome" };
            domeMesh.SetVertices(vertices);
            domeMesh.SetNormals(normals);
            domeMesh.SetUVs(0, uvs);
            domeMesh.SetTriangles(triangles, 0);
            domeMesh.RecalculateBounds();
            return domeMesh;
        }

        /// <summary>The warning ring on the street: the extraction ring's build, in red.</summary>
        public static GameObject BuildRing(Vector3 at, float radius, Material glowMaterial)
        {
            var kit = new MeshKit();
            var glow = Red.linear * 3f;
            int segments = Mathf.Clamp(Mathf.RoundToInt(radius * 4f), 20, 48);
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
                kit.Box(p + Vector3.up * 0.06f, new Vector3(radius * 2f * Mathf.PI / segments * 0.7f, 0.12f, 0.25f),
                        Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a))), glow);
            }
            var go = kit.Spawn("Corruption warning ring", null, glowMaterial);
            go.transform.position = at;
            return go;
        }

        /// <summary>Sets a dome's copy of the shield material to this strength (0 gone, 1 full) against the template's colors.</summary>
        public static void SetStrength(Material instance, Material template, float strength)
        {
            if (template == null || !template.HasProperty(BaseColorId)) return;
            var b = template.GetColor(BaseColorId);
            b.a *= strength;
            instance.SetColor(BaseColorId, b);
            if (template.HasProperty(EmissionId)) instance.SetColor(EmissionId, template.GetColor(EmissionId) * strength);
        }

        // Warning: the dome grows faint while the ring flashes. Active: full strength. Fading: it shrinks away.
        void Animate(Hazard h)
        {
            float size, strength;
            if (h.phase == Phase.Warning) { float k = h.age / WarningSeconds; size = Mathf.Lerp(0.25f, 1f, k * k); strength = 0.25f + 0.2f * k; }
            else if (h.phase == Phase.Active) { size = 1f; strength = 1f; }
            else { float k = (h.age - WarningSeconds - h.life) / FadeSeconds; size = Mathf.Lerp(1f, 0.6f, k); strength = 1f - k; }
            h.dome.transform.localScale = Vector3.one * (h.radius * 2f * size);
            if (shield != null) SetStrength(h.material, shield, strength);
            float flash = h.phase == Phase.Warning ? (Mathf.Sin(h.age * 14f) > 0f ? 1f : 0.3f) : h.phase == Phase.Active ? 1f : 1f - strength;
            h.ring.transform.localScale = new Vector3(flash > 0.5f ? 1f : 0.97f, 1f, flash > 0.5f ? 1f : 0.97f);
            h.ring.SetActive(h.phase != Phase.Fading || strength > 0.3f);
        }

        // ---------- the storms' walls (a rolling mission's Critical overwrite) ----------

        /// <summary>A red wall across a street. It's solid: Repo Man has to go round.</summary>
        public class Wall
        {
            public Vector3 at;
            public float width, age;
            public GameObject root;
        }

        public const float WallHeight = 7f, WallRiseSeconds = 1f;
        const int StreetsMask = 1 << 0; // Default: the buildings and the ground
        readonly List<Wall> walls = new List<Wall>();
        public IReadOnlyList<Wall> Walls => walls;

        /// <summary>
        /// The rumor storms close streets (the gameplay plan, section 3, item 8: in Critical overwrite 2-3 street edges
        /// become impassable red walls): along Repo Man's street route to his objective, from 40 m ahead and at least 45 m
        /// apart, never on him or on a spot kept clear (the uplinks, doors, the arrival). Returns how many rose.
        /// </summary>
        public int RaiseWalls(int count)
        {
            var graph = director.Squad.Graph;
            var from = game.OutdoorPosition;
            var to = director.ObjectivePosition(out bool has);
            var route = new List<Vector3>();
            bool routed = graph != null && has && graph.Route(from, to, route) && route.Count >= 2;
            // An objective off the streets (page 14 in the middle of the Mall): toward the street nearest it.
            if (!routed && graph != null && has && graph.NearestStreet(to, 500f, out var street))
                routed = graph.Route(from, street, route) && route.Count >= 2;
            int raised = 0;
            float along = 0f, next = 40f;
            wallTries = wallNear = wallKept = wallGround = 0;
            for (int i = 1; routed && i < route.Count && raised < count; i++)
            {
                var a = route[i - 1];
                var b = route[i];
                float seg = Flat(b - a);
                if (seg < 0.01f) continue;
                while (next <= along + seg && raised < count)
                {
                    var dir = b - a;
                    dir.y = 0f;
                    if (TryWall(Vector3.Lerp(a, b, (next - along) / seg), dir.normalized, from)) { raised++; next += 45f; }
                    else next += 12f;
                }
                along += seg;
            }
            WallReport = $"street graph {(graph != null ? "built" : "missing")}, objective {(has ? $"{Flat(to - from):0} m away" : "none")}, " +
                         $"route {(routed ? $"{route.Count} points, {along:0} m" : "none")}, spots tried {wallTries} (not open ground {wallGround}, " +
                         $"too near him {wallNear}, kept clear {wallKept}), {raised} raised";
            return raised;
        }

        /// <summary>For tests: how the last RaiseWalls went.</summary>
        public string WallReport { get; private set; } = "";
        int wallTries, wallNear, wallKept, wallGround;

        /// <summary>The walls come down (the Final window, a calmed storm, the run's end).</summary>
        public void ClearWalls()
        {
            foreach (var w in walls) if (w.root != null) Destroy(w.root);
            walls.Clear();
        }

        bool TryWall(Vector3 p, Vector3 dir, Vector3 player)
        {
            wallTries++;
            if (!OpenGround(ref p)) { wallGround++; return false; }
            if (Flat(p - player) < 25f) { wallNear++; return false; }
            foreach (var (at, clear) in keepClear) if (Flat(p - at) < clear + 14f) { wallKept++; return false; }
            foreach (var w in walls) if (Flat(p - w.at) < 30f) return false;
            // Across the street, from the building on one side to the one on the other (at most 22 m each way).
            var side = new Vector3(dir.z, 0f, -dir.x);
            var chest = p + Vector3.up * 1.5f;
            float left = Physics.Raycast(chest, -side, out var hl, 22f, StreetsMask, QueryTriggerInteraction.Ignore) ? hl.distance : 22f;
            float right = Physics.Raycast(chest, side, out var hr, 22f, StreetsMask, QueryTriggerInteraction.Ignore) ? hr.distance : 22f;
            float width = left + right + 1f; // a little into the buildings, so there's no gap at either end
            var center = p + side * ((right - left) * 0.5f);
            walls.Add(new Wall { at = center, width = width, root = BuildWall(center, dir, width) });
            return true;
        }

        // A lattice of glowing red bars (see-through, like the rest of the city's code), on a solid box collider.
        GameObject BuildWall(Vector3 center, Vector3 dir, float width)
        {
            var kit = new MeshKit();
            var glow = Red.linear * 2.6f;
            int columns = Mathf.Max(2, Mathf.RoundToInt(width / 1.5f));
            for (int i = 0; i <= columns; i++)
                kit.Box(new Vector3(-width * 0.5f + width * i / columns, WallHeight * 0.5f, 0f), new Vector3(0.12f, WallHeight, 0.12f), glow);
            for (float y = 0.5f; y < WallHeight; y += 1f)
                kit.Box(new Vector3(0f, y, 0f), new Vector3(width, 0.08f, 0.08f), glow * 0.8f);
            kit.Box(new Vector3(0f, WallHeight, 0f), new Vector3(width, 0.2f, 0.2f), glow * 1.4f);
            var go = kit.Spawn("Storm wall", null, game.glowMaterial);
            go.transform.SetPositionAndRotation(center, Quaternion.LookRotation(dir));
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, WallHeight * 0.5f, 0f);
            box.size = new Vector3(width, WallHeight, 0.6f);
            go.transform.localScale = new Vector3(1f, 0.01f, 1f);
            return go;
        }

        // Each wall rises out of the street over a second.
        void RiseWalls()
        {
            foreach (var w in walls)
            {
                if (w.root == null || w.age >= WallRiseSeconds) continue;
                w.age += Time.deltaTime;
                float k = Mathf.Clamp01(w.age / WallRiseSeconds);
                w.root.transform.localScale = new Vector3(1f, Mathf.Max(0.01f, k * k * (3f - 2f * k)), 1f);
            }
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
    }
}
