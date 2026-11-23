using System;
using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    /// <summary>
    /// A mission's Overwriters (only missions have them: browsing in free roam is safe). How many by stage (1 / 2 / 4 / 6),
    /// where they patrol (loops on the streets near the contracts and the exit, from a StreetGraph of the run's area),
    /// one street search a frame between them (a web build runs on one thread), the loud extraction (all of them head
    /// for the ring), the Revert pulse (stuns those within 8 m), and touching Repo Man: the run director takes the hit
    /// (Integrity, a dropped item, the push), then 2 s of grace.
    /// </summary>
    public class OverwriterSquad : MonoBehaviour
    {
        public static readonly int[] PerStage = { 1, 2, 4, 6 };
        public const float GraphRadius = 750f, PatrolRadius = 90f, Grace = 2f, RevertRange = 8f, HitDamage = 30f;
        const float SpawnAway = 70f;

        public readonly List<Overwriter> Agents = new List<Overwriter>();
        public StreetGraph Graph { get; private set; }
        public bool Running => Graph != null && game.InRealCity && (director.Session.ClockRunning || Incident);
        /// <summary>Awake outside a run: a transmitter's hold woke some in free roam.</summary>
        public bool Incident { get; private set; }
        /// <summary>The city's Noise (CityNoise.Scale): how many of a stage's Overwriters come.</summary>
        public float NoiseScale { get; set; } = 1f;
        public float Ground { get; private set; }
        public Vector3 TargetPosition => game.Player.transform.position;
        public bool TargetInside => game.Inside;
        public bool TargetRunning => targetSpeed > 5f;
        /// <summary>Where Repo Man went in (the door they wait at).</summary>
        public Vector3 DoorPosition => game.OutdoorPosition;
        /// <summary>Seconds of being seen to fill a detection meter (stealth upgrades raise it).</summary>
        public float DetectSeconds { get; set; } = 1f;
        /// <summary>A mission's fixed patrol count, whatever the stage (0: by stage, 1 / 2 / 4 / 6).</summary>
        public int FixedCount { get; set; }
        /// <summary>How many the stage (or the mission) calls for right now.</summary>
        public int Wanted => !director.Session.ClockRunning ? 0 : FixedCount > 0 ? FixedCount
                           : Mathf.Max(1, Mathf.RoundToInt(PerStage[Mathf.Clamp(director.Session.Stage, 0, PerStage.Length - 1)] * NoiseScale));
        public int Chasing { get { int n = 0; foreach (var a in Agents) if (a.Current == Overwriter.State.Chase) n++; return n; } }
        public int Hits { get; private set; }

        /// <summary>Raised when one touches Repo Man (outside the grace period).</summary>
        public event Action<Overwriter> HitRepoMan;
        public event Action<Overwriter> Noticing, Spotting, Losing, Waiting;

        RepoCityGame game;
        RunDirector director;
        Material cone;
        int targetLayer;
        readonly List<Vector3> anchors = new List<Vector3>();
        readonly Queue<(Overwriter who, Vector3 goal)> searches = new Queue<(Overwriter, Vector3)>();
        readonly List<Vector3> found = new List<Vector3>();
        System.Random random = new System.Random(7);
        float graceUntil, targetSpeed;
        Vector3 lastTarget;

        public void Init(RepoCityGame owner, RunDirector runs, int repoManLayer)
        {
            game = owner;
            director = runs;
            targetLayer = repoManLayer;
            // The sight cone: Shaders/SightCone, a faint red fan (one material for all of them). Without it, the hazard
            // domes' shield, fainter.
            cone = Resources.Load<Material>("SightCone");
            if (cone != null) return;
            var shield = Resources.Load<Material>("HazardShield");
            if (shield != null)
            {
                cone = new Material(shield) { name = "Overwriter sight (instance)" };
                CorruptionField.SetStrength(cone, shield, 0.55f);
            }
            else cone = game.glowMaterial;
        }

        /// <summary>A mission starts: the streets around Repo Man, and the spots to patrol near (contract doors, the exit).</summary>
        public void Begin(Vector3 arrival, IEnumerable<Vector3> patrolAround, int seed)
        {
            Clear();
            random = new System.Random(seed);
            Ground = arrival.y - 0.1f;
            Graph = new StreetGraph(game.Real.Roads, RealCity.Origin, arrival, GraphRadius);
            anchors.AddRange(patrolAround);
            lastTarget = TargetPosition;
        }

        /// <summary>Free roam: the streets around a spot, for Overwriters a transmitter wakes (no run, no clock).</summary>
        public void BeginIncident(Vector3 at, int seed)
        {
            Begin(at, new[] { at }, seed);
            Incident = true;
        }

        /// <summary>Wakes this many on the streets 45 to 90 m from a spot, all heading for it.</summary>
        public List<Overwriter> WakeNear(Vector3 at, int count)
        {
            var list = new List<Overwriter>();
            if (Graph == null) return list;
            for (int attempt = 0; attempt < 40 && list.Count < count; attempt++)
            {
                var loop = Graph.PatrolLoop(at, PatrolRadius, random);
                if (loop.Count < 2) continue;
                var start = loop[random.Next(loop.Count)];
                var d = start - at;
                d.y = 0f;
                if (d.magnitude < 45f || d.magnitude > 90f) continue;
                var agent = Spawn(start, loop);
                if (agent == null) continue;
                agent.Alert(at);
                list.Add(agent);
            }
            return list;
        }

        /// <summary>Takes one off the streets.</summary>
        public void Remove(Overwriter who)
        {
            if (who == null) return;
            Agents.Remove(who);
            Destroy(who.gameObject);
        }

        /// <summary>Another place to patrol near (the extraction point, once it opens).</summary>
        public void AddAnchor(Vector3 at) => anchors.Add(at);

        public void Clear()
        {
            foreach (var a in Agents) if (a != null) Destroy(a.gameObject);
            Agents.Clear();
            anchors.Clear();
            searches.Clear();
            Graph = null;
            Hits = 0;
            graceUntil = 0f;
            Incident = false;
        }

        void Update()
        {
            if (!Running) return;
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            var p = TargetPosition;
            var moved = p - lastTarget;
            moved.y = 0f;
            targetSpeed = Mathf.Lerp(targetSpeed, moved.magnitude / dt, 0.2f);
            lastTarget = p;

            // As many as the stage calls for.
            if (Agents.Count < Wanted) SpawnAway_();

            // One street search a frame.
            while (searches.Count > 0)
            {
                var (who, goal) = searches.Dequeue();
                if (who == null) continue;
                Graph.Route(who.transform.position, goal, found);
                who.RouteFound(found);
                break;
            }
        }

        public void RequestRoute(Overwriter who, Vector3 goal) => searches.Enqueue((who, goal));

        // A new one on the streets, out of sight of Repo Man: near one of the anchors, at least 70 m from him.
        void SpawnAway_()
        {
            var me = TargetPosition;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                var anchor = anchors.Count > 0 ? anchors[random.Next(anchors.Count)] : me;
                var loop = Graph.PatrolLoop(anchor, PatrolRadius, random);
                if (loop.Count < 2) continue;
                var start = loop[random.Next(loop.Count)];
                var d = start - me;
                d.y = 0f;
                if (d.magnitude < SpawnAway) continue;
                Spawn(start, loop);
                return;
            }
        }

        /// <summary>An Overwriter at this spot, patrolling this loop (a loop near it if none given).</summary>
        public Overwriter Spawn(Vector3 at, List<Vector3> loop = null)
        {
            if (Graph == null) return null;
            loop ??= Graph.PatrolLoop(at, PatrolRadius, random);
            var go = new GameObject($"Overwriter {Agents.Count + 1}");
            go.transform.position = new Vector3(at.x, Ground, at.z);
            var agent = go.AddComponent<Overwriter>();
            agent.Init(this, game, loop, targetLayer, cone);
            Agents.Add(agent);
            return agent;
        }

        /// <summary>The loud extraction: every Overwriter in the Echo heads for the ring.</summary>
        public void Alert(Vector3 ring)
        {
            foreach (var a in Agents) a.Alert(ring);
        }

        /// <summary>
        /// Noise at a spot (a bad merge at a console): the <paramref name="count"/> nearest head there to search. Those
        /// already chasing him keep chasing. How many were sent.
        /// </summary>
        public int Investigate(Vector3 at, int count)
        {
            var order = new List<(float d, Overwriter a)>();
            foreach (var a in Agents)
            {
                if (a == null || a.Current == Overwriter.State.Chase || a.Current == Overwriter.State.Stunned) continue;
                var d = a.transform.position - at;
                d.y = 0f;
                order.Add((d.sqrMagnitude, a));
            }
            order.Sort((x, y) => x.d.CompareTo(y.d));
            int sent = 0;
            for (int i = 0; i < order.Count && sent < count; i++, sent++) order[i].a.Alert(at);
            return sent;
        }

        /// <summary>The Revert pulse: those within <paramref name="range"/> m forget him for a while. How many it caught.</summary>
        public int Revert(Vector3 at, float range)
        {
            int n = 0;
            foreach (var a in Agents)
            {
                var d = a.transform.position - at;
                d.y = 0f;
                if (d.magnitude > range) continue;
                a.Stun();
                n++;
            }
            return n;
        }

        /// <summary>Close enough to touch him (outdoors, outside the grace period): the hit.</summary>
        public void TryContact(Overwriter who)
        {
            if (TargetInside || Time.time < graceUntil) return;
            var d = who.transform.position - TargetPosition;
            d.y = 0f;
            if (d.magnitude > Overwriter.ContactRange) return;
            graceUntil = Time.time + Grace;
            Hits++;
            HitRepoMan?.Invoke(who);
        }

        /// <summary>For tests: as if the grace period were over.</summary>
        public void EndGrace() => graceUntil = 0f;

        /// <summary>
        /// For tests and shots: open street up to <paramref name="distance"/> m from Repo Man, toward
        /// <paramref name="toward"/> if it can be, with a clear line from an Overwriter's eyes there to his chest.
        /// </summary>
        public static bool SightSpot(Vector3 him, Vector3 toward, float distance, out Vector3 spot)
        {
            toward.y = 0f;
            toward = toward.sqrMagnitude < 0.01f ? Vector3.forward : toward.normalized;
            for (float d = distance; d >= distance * 0.6f; d -= 2f)
                for (int k = 0; k < 36; k++)
                {
                    float turn = (k % 2 == 0 ? 1f : -1f) * ((k + 1) / 2) * 10f; // 0, -10, 10, -20, 20 ...
                    var p = him + Quaternion.Euler(0f, turn, 0f) * toward * d;
                    if (!CorruptionField.OpenGround(ref p)) continue;
                    if (Physics.Linecast(p + Vector3.up * 0.3f, him + Vector3.up * 1.2f, 1, QueryTriggerInteraction.Ignore)) continue;
                    spot = p;
                    return true;
                }
            spot = him + toward * distance;
            return false;
        }

        public void Noticed(Overwriter who) => Noticing?.Invoke(who);
        public void Spotted(Overwriter who) => Spotting?.Invoke(who);
        public void LostTrack(Overwriter who) => Losing?.Invoke(who);
        public void WaitingAtDoor(Overwriter who) => Waiting?.Invoke(who);
    }
}
