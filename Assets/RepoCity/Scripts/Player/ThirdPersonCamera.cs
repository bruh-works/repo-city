using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity
{
    /// <summary>
    /// Third-person orbit camera: mouse or right stick to look, wheel to zoom, and it pulls in
    /// when a wall or building is between it and the player. Click the game to capture the mouse; Esc releases it.
    /// </summary>
    public class ThirdPersonCamera : MonoBehaviour
    {
        public Transform target;

        /// <summary>Tilts the camera: positive looks down at Repo Man, negative looks up past him (-25 to 70).</summary>
        public void SetPitch(float degrees) => pitch = Mathf.Clamp(degrees, -25f, 70f);
        public Vector3 targetOffset = new Vector3(0f, 1.6f, 0f);
        public float distance = 5.5f;
        public float minDistance = 2f;
        public float maxDistance = 12f;
        public float mouseSensitivity = 0.12f;
        public float stickSensitivity = 140f;
        public float collisionRadius = 0.3f;
        public LayerMask collisionMask = ~0;

        public float Yaw { get; private set; }
        float pitch = 12f;
        float currentDistance;

        void Start()
        {
            currentDistance = distance;
            if (target != null) Yaw = target.eulerAngles.y;
        }

        /// <summary>Puts the camera straight behind the target, e.g. after a teleport.</summary>
        public void SnapBehind()
        {
            if (target == null) return;
            Yaw = target.eulerAngles.y;
            pitch = 12f;
            currentDistance = distance;
            LateUpdate();
        }

        void LateUpdate()
        {
            if (target == null) return;
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            var pad = Gamepad.current;

            if (mouse != null && mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;

            Vector2 look = Vector2.zero;
            if (mouse != null && (Cursor.lockState == CursorLockMode.Locked || mouse.rightButton.isPressed))
                look += mouse.delta.ReadValue() * mouseSensitivity;
            if (pad != null) look += pad.rightStick.ReadValue() * stickSensitivity * Time.unscaledDeltaTime;
            Yaw += look.x;
            pitch = Mathf.Clamp(pitch - look.y, -25f, 70f);

            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * 0.8f, minDistance, maxDistance);
            }

            var rot = Quaternion.Euler(pitch, Yaw, 0f);
            var focus = target.position + targetOffset;
            float want = distance;
            if (Physics.SphereCast(focus, collisionRadius, rot * Vector3.back, out var hit, distance, collisionMask, QueryTriggerInteraction.Ignore))
                want = Mathf.Max(0.6f, hit.distance - 0.1f);
            currentDistance = want < currentDistance ? want : Mathf.Lerp(currentDistance, want, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));

            transform.SetPositionAndRotation(focus - rot * Vector3.forward * currentDistance, rot);
        }
    }
}
