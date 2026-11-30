using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity
{
    /// <summary>
    /// Third-person orbit camera: mouse or right stick to look, wheel to zoom. Click the game to capture the mouse; Esc
    /// releases it. While a console is open the pointer is its own (LendPointer): clicks there don't capture it, and the
    /// mouse doesn't turn the camera. On the hoverboard it sits farther back and higher, so the street ahead shows at speed, and it blends
    /// there and back over half a second as Repo Man steps on and off.
    ///
    /// Walls: it never sits behind a wall or with its near plane in one. Each frame it finds how far back it can go: a
    /// sphere cast from Repo Man that starts small enough to fit where he stands, then its near plane checked where it
    /// would sit (closer until that's clear). It never goes past that. It doesn't see Repo Man himself (his own layer);
    /// at board speed it used to catch his body just behind him and snap in to his head. On the board it also looks a
    /// moment ahead (along his path, and the way the camera is turning) and moves in before a wall arrives; once the way
    /// is clear it waits a moment, then eases back out slowly, so walls flashing past at 40 m/s don't pump it in and out.
    /// On foot it moves as it always has: in at once, back out quickly.
    /// </summary>
    public class ThirdPersonCamera : MonoBehaviour
    {
        public Transform target;

        /// <summary>Tilts the camera: positive looks down at Repo Man, negative looks up past him (-25 to 70).</summary>
        public void SetPitch(float degrees) => pitch = Mathf.Clamp(degrees, -25f, 70f);

        [Header("On foot")]
        public Vector3 targetOffset = new Vector3(0f, 1.6f, 0f);
        public float distance = 5.5f;
        public float minDistance = 2f;
        public float maxDistance = 12f;
        [Tooltip("How fast it eases back out once a wall is past (higher is faster).")]
        public float walkEaseOut = 6f;

        [Header("On the board")]
        [Tooltip("How far behind Repo Man it sits while he rides. The wheel changes it while riding.")]
        public float boardDistance = 10f;
        [Tooltip("How much higher it looks while he rides, in meters above the walking focus. High enough that the view " +
                 "back over his shoulder clears the 3 m roofs of kiosks and subway entrances he rides past.")]
        public float boardHeight = 1.1f;
        [Tooltip("Seconds to blend between the walking and the riding camera as he steps on or off.")]
        public float boardBlendSeconds = 0.5f;
        [Tooltip("How far ahead in time it looks for walls (along his path, and the way the camera is turning).")]
        public float boardLookAhead = 0.4f;
        [Tooltip("Riding, it also keeps clear of walls this many degrees either side of where it looks, so a turn at a " +
                 "corner doesn't swing it into the building on the corner before it can move in.")]
        public float boardTurnMargin = 20f;
        [Tooltip("How long the way must stay clear before it starts easing back out.")]
        public float boardClearHold = 0.3f;
        [Tooltip("How fast it eases back out once clear (higher is faster).")]
        public float boardEaseOut = 1.8f;

        [Header("Walls")]
        [Tooltip("How fast it moves in toward a wall it sees coming, in m/s. A wall already in the way is taken at once.")]
        public float pullInSpeed = 30f;
        [Tooltip("The wall check's radius: thin, as it only asks whether something stands between the camera and him (the " +
                 "near plane's checks keep its picture off walls beside it). Smaller where he stands close to a wall.")]
        public float collisionRadius = 0.1f;
        [Tooltip("Something low between the camera and him that it could see over from this much higher (a kiosk roof, a " +
                 "bus shelter, a subway entrance) it moves in from smoothly, instead of snapping in for it.")]
        public float seeOverHeight = 1.5f;
        [Tooltip("Never closer to its focus than this (pressed against a wall, it's this close).")]
        public float minClearance = 0.25f;
        public LayerMask collisionMask = ~0;

        public float mouseSensitivity = 0.12f;
        public float stickSensitivity = 140f; // (the pad's look before Nov 29: PadYaw, PadPitch and PadCurve now)
        /// <summary>The right stick at full tilt turns the camera this fast (degrees a second), across and up and down; between,
        /// the tilt to this power (fine aim near the middle).</summary>
        public const float PadYaw = 200f, PadPitch = 120f, PadCurve = 1.6f;

        /// <summary>Set by the player while he's on the board: the camera blends back and up.</summary>
        public bool Riding { get; set; }
        /// <summary>
        /// False while another camera handles the board (BoardCamera): it then stays the walking camera behind him, for
        /// that camera to blend from and back to. True, it pulls back on the board itself (the fallback).
        /// </summary>
        public bool BoardMode { get; set; } = true;
        /// <summary>
        /// Where it puts its pose: the camera itself (null, the default), or a stand-in while Cinemachine drives the
        /// camera. Then it leaves the camera's near plane alone and only reports the one it wants (NearPlane).
        /// </summary>
        public Transform Output { get; set; }
        public float NearPlane { get; private set; } = 0.5f;
        /// <summary>Raised by SnapBehind (after a teleport): a camera following along should cut, not blend.</summary>
        public event System.Action Snapped;
        public float Yaw { get; private set; }
        /// <summary>For tests: turn the camera, as the mouse would.</summary>
        public void SetYaw(float degrees) => Yaw = degrees;
        /// <summary>The point it looks at and orbits: above Repo Man, higher while he rides.</summary>
        public Vector3 Focus { get; private set; }
        /// <summary>How far behind its focus it sits now, and how far it would without walls.</summary>
        public float CurrentDistance { get; private set; }
        public float WantDistance { get; private set; }
        /// <summary>For tests: what placed it this frame ("clear", "easing", "moving in", "wall", "near plane").</summary>
        public string Constraint { get; private set; } = "clear";
        /// <summary>For tests: what the wall check hit this frame (null if nothing), and where.</summary>
        public Collider WallHit { get; private set; }
        public Vector3 WallPoint { get; private set; }
        /// <summary>How fast the camera is turning, in degrees a second.</summary>
        public float YawRate => yawRate;

        static int lentFrame = -10;
        /// <summary>
        /// A console on screen (the merge and link consoles) calls this every frame it's open: the pointer stays free
        /// for it, a click doesn't grab the mouse, and neither the mouse nor its wheel moves the camera. It lapses a
        /// frame after the last call, so a console that's gone can't keep it.
        /// </summary>
        public static void LendPointer()
        {
            lentFrame = Time.frameCount;
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        }
        /// <summary>True while a console has the pointer (it called LendPointer this frame or the last).</summary>
        public static bool PointerLent => Time.frameCount - lentFrame <= 1;

        float pitch = 12f;
        float ride;            // 0 on foot, 1 on the board, blending between
        float held;            // how far in from WantDistance the walls hold it
        float clearFor;        // seconds the way has been clear
        float zoomWalk, zoomBoard;
        float lastYaw, yawRate;
        Vector3 lastTarget, velocity;
        Camera cam;
        int mask;
        float baseNear;

        void Start()
        {
            cam = GetComponent<Camera>();
            if (cam != null && baseNear <= 0f) baseNear = cam.nearClipPlane;
            mask = collisionMask;
            int own = LayerMask.NameToLayer("Repo Man");
            if (own >= 0) mask &= ~(1 << own);
            zoomWalk = distance;
            zoomBoard = boardDistance;
            if (target != null)
            {
                Yaw = target.eulerAngles.y;
                lastTarget = target.position;
            }
            lastYaw = Yaw;
            ride = Riding && BoardMode ? 1f : 0f;
        }

        // Other views (the fix cam, the map, the tours) use the camera too: give them its own near plane back.
        void OnDisable()
        {
            if (Output == null && cam != null && baseNear > 0f) cam.nearClipPlane = baseNear;
        }

        // Its near plane at a distance: as set up (0.5 m) from about 4 m out, closer in when it's squeezed in close (by
        // a wall he's pressed against), so the picture doesn't cut into the wall beside it.
        float NearAt(float d) => baseNear <= 0f ? 0.3f : Mathf.Clamp(d * 0.12f, 0.08f, baseNear);

        const float MaxStep = 0.5f;
        const float ThinNear = 0.12f;

        /// <summary>Puts the camera straight behind the target, e.g. after a teleport.</summary>
        public void SnapBehind()
        {
            if (target == null) return;
            Yaw = target.eulerAngles.y;
            pitch = 12f;
            held = 0f;
            clearFor = 0f;
            ride = Riding && BoardMode ? 1f : 0f;
            zoomWalk = distance;
            zoomBoard = boardDistance;
            lastTarget = target.position;
            velocity = Vector3.zero;
            lastYaw = Yaw;
            yawRate = 0f;
            LateUpdate();
            Snapped?.Invoke();
        }

        void LateUpdate()
        {
            if (target == null) return;
            if (cam == null) Start();
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            var pad = Gamepad.current;

            bool lent = PointerLent; // a console has the pointer: its clicks press lights, not the camera
            if (!lent && mouse != null && mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;

            Vector2 look = Vector2.zero;
            if (!lent && mouse != null && (Cursor.lockState == CursorLockMode.Locked || mouse.rightButton.isPressed))
                look += mouse.delta.ReadValue() * mouseSensitivity;
            if (pad != null)
            {
                // A pad's look: gentle near the middle for fine aim, quick at full tilt (after the stick's own dead zone).
                var stick = pad.rightStick.ReadValue();
                float tilt = Mathf.Min(stick.magnitude, 1f);
                if (tilt > 0.001f)
                {
                    var curved = stick / stick.magnitude * Mathf.Pow(tilt, PadCurve);
                    look += new Vector2(curved.x * PadYaw, curved.y * PadPitch) * GameClock.UnscaledDelta;
                }
            }
            look += TouchControls.TakeLook(); // (a phone's drag on the right of the screen, in degrees)
            Yaw += look.x;
            pitch = Mathf.Clamp(pitch - look.y, -25f, 70f);

            if (mouse != null && !lent)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    if (Riding) boardDistance = Mathf.Clamp(boardDistance - Mathf.Sign(scroll) * 0.8f, minDistance, maxDistance + 4f);
                    else distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * 0.8f, minDistance, maxDistance);
                }
            }

            float dt = Mathf.Max(GameClock.UnscaledDelta, 0.0001f);
            // Stepping on or off the board: distance and height blend over boardBlendSeconds (smoothstep, no snap).
            ride = Mathf.MoveTowards(ride, Riding && BoardMode ? 1f : 0f, dt / Mathf.Max(0.01f, boardBlendSeconds));
            float s = ride * ride * (3f - 2f * ride);
            float zoomRate = 1f - Mathf.Exp(-10f * dt);
            zoomWalk = Mathf.Lerp(zoomWalk, distance, zoomRate);
            zoomBoard = Mathf.Lerp(zoomBoard, boardDistance, zoomRate);
            float want = Mathf.Lerp(zoomWalk, zoomBoard, s);
            WantDistance = want;

            var rot = Quaternion.Euler(pitch, Yaw, 0f);
            // The board's focus is above his head: keep it under anything overhead (a building part over the street),
            // or the wall check would start inside it and not see it.
            var head = target.position + targetOffset;
            float rise = boardHeight * s;
            if (rise > 0.01f && Physics.SphereCast(head, 0.2f, Vector3.up, out var above, rise + 0.3f, mask, QueryTriggerInteraction.Ignore))
                rise = Mathf.Max(0f, above.distance - 0.3f);
            var focus = head + Vector3.up * rise;
            Focus = focus;

            // His speed and the camera's turn, to look ahead with.
            if (Time.deltaTime > 0f)
            {
                var moved = target.position - lastTarget;
                moved.y = 0f;
                velocity = Vector3.Lerp(velocity, Vector3.ClampMagnitude(moved / Time.deltaTime, 60f), 1f - Mathf.Exp(-12f * dt));
            }
            lastTarget = target.position;
            yawRate = Mathf.Lerp(yawRate, Mathf.DeltaAngle(lastYaw, Yaw) / dt, 1f - Mathf.Exp(-12f * dt));
            lastYaw = Yaw;

            // How far in the walls hold it. Two limits: where the camera itself can go (a wall between it and him; taken
            // at once, so it's never behind a wall), and where its near plane touches nothing (walls beside it; moved
            // toward at pullInSpeed). On the board both are also checked a moment ahead, along his path and the way the
            // camera is turning (separately, as at a corner his path can lead into the building he's turning past), so
            // it moves in before a wall arrives. Once clear (riding: clear for a moment), it eases back out.
            float hard = Room(focus, rot, want, true), low = want;
            if (hard < want - 0.01f && Room(focus + Vector3.up * seeOverHeight, rot, want) >= want - 0.01f)
            {
                low = hard; // only something low: moved in from smoothly
                hard = want;
            }
            float need = want - hard;
            float goal = Mathf.Max(need, want - Mathf.Min(low, SideRoom(focus, rot, want)));
            float ahead = boardLookAhead * s;
            if (ahead > 0.001f)
            {
                // Room to turn: either side of where it looks now.
                for (int side = -1; side <= 1; side += 2)
                {
                    var turned = Quaternion.Euler(pitch, Yaw + side * boardTurnMargin * s, 0f);
                    goal = Mathf.Max(goal, want - Mathf.Min(Room(focus, turned, want), SideRoom(focus, turned, want)));
                }
            }
            if (ahead > 0.001f)
                for (int k = 1; k <= 3; k++)
                {
                    float t = ahead * k / 3f;
                    var soonRot = Quaternion.Euler(pitch, Yaw + Mathf.Clamp(yawRate * t, -75f, 75f), 0f);
                    var soon = focus + velocity * t;
                    goal = Mathf.Max(goal, want - Mathf.Min(Room(soon, soonRot, want), SideRoom(soon, soonRot, want)));
                    goal = Mathf.Max(goal, want - Mathf.Min(Room(focus, soonRot, want), SideRoom(focus, soonRot, want)));
                }
            if (goal > held + 0.01f)
            {
                // At most half a meter a frame, so a slow frame doesn't turn the move into a jump.
                held = Mathf.Min(goal, held + Mathf.Min(pullInSpeed * dt, MaxStep));
                clearFor = 0f;
                Constraint = "moving in";
            }
            else
            {
                clearFor += dt;
                if (clearFor >= boardClearHold * s)
                {
                    float eased = Mathf.Lerp(held, goal, 1f - Mathf.Exp(-Mathf.Lerp(walkEaseOut, boardEaseOut, s) * dt));
                    held = Mathf.Max(eased, held - MaxStep); // a slow frame doesn't jump it out either
                }
                Constraint = held > 0.01f ? "easing" : "clear";
            }
            if (held < need) Constraint = "wall";
            held = Mathf.Clamp(held, need, Mathf.Max(need, want - minClearance));

            // Where it sits, its near plane must touch nothing (a street narrowing toward him brings side walls closer):
            // closer in until it doesn't.
            // First with a thinner near plane: a wall that only its corners would touch costs no jump (only a little
            // depth precision far away, for the moment).
            float placed = Mathf.Max(minClearance, want - held);
            float nearNow = cam != null ? NearAt(placed) : 0f;
            if (cam != null && !NearPlaneFree(focus, rot, placed, nearNow) && NearPlaneFree(focus, rot, placed, ThinNear))
            {
                nearNow = ThinNear;
                CurrentDistance = placed;
                Constraint = "thin near plane";
            }
            else
            {
                CurrentDistance = NearPlaneClear(focus, rot, placed);
                if (CurrentDistance < placed - 0.01f) Constraint = "near plane";
                held = Mathf.Max(held, want - CurrentDistance); // and from there it eases back out like any other wall
                nearNow = NearAt(CurrentDistance);
            }
            NearPlane = nearNow;
            var pose = Output != null ? Output : transform;
            if (Output == null && cam != null && baseNear > 0f) cam.nearClipPlane = nearNow;
            pose.SetPositionAndRotation(focus - rot * Vector3.forward * CurrentDistance, rot);
        }

        // How far back from the focus the camera can sit (up to want) with nothing between it and the focus: a sphere
        // cast, started small enough to fit where he stands (a cast doesn't see what it starts inside).
        float Room(Vector3 focus, Quaternion rot, float want, bool record = false)
        {
            float r = collisionRadius;
            while (r > 0.05f && Physics.CheckSphere(focus, r, mask, QueryTriggerInteraction.Ignore)) r *= 0.5f;
            bool hitSomething = Physics.SphereCast(focus, r, rot * Vector3.back, out var hit, want, mask, QueryTriggerInteraction.Ignore);
            if (record)
            {
                WallHit = hitSomething ? hit.collider : null;
                WallPoint = hitSomething ? hit.point : Vector3.zero;
            }
            return hitSomething ? hit.distance : want;
        }

        // How far back its near plane can be and touch nothing: from want in, in steps (each spot is checked on its own,
        // so a wall beside where he stands doesn't blind it the way it would a cast).
        float SideRoom(Vector3 focus, Quaternion rot, float want)
        {
            if (cam == null || NearPlaneFree(focus, rot, want)) return want;
            // Blocked out there: halve the way in to the nearest clear spot (six checks find it within about 15 cm).
            float lo = minClearance, hi = want;
            for (int i = 0; i < 6; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (NearPlaneFree(focus, rot, mid)) lo = mid; else hi = mid;
            }
            return lo;
        }

        bool NearPlaneFree(Vector3 focus, Quaternion rot, float d) => NearPlaneFree(focus, rot, d, NearAt(d));

        bool NearPlaneFree(Vector3 focus, Quaternion rot, float d, float near)
        {
            float half = near * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var extents = new Vector3(half * cam.aspect, half, 0.02f);
            return !Physics.CheckBox(focus + rot * Vector3.back * (d - near), extents, rot, mask, QueryTriggerInteraction.Ignore);
        }

        // From distance d in toward the focus, the first spot where its near plane (nearer in, close up) touches nothing.
        float NearPlaneClear(Vector3 focus, Quaternion rot, float d)
        {
            if (cam == null) return d;
            float tan = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var back = rot * Vector3.back;
            var forward = -back;
            for (int i = 0; i < 64 && d > minClearance; i++)
            {
                float near = NearAt(d);
                var extents = new Vector3(near * tan * cam.aspect, near * tan, 0.02f);
                if (!Physics.CheckBox(focus + back * d + forward * near, extents, rot, mask, QueryTriggerInteraction.Ignore)) break;
                d = Mathf.Max(minClearance, d - 0.2f);
            }
            return d;
        }
    }
}
