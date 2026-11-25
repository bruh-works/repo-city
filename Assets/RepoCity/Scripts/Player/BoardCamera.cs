using MotionMatching;
using Unity.Cinemachine;
using Unity.Cinemachine.TargetTracking;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RepoCity
{
    /// <summary>
    /// The hoverboard camera, in the manner of skate.: low behind the board and looking at his shoulders, Repo Man a
    /// little left of center, turning with the board a beat behind it, and pulling back and widening as he speeds up.
    ///
    /// - Cinemachine 6.6 (Unity Companion License) does the camera work: a near and a far CinemachineCamera, each
    ///   following a heading proxy (CinemachineFollow, Lock To Target With World Up) and aiming at his shoulders
    ///   (CinemachineRotationComposer, with lookahead), under a CinemachineMixingCamera that weighs them by speed (the
    ///   idea of Cinemachine's MixCamerasBasedOnSpeed sample, rewritten here).
    /// - The heading proxy turns toward the board's heading through a critically damped spring with a half-life
    ///   (Spring.cs from JLPM22/MotionMatching, MIT, after Daniel Holden's "Spring-It-On"), the same at any frame rate.
    /// - A light handheld shake (the package's Handheld_wideangle_mild noise) grows with speed; landing a jump bumps it
    ///   (an impulse). A lens volume bows the picture a little only while he rides (URP Lens Distortion, a vignette).
    /// - Walls: after Cinemachine has placed the camera, the walking camera's wall guard (Dev Log #38, measured on the
    ///   same rides) keeps it clean: never behind a wall it couldn't see over, its near plane never in one, moving in
    ///   at 30 m/s (at most 0.8 m a frame, so slow frames keep up) toward walls it sees coming (along his path, the way
    ///   the camera turns, and a little either side), easing back out after a moment clear. Cinemachine's own Deoccluder and Decollider were
    ///   tried first and left the near plane in walls at speed. Repo Man (his own layer), the board, Overwriters,
    ///   beacons and domes (no colliders) and triggers never count.
    ///
    /// Walking stays ThirdPersonCamera's. Cinemachine drives the camera only from stepping onto the board until the
    /// blend back after stepping off has ended: the walking pose (still worked out by ThirdPersonCamera, into a
    /// stand-in) is a Cinemachine camera too, so stepping on and off blends over half a second with no snap, and
    /// whatever else moves the camera itself (the title, the fix cam, the map, the tours) finds it free. Teleports cut.
    /// </summary>
    [DefaultExecutionOrder(50)] // after ThirdPersonCamera's LateUpdate (it reads the walking pose), then updates Cinemachine
    public class BoardCamera : MonoBehaviour
    {
        [Header("Framing")]
        [Tooltip("Where the camera sits behind the board at cruising speed (x right, y up, z back), on the heading proxy.")]
        public Vector3 nearOffset = new Vector3(0.35f, 2.3f, -10f);
        [Tooltip("Where it sits at top speed: farther back and a little higher.")]
        public Vector3 farOffset = new Vector3(0.45f, 2.7f, -11.5f);
        [Tooltip("What it looks at: his shoulders, this high above the ground he rides over.")]
        public float aimHeight = 1.75f;
        [Tooltip("Where he sits on screen (0 is the center, ±0.5 the edges): a little left of center, a little low.")]
        public Vector2 screenPosition = new Vector2(-0.08f, -0.08f);
        [Tooltip("Seconds of lookahead on the aim, along his travel.")]
        public float lookahead = 0.25f;
        [Tooltip("Position damping (x, y, z), in the board's frame.")]
        public Vector3 damping = new Vector3(0.2f, 0.4f, 0.3f);
        public float nearFov = 62f, farFov = 72f;

        [Header("Turning and speed")]
        [Tooltip("Half-life of the spring that turns the camera's heading toward the board's (skate's Tight mode).")]
        public float headingHalfLife = 0.2f;
        [Tooltip("The speed at which it's all the way out at the far camera (the board's boost).")]
        public float topSpeed = 40f;
        [Tooltip("Half-life of the speed that pulls it back.")]
        public float speedHalfLife = 0.3f;

        [Header("Shake")]
        public bool shake = true;
        public float restShake = 0.3f, topShake = 1f;
        [Tooltip("Impulse per m/s of falling speed when the board lands a jump.")]
        public float landingBump = 0.05f;

        [Header("Getting on and off")]
        public float blendSeconds = 0.5f;

        [Header("Lens")]
        public float distortion = 0.25f, distortionScale = 1.08f, vignette = 0.25f;

        [Header("Walls")]
        [Tooltip("The board cameras' near plane (closer in when the camera is squeezed in close).")]
        public float nearClip = 0.3f;
        [Tooltip("How fast it moves in toward a wall it sees coming, in m/s (at most 0.8 m a frame).")]
        public float pullInSpeed = 30f;
        [Tooltip("How far ahead in time it looks for walls, along his path and the way the camera is turning.")]
        public float wallLookAhead = 0.4f;
        [Tooltip("It also keeps clear of walls this many degrees either side of where it looks.")]
        public float turnMargin = 20f;
        [Tooltip("How long the way must stay clear before it eases back out, and how fast it does.")]
        public float clearHold = 0.3f, easeOut = 1.8f;
        [Tooltip("Something low between it and him that it could see over from this much higher it moves in from smoothly.")]
        public float seeOverHeight = 1.5f;
        [Tooltip("Never closer to his shoulders than this.")]
        public float minClearance = 0.25f;

        /// <summary>The board camera running (from stepping on until the blend back has ended).</summary>
        public bool Engaged { get; private set; }
        /// <summary>The point it aims at: his shoulders.</summary>
        public Vector3 Focus => aim != null ? aim.position : Vector3.zero;
        /// <summary>Smoothed speed, 0 to 1 of topSpeed (the far camera's weight).</summary>
        public float Speed01 { get; private set; }
        /// <summary>How far onto the board camera the picture is, 0 to 1 (the lens volume's weight).</summary>
        public float BoardWeight { get; private set; }
        public CinemachineBrain Brain => brain;
        public static BoardCamera Active { get; private set; }

        PlayerController player;
        ThirdPersonCamera rig;
        Camera cam;
        CharacterController body;
        CinemachineBrain brain;
        CinemachineCamera walk, near, far;
        CinemachineMixingCamera mix;
        CinemachineBasicMultiChannelPerlin nearShake, farShake;
        CinemachineImpulseSource bump;
        Transform heading, aim;
        Volume lens;
        quaternion headingRot = quaternion.identity;
        float3 headingVel;
        float2 speedSpring, speedVel;
        Vector3 lastPos;
        bool leaving;
        float airborne, fall;
        float walkFov;
        int wallMask;
        float held, clearFor, lastYaw, yawRate;
        float lastPlaced = -1f; // where the guard left it last frame, from his shoulders (-1: not riding then)
        Vector3 lastFocus, focusVel;
        // MaxStep: the most it eases back out in one frame. MaxPullIn: the most it moves in toward a wall in one frame,
        // below the 1 m a frame the camera tests call a pop, with room for Cinemachine's own move that frame.
        const float ThinRadius = 0.1f, MaxStep = 0.5f, MaxPullIn = 0.85f, ThinNear = 0.12f;

        /// <summary>Builds the board camera for this player, under the main camera's control when he rides.</summary>
        public static BoardCamera Create(PlayerController player, ThirdPersonCamera rig, NoiseSettings shakeProfile)
        {
            var go = new GameObject("Board camera");
            var bc = go.AddComponent<BoardCamera>();
            bc.Build(player, rig, shakeProfile);
            return bc;
        }

        void Build(PlayerController who, ThirdPersonCamera walkRig, NoiseSettings shakeProfile)
        {
            player = who;
            rig = walkRig;
            cam = rig.GetComponent<Camera>();
            body = player.GetComponent<CharacterController>();
            walkFov = cam.fieldOfView;
            int own = LayerMask.NameToLayer("Repo Man");
            wallMask = own >= 0 ? ~(1 << own) : ~0;
            rig.BoardMode = false; // this camera handles the board; the rig stays the walking camera
            rig.Snapped += OnSnapped;
            Active = this;

            // The brain on the main camera, updated by hand after the walking pose and the heading, and off while walking.
            brain = cam.GetComponent<CinemachineBrain>();
            if (brain == null) brain = cam.gameObject.AddComponent<CinemachineBrain>();
            brain.UpdateMethod = CinemachineBrain.UpdateMethods.ManualUpdate;
            brain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, blendSeconds);
            brain.enabled = false;

            // The walking stand-in: ThirdPersonCamera writes its pose here while Cinemachine drives the camera.
            walk = new GameObject("Walking camera").AddComponent<CinemachineCamera>();
            walk.transform.SetParent(transform, false);
            walk.Priority = 10;

            // The heading proxy (the board's position, the camera's smoothed heading) and the aim point.
            heading = new GameObject("Board heading").transform;
            heading.SetParent(transform, false);
            aim = new GameObject("Board aim").transform;
            aim.SetParent(transform, false);

            mix = new GameObject("Board cameras").AddComponent<CinemachineMixingCamera>();
            mix.transform.SetParent(transform, false);
            mix.Priority = 5;
            near = BoardCam("Board near", nearOffset, nearFov, shakeProfile, out nearShake);
            far = BoardCam("Board far", farOffset, farFov, shakeProfile, out farShake);
            mix.Weight0 = 1f;
            mix.Weight1 = 0f;

            // Landing a jump: a bump through Cinemachine's impulse system.
            bump = gameObject.AddComponent<CinemachineImpulseSource>();
            bump.ImpulseDefinition.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump;
            bump.ImpulseDefinition.ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform;
            bump.ImpulseDefinition.ImpulseDuration = 0.25f;
            bump.DefaultVelocity = Vector3.down;

            // The board's lens: barrel distortion and a vignette, weighted by how far onto the board camera it is.
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Board lens";
            var d = profile.Add<LensDistortion>(true);
            d.intensity.Override(distortion);
            d.scale.Override(distortionScale);
            profile.Add<Vignette>(true).intensity.Override(vignette);
            lens = new GameObject("Board lens").AddComponent<Volume>();
            lens.transform.SetParent(transform, false);
            lens.isGlobal = true;
            lens.priority = 40f; // under the Integrity look (50), which takes the vignette when he's hurt
            lens.weight = 0f;
            lens.sharedProfile = profile;
        }

        CinemachineCamera BoardCam(string name, Vector3 offset, float fov, NoiseSettings shakeProfile, out CinemachineBasicMultiChannelPerlin noise)
        {
            var go = new GameObject(name);
            go.transform.SetParent(mix.transform, false);
            var vcam = go.AddComponent<CinemachineCamera>();
            vcam.Target = new CameraTarget { TrackingTarget = heading, LookAtTarget = aim, CustomLookAtTarget = true };
            var l = vcam.Lens;
            l.FieldOfView = fov;
            l.NearClipPlane = nearClip;
            l.FarClipPlane = cam.farClipPlane;
            vcam.Lens = l;
            var follow = go.AddComponent<CinemachineFollow>();
            follow.FollowOffset = offset;
            follow.TrackerSettings.BindingMode = BindingMode.LockToTargetWithWorldUp;
            follow.TrackerSettings.PositionDamping = damping;
            var compose = go.AddComponent<CinemachineRotationComposer>();
            compose.Composition.ScreenPosition = screenPosition;
            compose.Lookahead.Enabled = lookahead > 0f;
            compose.Lookahead.Time = lookahead;
            compose.Lookahead.Smoothing = 5f;
            compose.Lookahead.IgnoreY = true;
            compose.Damping = new Vector2(0.3f, 0.3f);
            noise = go.AddComponent<CinemachineBasicMultiChannelPerlin>();
            noise.NoiseProfile = shakeProfile;
            noise.AmplitudeGain = shake ? restShake : 0f;
            noise.FrequencyGain = 1f;
            go.AddComponent<CinemachineImpulseListener>();
            return vcam;
        }

        void OnDestroy()
        {
            if (rig != null) rig.Snapped -= OnSnapped;
            if (Active == this) Active = null;
        }

        // A teleport (a door, a shift, a test putting him somewhere): cut, no blend and no damping.
        void OnSnapped()
        {
            SnapHeading();
            lastPos = player.transform.position;
            if (!Engaged) return;
            walk.PreviousStateIsValid = false;
            near.PreviousStateIsValid = false;
            far.PreviousStateIsValid = false;
            mix.PreviousStateIsValid = false;
            if (!player.Riding) { Disengage(); return; }
            brain.ResetState();
            ResetWalls();
        }

        void ResetWalls()
        {
            held = 0f;
            clearFor = 0f;
            lastPlaced = -1f;
            lastFocus = Focus;
            focusVel = Vector3.zero;
            lastYaw = cam.transform.eulerAngles.y;
            yawRate = 0f;
        }

        void SnapHeading()
        {
            headingRot = quaternion.RotateY(math.radians(player.transform.eulerAngles.y));
            headingVel = float3.zero;
            PlaceHeading();
        }

        void PlaceHeading()
        {
            heading.SetPositionAndRotation(player.transform.position, headingRot);
            aim.position = player.transform.position + Vector3.up * aimHeight;
        }

        void LateUpdate()
        {
            if (player == null || rig == null) return;
            bool riding = player.Riding;
            if (!Engaged)
            {
                lastPos = player.transform.position;
                if (!riding || !rig.isActiveAndEnabled) return;
                Engage();
            }
            if (!rig.isActiveAndEnabled) return; // paused or the map open: the picture holds, as the rig's would

            float dt = Time.deltaTime;
            if (dt > 0f)
            {
                // Speed, smoothed: it pulls the camera back and widens it, and grows the shake.
                var moved = player.transform.position - lastPos;
                moved.y = 0f;
                float speed = Mathf.Min(moved.magnitude / dt, topSpeed * 1.5f);
                Spring.SimpleSpringDamperImplicit(ref speedSpring, ref speedVel, new float2(speed, 0f), speedHalfLife, dt);
                // The heading follows the board's, a beat behind.
                var goal = quaternion.RotateY(math.radians(player.transform.eulerAngles.y));
                Spring.SimpleSpringDamperImplicit(ref headingRot, ref headingVel, goal, headingHalfLife, dt);
                Landing(dt);
            }
            lastPos = player.transform.position;
            PlaceHeading();
            Speed01 = Mathf.Clamp01(speedSpring.x / Mathf.Max(1f, topSpeed));
            mix.Weight0 = 1f - Speed01;
            mix.Weight1 = Speed01;
            float gain = shake ? Mathf.Lerp(restShake, topShake, Speed01) : 0f;
            nearShake.AmplitudeGain = gain;
            farShake.AmplitudeGain = gain;

            // The walking stand-in's lens follows the rig's (its near plane changes up close).
            var l = walk.Lens;
            l.FieldOfView = walkFov;
            l.NearClipPlane = rig.NearPlane;
            l.FarClipPlane = cam.farClipPlane;
            walk.Lens = l;

            // Stepping off (or back on before the blend back has ended).
            if (!riding && !leaving) { leaving = true; walk.Priority = 30; mix.Priority = 10; }
            else if (riding && leaving) { leaving = false; walk.Priority = 10; mix.Priority = 30; }

            BoardWeight = Mathf.MoveTowards(BoardWeight, riding ? 1f : 0f, GameClock.UnscaledDelta / Mathf.Max(0.01f, blendSeconds));
            lens.weight = BoardWeight * BoardWeight * (3f - 2f * BoardWeight);

            brain.ManualUpdate();
            GuardWalls();

            if (leaving && !brain.IsBlending && ReferenceEquals(brain.ActiveVirtualCamera, walk)) Disengage();
        }

        // He stepped on: the walking pose becomes a Cinemachine camera where the camera is now, the brain takes over on
        // it (no change on screen), then blends to the board cameras.
        void Engage()
        {
            Engaged = true;
            leaving = false;
            rig.Output = walk.transform;
            walk.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
            SnapHeading();
            speedSpring = float2.zero;
            speedVel = float2.zero;
            BoardWeight = 0f;
            airborne = 0f;
            walk.Priority = 30;
            mix.Priority = 10;
            near.PreviousStateIsValid = false;
            far.PreviousStateIsValid = false;
            brain.enabled = true;
            brain.ResetState();
            brain.ManualUpdate();
            walk.Priority = 10;
            mix.Priority = 30;
            ResetWalls();
        }

        // The blend back has ended: the rig drives the camera again, from the walking pose the brain left it at.
        void Disengage()
        {
            Engaged = false;
            leaving = false;
            brain.enabled = false;
            rig.Output = null;
            BoardWeight = 0f;
            lens.weight = 0f;
            cam.fieldOfView = walkFov;
            cam.transform.SetPositionAndRotation(walk.transform.position, walk.transform.rotation);
        }

        // After Cinemachine has placed the camera: keep it out of the walls, measuring along the line from his
        // shoulders to where Cinemachine put it.
        void GuardWalls()
        {
            float dt = Mathf.Max(GameClock.UnscaledDelta, 0.0001f);
            var focus = Focus;
            var at = cam.transform.position;
            var rot = cam.transform.rotation;
            var off = at - focus;
            float want = off.magnitude;
            if (want < 0.05f) return;
            var back = off / want;

            // His motion and the camera's turn, to look ahead with.
            if (Time.deltaTime > 0f)
            {
                var moved = focus - lastFocus;
                moved.y = 0f;
                focusVel = Vector3.Lerp(focusVel, Vector3.ClampMagnitude(moved / Time.deltaTime, 60f), 1f - Mathf.Exp(-12f * dt));
            }
            lastFocus = focus;
            float yaw = rot.eulerAngles.y;
            yawRate = Mathf.Lerp(yawRate, Mathf.DeltaAngle(lastYaw, yaw) / dt, 1f - Mathf.Exp(-12f * dt));
            lastYaw = yaw;

            // Where the camera itself can't go (taken at once), unless it's only something low it could see over.
            float hard = Room(focus, back, want), low = want;
            if (hard < want - 0.01f && Room(focus + Vector3.up * seeOverHeight, back, want) >= want - 0.01f)
            {
                low = hard;
                hard = want;
            }
            float need = want - hard;
            // Where its near plane touches nothing, now, a moment ahead, and a little either side: moved toward.
            byte why = need > 0.01f ? (byte)1 : (byte)0;
            float goal = need, g = want - Mathf.Min(low, SideRoom(focus, back, rot, want));
            if (g > goal) { goal = g; why = 2; }
            for (int side = -1; side <= 1; side += 2)
            {
                var turn = Quaternion.Euler(0f, side * turnMargin, 0f);
                g = want - Mathf.Min(Room(focus, turn * back, want), SideRoom(focus, turn * back, turn * rot, want));
                if (g > goal) { goal = g; why = 3; }
            }
            for (int k = 1; k <= 3; k++)
            {
                float t = wallLookAhead * k / 3f;
                var turn = Quaternion.Euler(0f, Mathf.Clamp(yawRate * t, -75f, 75f), 0f);
                var soon = focus + focusVel * t;
                g = want - Mathf.Min(Room(soon, turn * back, want), SideRoom(soon, turn * back, turn * rot, want));
                if (g > goal) { goal = g; why = (byte)(3 + k); }
            }
            if (goal > held + 0.01f)
            {
                // At pullInSpeed, so a slow frame moves it further and it still gets there before the wall does (at half a
                // meter a frame, a 25 fps machine fell behind at corners and the wall snapped it the rest of the way). The
                // camera's whole move this frame stays under MaxPullIn, counting what Cinemachine moved it in already.
                float step = Mathf.Min(pullInSpeed * dt, MaxPullIn);
                if (lastPlaced > 0f) step = Mathf.Min(step, Mathf.Max(0f, MaxPullIn - (lastPlaced - (want - held))));
                held = Mathf.Min(goal, held + step);
                clearFor = 0f;
            }
            else
            {
                clearFor += dt;
                if (clearFor >= clearHold)
                {
                    held = Mathf.Max(Mathf.Lerp(held, goal, 1f - Mathf.Exp(-easeOut * dt)), held - MaxStep);
                    // Out again, the whole move stays under MaxPullIn too (after a stalled frame Cinemachine moves it out a lot).
                    if (lastPlaced > 0f) held = Mathf.Max(held, want - (lastPlaced + MaxPullIn));
                }
            }
            held = Mathf.Clamp(held, need, Mathf.Max(need, want - minClearance));

            // Its near plane where it sits: a thinner one first; closer in only if that still touches something.
            float placed = Mathf.Max(minClearance, want - held);
            float near = NearAt(placed);
            if (!NearPlaneFree(focus, back, rot, placed, near))
            {
                if (NearPlaneFree(focus, back, rot, placed, ThinNear)) near = ThinNear;
                else
                {
                    for (int i = 0; i < 64 && placed > minClearance && !NearPlaneFree(focus, back, rot, placed, NearAt(placed)); i++)
                        placed = Mathf.Max(minClearance, placed - 0.2f);
                    near = NearAt(placed);
                    held = Mathf.Max(held, want - placed);
                }
            }
            // Faded with the board blend: in full while he rides, gone by the end of the blend back, so the last frame
            // of the blend is the walking camera's own pose (it keeps itself off walls) and handing back costs no jump.
            float w = lens.weight;
            cam.nearClipPlane = Mathf.Lerp(cam.nearClipPlane, near, w);
            if (placed < want - 0.001f) cam.transform.position = Vector3.Lerp(at, focus + back * placed, w);
            lastPlaced = w >= 0.999f ? placed : -1f;

            ref var f = ref trace[traceAt];
            traceAt = (traceAt + 1) % trace.Length;
            f.dt = GameClock.UnscaledDelta;
            f.want = want; f.hard = hard; f.goal = goal; f.held = held; f.placed = placed; f.why = why;
            f.yawRate = yawRate; f.speed = focusVel.magnitude;
            f.yaw = rot.eulerAngles.y;
        }

        // For tests: the wall guard's last few frames, to tell what moved the camera when it jumps.
        struct GuardFrame { public float dt, want, hard, goal, held, placed, yawRate, speed, yaw; public byte why; }
        readonly GuardFrame[] trace = new GuardFrame[6];
        int traceAt;
        static readonly string[] Whys = { "clear", "wall between", "near plane", "turn margin", "ahead 1/3", "ahead 2/3", "ahead 3/3" };

        /// <summary>For tests: the wall guard's last few frames, oldest first: Cinemachine's distance (want), the room a
        /// wall leaves (hard), where it's headed (goal, and which check set it), how far in it's held, and where it sat.</summary>
        public string GuardTrace()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < trace.Length; i++)
            {
                var f = trace[(traceAt + i) % trace.Length];
                if (f.dt <= 0f) continue;
                if (sb.Length > 0) sb.Append(" | ");
                sb.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0:0}ms want {1:0.0} hard {2:0.0} goal {3:0.0} ({4}) held {5:0.0} at {6:0.0}, yaw {7:0} turning {8:0}/s, {9:0} m/s",
                    f.dt * 1000f, f.want, f.hard, f.goal, Whys[f.why], f.held, f.placed, f.yaw, f.yawRate, f.speed));
            }
            return sb.ToString();
        }

        float NearAt(float d) => Mathf.Clamp(d * 0.12f, 0.08f, nearClip);

        // How far back along this line the camera can sit with nothing between it and his shoulders (a thin cast, started
        // small enough to fit where he is: a cast doesn't see what it starts inside).
        float Room(Vector3 focus, Vector3 back, float want)
        {
            float r = ThinRadius;
            while (r > 0.02f && Physics.CheckSphere(focus, r, wallMask, QueryTriggerInteraction.Ignore)) r *= 0.5f;
            return Physics.SphereCast(focus, r, back, out var hit, want, wallMask, QueryTriggerInteraction.Ignore) ? hit.distance : want;
        }

        // How far back its near plane can be and touch nothing: halving the way in (each spot checked on its own).
        float SideRoom(Vector3 focus, Vector3 back, Quaternion rot, float want)
        {
            if (NearPlaneFree(focus, back, rot, want, NearAt(want))) return want;
            float lo = minClearance, hi = want;
            for (int i = 0; i < 6; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (NearPlaneFree(focus, back, rot, mid, NearAt(mid))) lo = mid; else hi = mid;
            }
            return lo;
        }

        bool NearPlaneFree(Vector3 focus, Vector3 back, Quaternion rot, float d, float near)
        {
            float half = near * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var center = focus + back * d + rot * Vector3.forward * near;
            return !Physics.CheckBox(center, new Vector3(half * cam.aspect, half, 0.02f), rot, wallMask, QueryTriggerInteraction.Ignore);
        }

        // A landed jump: a bump as strong as the fall was fast.
        void Landing(float dt)
        {
            if (body == null) return;
            if (!body.isGrounded)
            {
                airborne += dt;
                fall = Mathf.Max(fall, -body.velocity.y);
                return;
            }
            if (airborne > 0.2f && fall > 2f && shake) bump.GenerateImpulseWithForce(Mathf.Min(fall * landingBump, 0.6f));
            airborne = 0f;
            fall = 0f;
        }
    }
}
