using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity
{
    /// <summary>
    /// GTA-style on-foot movement relative to the camera: WASD or left stick, Shift to sprint, Ctrl to walk,
    /// Space to jump, E (or the gamepad's west button) to interact, H (or the north button) for the hoverboard.
    /// On the board the player carries momentum: it speeds up, coasts and brakes instead of stopping dead.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("On foot")]
        public float walkSpeed = 2.2f;
        public float runSpeed = 4.6f;
        public float sprintSpeed = 8.5f;
        public float jumpHeight = 1.2f;
        public float turnSpeed = 720f;

        [Header("Hoverboard")]
        public float boardSpeed = 24f;
        public float boostSpeed = 40f;
        public float boardAccel = 14f;
        public float boardBrake = 22f;
        public float boardJump = 1.8f;

        public float gravity = -20f;

        public ThirdPersonCamera cameraRig;
        public CodeCharacter character;
        public Hoverboard board;
        public bool boardAllowed = true;
        /// <summary>Carrying too much (a run's weight rule): 25% slower on foot, and the board won't take him.</summary>
        public bool Heavy { get; set; }
        public const float HeavyScale = 0.75f;
        /// <summary>H was pressed while too heavy to board (the run director says why, then clears it).</summary>
        public bool BoardRefused { get; set; }
        public bool Frozen { get; set; }
        /// <summary>Shift and RT are the push's here (he's in an open uplink's ring): they don't sprint or boost.</summary>
        public bool ShiftTaken { get; set; }
        /// <summary>Sprint (the board's boost) is down this frame, for tests.</summary>
        public bool Sprinting { get; private set; }

        /// <summary>Asked every frame for the nearest interactable; set by the game.</summary>
        public System.Func<Vector3, Interaction> findInteraction;
        public Interaction Current { get; private set; }
        public bool Riding => board != null && board.Riding;

        /// <summary>For tests: steer with this stick input (relative to the camera, like WASD) instead of the devices.</summary>
        public bool TestDriving { get; set; }
        public Vector2 TestMove { get; set; }
        /// <summary>For tests: hold sprint (the board's boost).</summary>
        public bool TestBoost { get; set; }

        CharacterController controller;
        Vector3 velocity;   // vertical part in .y
        Vector3 planar;     // horizontal velocity, kept between frames for the board's momentum

        /// <summary>His speed over the ground (walking, running or on the board), in meters a second.</summary>
        public Vector3 Planar => planar;
        float lastYaw;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            controller.height = 1.8f;
            controller.radius = 0.35f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.stepOffset = 0.4f;
            controller.slopeLimit = 50f;
        }

        /// <summary>How far off the floor the controller holds him (its skin): his body is drawn that much lower, so his
        /// feet are on the ground (the Nov 26 playtest: he hovered 8 cm over every floor, plainest on coming into a lobby).</summary>
        public float Skin => controller != null ? controller.skinWidth : 0.08f;

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            controller.enabled = false;
            // Set down at his resting height over the floor under the spot (its skin's width), as walking leaves him, not
            // a few centimetres off it until he next moves.
            Physics.SyncTransforms();
            int mask = gameObject.layer != 0 ? ~(1 << gameObject.layer) : ~0;
            if (Physics.Raycast(position + Vector3.up * 0.6f, Vector3.down, out var hit, 1.6f, mask, QueryTriggerInteraction.Ignore))
                position.y = hit.point.y + Skin;
            transform.SetPositionAndRotation(position, rotation);
            velocity = Vector3.zero;
            planar = Vector3.zero;
            controller.enabled = true;
            if (cameraRig != null) cameraRig.SnapBehind();
        }

        public void SetRiding(bool riding)
        {
            if (board == null || board.Riding == riding) return;
            board.SetRiding(riding);
            controller.stepOffset = riding ? 0.6f : 0.4f;
            if (cameraRig != null) cameraRig.Riding = riding; // it blends back and up, and returns as he steps off
        }

        /// <summary>Held in a pose by a scene (Vela's shift at Dispatch): he doesn't move himself; the scene places him, and
        /// his legs go at <see cref="PoseSpeed"/> (a step to the counter), held at exactly 0 the rest of the time.</summary>
        public bool Posed { get; set; }
        public float PoseSpeed { get; set; }

        void Update()
        {
            if (Posed) { Sprinting = false; planar = Vector3.zero; velocity = Vector3.zero; if (character != null) character.Settle(PoseSpeed); return; }
            var kb = Keyboard.current;
            var pad = Gamepad.current;

            Vector2 input = Vector2.zero;
            bool sprint = false, jump = false, interact = false, walk = false, toggleBoard = false;
            if (kb != null)
            {
                input += new Vector2((kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0), (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0));
                sprint |= kb.leftShiftKey.isPressed && !ShiftTaken;
                walk |= kb.leftCtrlKey.isPressed;
                jump |= kb.spaceKey.wasPressedThisFrame;
                interact |= kb.eKey.wasPressedThisFrame;
                toggleBoard |= kb.hKey.wasPressedThisFrame;
            }
            if (pad != null)
            {
                input += pad.leftStick.ReadValue();
                sprint |= pad.leftStickButton.isPressed || (pad.rightTrigger.isPressed && !ShiftTaken);
                jump |= pad.buttonSouth.wasPressedThisFrame;
                interact |= pad.buttonWest.wasPressedThisFrame;
                toggleBoard |= pad.buttonNorth.wasPressedThisFrame;
            }
            if (TestDriving) { input = TestMove; sprint = TestBoost && !ShiftTaken; walk = false; jump = false; interact = false; toggleBoard = false; }
            Sprinting = sprint;
            input = Vector2.ClampMagnitude(input, 1f);
            if (Frozen) { input = Vector2.zero; jump = false; interact = false; toggleBoard = false; }

            if (toggleBoard && board != null && (board.Riding || (boardAllowed && !Heavy))) SetRiding(!board.Riding);
            else if (toggleBoard && board != null && Heavy) BoardRefused = true;
            bool riding = Riding;

            float yaw = cameraRig != null ? cameraRig.Yaw : transform.eulerAngles.y;
            var forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            var move = forward * input.y + right * input.x;

            if (riding)
            {
                var target = move * (sprint ? boostSpeed : boardSpeed);
                float rate = target.sqrMagnitude >= planar.sqrMagnitude ? boardAccel : boardBrake;
                planar = Vector3.MoveTowards(planar, target, rate * Time.deltaTime);
                if (planar.sqrMagnitude > 0.25f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(planar, Vector3.up), 360f * Time.deltaTime);
            }
            else
            {
                float speed = (walk ? walkSpeed : sprint ? sprintSpeed : runSpeed) * (Heavy ? HeavyScale : 1f);
                planar = move * speed;
                if (move.sqrMagnitude > 0.001f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(move, Vector3.up), turnSpeed * Time.deltaTime);
            }

            bool grounded = controller.isGrounded;
            if (grounded && velocity.y < 0f) velocity.y = -2f;
            if (grounded && jump)
            {
                velocity.y = Mathf.Sqrt((riding ? boardJump : jumpHeight) * -2f * gravity);
                if (character != null && !riding) character.Jump();
            }
            velocity.y += gravity * Time.deltaTime;
            controller.Move((planar + Vector3.up * velocity.y) * Time.deltaTime);

            var flat = controller.velocity; flat.y = 0f;
            if (!riding) planar = flat.sqrMagnitude < planar.sqrMagnitude ? flat : planar; // lose speed when blocked
            else if (flat.sqrMagnitude < planar.sqrMagnitude * 0.25f) planar = flat;      // hit a wall: stop the board
            if (character != null) character.SetMotion(riding ? 0f : flat.magnitude, controller.isGrounded);

            float yawNow = transform.eulerAngles.y;
            if (board != null) board.Drive(flat.magnitude, Time.deltaTime > 0f ? Mathf.DeltaAngle(lastYaw, yawNow) / Time.deltaTime : 0f);
            lastYaw = yawNow;

            Current = findInteraction != null && !Frozen ? findInteraction(transform.position) : null;
            if (interact && Current != null) Current.run?.Invoke();
        }
    }

    /// <summary>Something the player can do from where they stand: enter a building, leave, take the elevator, fix a bug.</summary>
    public class Interaction
    {
        public string prompt;
        public System.Action run;
    }
}
