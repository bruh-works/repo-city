using System.Collections.Generic;
using UnityEngine;
using UnityHFSM;

namespace RepoCity.Run
{
    /// <summary>
    /// An Overwriter: the Noise's forged copy of a nomad, Repo Man's own body in red code. It walks a patrol loop on the
    /// streets near the run's contracts and exits. It sees with SebLague/Field-of-View (MIT, unchanged): 28 m, a 90° cone,
    /// buildings in the way; the cone lies on the street, faint red, while it's suspicious or chasing. A detection meter
    /// fills in about a second while Repo Man is in view (faster close up, or running); full, it chases. Lost, it
    /// searches his last-seen spot for 8 s, then goes back to its loop. It can't come inside: it waits at the door.
    /// Stunned by the Revert pulse, it stands for 4 s. States run on Inspiaaa/UnityHFSM (MIT); routes come from the
    /// squad's StreetGraph (roy-t/AStar), one search at a time.
    /// </summary>
    public class Overwriter : MonoBehaviour
    {
        public enum State { Patrol, Suspicious, Chase, Search, Return, Stunned, Alerted }

        public const float SightRange = 28f, SightAngle = 90f;
        public const float PatrolSpeed = 3.2f, ChaseSpeed = 6.2f, SearchSpeed = 4.4f, AlertSpeed = 5.4f;
        public const float SearchSeconds = 8f, DoorSeconds = 14f, StunSeconds = 4f, ContactRange = 1.4f;
        public static readonly Color Red = new Color(1.9f, 0.16f, 0.14f);

        public State Current => fsm.ActiveStateName;
        /// <summary>The detection meter, 0 to 1: full, it chases.</summary>
        public float Detection { get; private set; }
        public Vector3 LastSeen { get; private set; }
        public bool SeesTarget => fov != null && fov.visibleTargets.Count > 0;
        /// <summary>Waiting outside the door Repo Man went in by.</summary>
        public bool AtDoor { get; private set; }
        public float Speed { get; private set; }

        OverwriterSquad squad;
        FieldOfView fov;
        MeshRenderer cone;
        CodeCharacter body;
        readonly StateMachine<State> fsm = new StateMachine<State>();
        List<Vector3> patrol = new List<Vector3>();
        int patrolIndex;
        readonly List<Vector3> route = new List<Vector3>();
        int routeIndex;
        Vector3 routeGoal;
        bool routePending;
        float stateUntil, lostSince, nextRoute;

        public void Init(OverwriterSquad owner, RepoCityGame game, List<Vector3> loop, int targetLayer, Material coneMaterial)
        {
            squad = owner;
            patrol = loop ?? new List<Vector3>();
            phase = Random.Range(0, 3);
            body = CodeCharacter.Create(transform, game.characterModel, game.characterController, game.codeSkin, game.codeParticles, Red, game.modelYaw);

            // Its eyes at knee height. The view mesh (built around them) is drawn lower, just above the street, like a decal.
            var eyes = new GameObject("Sight");
            eyes.SetActive(false); // FieldOfView's Start makes its mesh: set its fields first
            eyes.transform.SetParent(transform, false);
            eyes.transform.localPosition = new Vector3(0f, 0.35f, 0f);
            var meshGo = new GameObject("Sight cone");
            meshGo.transform.SetParent(eyes.transform, false);
            meshGo.transform.localPosition = new Vector3(0f, -0.23f, 0f);
            var filter = meshGo.AddComponent<MeshFilter>();
            cone = meshGo.AddComponent<MeshRenderer>();
            cone.sharedMaterial = coneMaterial;
            cone.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            cone.receiveShadows = false;
            fov = eyes.AddComponent<FieldOfView>();
            fov.viewRadius = SightRange;
            fov.viewAngle = SightAngle;
            fov.targetMask = 1 << targetLayer;
            fov.obstacleMask = 1; // Default: the buildings and the ground
            fov.meshResolution = 0.3f;
            fov.edgeResolveIterations = 4;
            fov.edgeDstThreshold = 0.5f;
            fov.viewMeshFilter = filter;
            eyes.SetActive(true);
            ShowCone(false);

            fsm.AddState(State.Patrol, onEnter: _ => { AtDoor = false; StartPatrol(); }, onLogic: _ => Patrol());
            fsm.AddState(State.Suspicious, onEnter: _ => { ShowCone(true); squad.Noticed(this); }, onLogic: _ => Suspicious());
            fsm.AddState(State.Chase, onEnter: _ => { Detection = 1f; lostSince = -1f; ShowCone(true); squad.Spotted(this); }, onLogic: _ => Chase());
            fsm.AddState(State.Search, onEnter: _ => { RouteTo(LastSeen); stateUntil = -1f; }, onLogic: _ => Search());
            fsm.AddState(State.Return, onEnter: _ => { ShowCone(false); Detection = 0f; RouteTo(NearestPatrolPoint()); }, onLogic: _ => Return());
            fsm.AddState(State.Stunned, onEnter: _ => { stateUntil = Time.time + StunSeconds; Speed = 0f; ShowCone(false); }, onLogic: _ => Stunned());
            fsm.AddState(State.Alerted, onEnter: _ => { ShowCone(true); RouteTo(LastSeen); }, onLogic: _ => Alerted());
            fsm.SetStartState(State.Patrol);
            fsm.Init();
        }

