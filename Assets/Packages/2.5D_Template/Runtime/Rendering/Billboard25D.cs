using UnityEngine;

namespace Template25D.Rendering
{
    public enum BillboardMode25D
    {
        /// <summary>Matches camera yaw and tilts backward by a fraction of camera pitch (ideal for characters, bushes, grass).</summary>
        CameraAlignedPitch = 0,
        /// <summary>Rotates strictly around the vertical Y axis to face camera yaw (ideal for tall trees and vertical columns).</summary>
        CylindricalYOnly = 1,
        /// <summary>Applies a fixed pitch angle without tracking camera movement.</summary>
        FixedWorldPitch = 2
    }

    /// <summary>
    /// Orients 2D pixel-art SpriteRenderers inside the 3D diorama world so they maintain crisp proportions
    /// and cast realistic 3D shadows onto voxel geometry.
    /// </summary>
    [ExecuteAlways]
    public class Billboard25D : MonoBehaviour
    {
        public BillboardMode25D mode = BillboardMode25D.CameraAlignedPitch;

        [Range(0f, 1f), Tooltip("0 = strictly upright, 1 = parallel to camera image plane.")]
        public float pitchInfluence = 0.75f;

        [Tooltip("Used when mode is FixedWorldPitch.")]
        public float fixedPitchDegrees = 28f;

        private Transform _cachedCamera;

        private void OnEnable()
        {
            ConfigureSpriteShadows();
            UpdateOrientation();
        }

        private void LateUpdate()
        {
            UpdateOrientation();
        }

        public void ConfigureSpriteShadows()
        {
            var sr = GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
                sr.receiveShadows = true;
            }
        }

        public void UpdateOrientation()
        {
            if (mode == BillboardMode25D.FixedWorldPitch)
            {
                transform.rotation = Quaternion.Euler(fixedPitchDegrees, 0f, 0f);
                return;
            }

            if (_cachedCamera == null || !_cachedCamera.gameObject.activeInHierarchy)
            {
                Camera mainCam = Camera.main;
                if (mainCam != null)
                    _cachedCamera = mainCam.transform;
            }

            if (_cachedCamera == null)
                return;

            Vector3 camEuler = _cachedCamera.eulerAngles;
            float yaw = camEuler.y;
            float pitch = camEuler.x;
            if (pitch > 180f) pitch -= 360f;

            if (mode == BillboardMode25D.CylindricalYOnly)
            {
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
            else
            {
                transform.rotation = Quaternion.Euler(pitch * pitchInfluence, yaw, 0f);
            }
        }
    }
}
