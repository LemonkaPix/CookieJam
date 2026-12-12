using UnityEngine;
using UnityEngine.InputSystem;

namespace Seiko.Magazyn2K
{
    /// <summary>
    /// Optional preview camera controller for exploring the 2K warehouse in Play Mode:
    /// Keys 1/2/3 jump between the exact 3 Blender cameras; RMB + WASD + Mouse flies freely.
    /// Safe to disable or replace with your own player controller.
    /// </summary>
    public class MagazynCameraExplorer : MonoBehaviour
    {
        public Transform[] presetCameras;
        public float moveSpeed = 5f;
        public float boostMultiplier = 2.5f;
        public float lookSensitivity = 0.18f;

        private float _yaw;
        private float _pitch;

        private void Start()
        {
            var e = transform.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180f ? e.x - 360f : e.x;
        }

        private void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null) return;

            if (presetCameras != null)
            {
                if (kb.digit1Key.wasPressedThisFrame && presetCameras.Length > 0) JumpTo(0);
                if (kb.digit2Key.wasPressedThisFrame && presetCameras.Length > 1) JumpTo(1);
                if (kb.digit3Key.wasPressedThisFrame && presetCameras.Length > 2) JumpTo(2);
            }

            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _yaw += delta.x * lookSensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * lookSensitivity, -85f, 85f);
                transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);

                Vector3 move = Vector3.zero;
                if (kb.wKey.isPressed) move += transform.forward;
                if (kb.sKey.isPressed) move -= transform.forward;
                if (kb.dKey.isPressed) move += transform.right;
                if (kb.aKey.isPressed) move -= transform.right;
                if (kb.eKey.isPressed) move += Vector3.up;
                if (kb.qKey.isPressed) move -= Vector3.up;

                float spd = moveSpeed * (kb.leftShiftKey.isPressed ? boostMultiplier : 1f);
                transform.position += move.normalized * (spd * Time.deltaTime);
            }
        }

        public void JumpTo(int idx)
        {
            if (presetCameras == null || idx < 0 || idx >= presetCameras.Length || presetCameras[idx] == null)
                return;
            transform.SetPositionAndRotation(presetCameras[idx].position, presetCameras[idx].rotation);
            var cam = GetComponent<Camera>();
            var presetCam = presetCameras[idx].GetComponent<Camera>();
            if (cam != null && presetCam != null)
                cam.fieldOfView = presetCam.fieldOfView;
            var e = transform.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180f ? e.x - 360f : e.x;
        }
    }
}
