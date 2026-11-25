using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity
{
    /// <summary>Preview camera for testing the city: WASD to move, Q/E down/up, hold right mouse to look, Shift for speed.</summary>
    public class FlyCamera : MonoBehaviour
    {
        public float speed = 40f;
        public float fastSpeed = 160f;
        public float lookSensitivity = 0.15f;

        float yaw, pitch;

        void OnEnable()
        {
            var e = transform.eulerAngles;
            yaw = e.y;
            pitch = e.x > 180f ? e.x - 360f : e.x;
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null) return;

            if (mouse != null && mouse.rightButton.isPressed)
            {
                var d = mouse.delta.ReadValue() * lookSensitivity;
                yaw += d.x;
                pitch = Mathf.Clamp(pitch - d.y, -89f, 89f);
                transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            }

            var move = new Vector3(
                (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f),
                (kb.eKey.isPressed ? 1f : 0f) - (kb.qKey.isPressed ? 1f : 0f),
                (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f));
            float s = kb.leftShiftKey.isPressed ? fastSpeed : speed;
            transform.position += transform.TransformDirection(move) * s * GameClock.UnscaledDelta;
        }
    }
}