        void Update()
        {
            if (squad == null || !squad.Running) { Speed = 0f; Animate(); return; }
            fsm.OnLogic();
            Animate();
            if (Current != State.Stunned) squad.TryContact(this);
        }

        // ---------- outside events ----------

        /// <summary>The Revert pulse: it forgets Repo Man for a while.</summary>
        public void Stun()
        {
            Detection = 0f;
            fsm.RequestStateChange(State.Stunned, true);
        }

        /// <summary>The loud extraction: it heads for the ring.</summary>
        public void Alert(Vector3 at)
        {
            if (Current == State.Chase || Current == State.Stunned) return;
            LastSeen = at;
            fsm.RequestStateChange(State.Alerted, true);
        }

        /// <summary>For tests: put it in a state now.</summary>
        public void Force(State state, Vector3 lastSeen)
        {
            LastSeen = lastSeen;
            fsm.RequestStateChange(state, true);
        }

        /// <summary>The squad hands back the route it searched for.</summary>
        public void RouteFound(List<Vector3> points)
        {
            route.Clear();
            route.AddRange(points);
            routeIndex = route.Count > 1 ? 1 : 0;
            routePending = false;
        }

        // ---------- states ----------

        void StartPatrol()
        {
            ShowCone(false);
            Detection = 0f;
            if (patrol.Count == 0) return;
            patrolIndex = NearestIndex(patrol, transform.position);
        }

        void Patrol()
        {
            if (Sees()) { fsm.RequestStateChange(State.Suspicious); return; }
            if (patrol.Count < 2) { Speed = 0f; return; }
            if (Walk(patrol[patrolIndex], PatrolSpeed)) patrolIndex = (patrolIndex + 1) % patrol.Count;
        }

        void Suspicious()
        {
            Speed = 0f;
            if (Sees())
            {
                var to = squad.TargetPosition - transform.position;
                to.y = 0f;
                Face(to);
                LastSeen = squad.TargetPosition;
                // About a second to fill: faster up close, and faster if he's running; stealth upgrades slow it.
                float near = 1f + Mathf.Clamp01(1f - to.magnitude / SightRange) * 1.5f;
                Detection += Time.deltaTime * near * (squad.TargetRunning ? 1.6f : 1f) / squad.DetectSeconds;
                if (Detection >= 1f) fsm.RequestStateChange(State.Chase);
            }
            else
            {
                Detection -= Time.deltaTime * 0.5f;
                if (Detection <= 0f) fsm.RequestStateChange(State.Return);
            }
        }

        void Chase()
        {
            if (squad.TargetInside)
            {
                // He went in. They can't follow: wait at the door.
                LastSeen = squad.DoorPosition;
                AtDoor = true;
                fsm.RequestStateChange(State.Search);
                return;
            }
            var me = transform.position;
            var him = squad.TargetPosition;
            var to = him - me;
            to.y = 0f;
            bool sees = Sees() || to.magnitude < 6f;
            if (sees) { LastSeen = him; lostSince = -1f; }
            else if (lostSince < 0f) lostSince = Time.time;
            if (!sees && Time.time - lostSince > 1.5f) { fsm.RequestStateChange(State.Search); return; }
            // In sight and close: straight at him, unless a wall's in the way; otherwise along the streets.
            if (sees && to.magnitude < 22f && !Blocked(to))
            {
                Step(to, ChaseSpeed);
                return;
            }
            if (Time.time >= nextRoute) { RouteTo(LastSeen); nextRoute = Time.time + 0.75f; }
            FollowRoute(ChaseSpeed);
        }

        void Search()
        {
            if (!AtDoor && Sees()) { Detection = 0.6f; fsm.RequestStateChange(State.Suspicious); return; }
            if (AtDoor && !squad.TargetInside && Sees()) { AtDoor = false; fsm.RequestStateChange(State.Chase); return; }
            if (stateUntil < 0f)
            {
                if (!FollowRoute(SearchSpeed)) return; // still on the way
                stateUntil = Time.time + (AtDoor ? DoorSeconds : SearchSeconds);
                if (AtDoor) squad.WaitingAtDoor(this);
            }
            Speed = 0f;
            transform.Rotate(0f, 40f * Time.deltaTime, 0f); // looking around
            if (Time.time >= stateUntil) { squad.LostTrack(this); AtDoor = false; fsm.RequestStateChange(State.Return); }
        }

        void Return()
        {
            if (Sees()) { fsm.RequestStateChange(State.Suspicious); return; }
            if (FollowRoute(PatrolSpeed)) fsm.RequestStateChange(State.Patrol);
        }

        void Stunned()
        {
            Speed = 0f;
            // Glitching where it stands.
            if (body != null && body.Body != null) body.Body.enabled = Random.value > 0.25f;
            if (Time.time < stateUntil) return;
            if (body != null && body.Body != null) body.Body.enabled = true;
            fsm.RequestStateChange(State.Search);
        }

        void Alerted()
        {
            if (Sees()) { Detection = Mathf.Max(Detection, 0.7f); fsm.RequestStateChange(State.Suspicious); return; }
            if (Time.time >= nextRoute && route.Count == 0) { RouteTo(LastSeen); nextRoute = Time.time + 1f; }
            if (FollowRoute(AlertSpeed)) { stateUntil = -1f; fsm.RequestStateChange(State.Search); }
        }

        // ---------- moving ----------

        bool Sees() => SeesTarget && !squad.TargetInside;

        void RouteTo(Vector3 goal)
        {
            routeGoal = goal;
            route.Clear();
            routeIndex = 0;
            if (!routePending) { routePending = true; squad.RequestRoute(this, goal); }
        }

        /// <summary>Walks the current route; true once it's at its end.</summary>
        bool FollowRoute(float speed)
        {
            if (routePending) { Speed = 0f; return false; }
            if (route.Count == 0)
            {
                // No street route (off the streets, or none found): walk straight there.
                var to = routeGoal - transform.position;
                to.y = 0f;
                if (to.magnitude < 1f) { Speed = 0f; return true; }
                Step(to, speed);
                return false;
            }
            if (routeIndex >= route.Count)
            {
                // The route ends at the street node nearest the goal: walk the last bit.
                var rest = routeGoal - transform.position;
                rest.y = 0f;
                if (rest.magnitude < 1.5f || Blocked(rest)) { Speed = 0f; return true; }
                Step(rest, speed);
                return false;
            }
            if (Walk(route[routeIndex], speed)) routeIndex++;
            return false;
        }

        /// <summary>Walks toward a point; true once it's there.</summary>
        bool Walk(Vector3 point, float speed)
        {
            var to = point - transform.position;
            to.y = 0f;
            if (to.magnitude < 0.6f) return true;
            Step(to, speed);
            return false;
        }

        void Step(Vector3 to, float speed)
        {
            float d = to.magnitude;
            float step = Mathf.Min(speed * Time.deltaTime, d);
            var p = transform.position + to / Mathf.Max(d, 0.001f) * step;
            p.y = squad.Ground;
            transform.position = p;
            Face(to);
            Speed = speed;
        }

        void Face(Vector3 dir)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 540f * Time.deltaTime);
        }

        bool Blocked(Vector3 to)
        {
            var from = transform.position + Vector3.up * 1f;
            return Physics.Raycast(from, to.normalized, Mathf.Min(to.magnitude, 3f), 1, QueryTriggerInteraction.Ignore);
        }

        Vector3 NearestPatrolPoint() => patrol.Count > 0 ? patrol[NearestIndex(patrol, transform.position)] : transform.position;

        static int NearestIndex(List<Vector3> points, Vector3 at)
        {
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < points.Count; i++)
            {
                float d = (points[i] - at).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        bool coneOn;
        int frames;
        int phase; // which frame of three this one redraws its cone on

        void ShowCone(bool on)
        {
            coneOn = on;
            if (cone != null) cone.enabled = on;
        }

        void Animate()
        {
            if (body != null) body.SetMotion(Speed, true);
            // FieldOfView redraws its cone in LateUpdate, with new arrays each time: only while the cone shows, and 20
            // times a second (staggered between them), plenty for a mark on the street that moves with it anyway. Its
            // target search is a coroutine and runs either way, but only once its Start has run, so it stays on for its
            // first frames.
            frames++;
            bool draw = frames <= 2 || (coneOn && (frames + phase) % 3 == 0);
            if (fov != null && fov.enabled != draw) fov.enabled = draw;
        }
    }
}
