using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Template25D.Rendering
{
    /// <summary>
    /// HD-2D Miniature Diorama Camera Controller.
    /// Uses a low-FOV (~28 deg) angled perspective projection (~36 deg pitch) for true 3D voxel parallax,
    /// smooth critically damped tracking, and automatic Tilt-Shift Bokeh Depth-of-Field focus tracking.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    public class Camera25DController : MonoBehaviour
    {
        [Header("Target Tracking")]
        public Transform target;
        public Vector3 targetOffset = new Vector3(0f, 0.85f, 0f);
        [Range(0.01f, 0.6f)] public float smoothTime = 0.14f;
        [Range(0f, 2f)] public float lookAheadDistance = 0.55f;

        [Header("Diorama Framing")]
        [Range(20f, 55f)] public float pitchDegrees = 36f;
        [Range(-180f, 180f)] public float yawDegrees = 0f;
        [Range(6f, 35f)] public float distance = 14.5f;
        [Range(18f, 45f)] public float fieldOfView = 28f;

        [Header("Tilt-Shift Depth of Field Sync")]
        public Volume postProcessVolume;
        public bool autoSyncDepthOfFieldFocus = true;

        private Camera _camera;
        private Vector3 _followVelocity;
        private Vector3 _lastTargetPos;
        private Vector3 _smoothedLookAhead;

        private void OnEnable()
        {
            _camera = GetComponent<Camera>();
            ApplyCameraSettings();
            if (target != null)
            {
                _lastTargetPos = target.position;
                SnapToTarget();
            }
        }

        private void LateUpdate()
        {
            ApplyCameraSettings();
            if (target == null)
                return;

            Quaternion rigRot = Quaternion.Euler(pitchDegrees, yawDegrees, 0f);
            transform.rotation = rigRot;

            Vector3 anchor = target.position + targetOffset;

            if (Application.isPlaying)
            {
                Vector3 delta = (target.position - _lastTargetPos) / Mathf.Max(Time.deltaTime, 0.0001f);
                delta.y = 0f;
                _lastTargetPos = target.position;

                Vector3 desiredAhead = delta.sqrMagnitude > 0.05f
                    ? delta.normalized * lookAheadDistance
                    : Vector3.zero;
                _smoothedLookAhead = Vector3.Lerp(_smoothedLookAhead, desiredAhead, 1f - Mathf.Exp(-6f * Time.deltaTime));

                Vector3 desiredPos = anchor + _smoothedLookAhead - (rigRot * Vector3.forward * distance);
                transform.position = Vector3.SmoothDamp(transform.position, desiredPos, ref _followVelocity, smoothTime);
            }
            else
            {
                transform.position = anchor - (rigRot * Vector3.forward * distance);
            }

            SyncDepthOfField(anchor);
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            Quaternion rigRot = Quaternion.Euler(pitchDegrees, yawDegrees, 0f);
            transform.rotation = rigRot;
            Vector3 anchor = target.position + targetOffset;
            transform.position = anchor - (rigRot * Vector3.forward * distance);
            _followVelocity = Vector3.zero;
            SyncDepthOfField(anchor);
        }

        private void ApplyCameraSettings()
        {
            if (_camera == null) _camera = GetComponent<Camera>();
            if (_camera == null) return;

            _camera.orthographic = false;
            _camera.fieldOfView = fieldOfView;
            _camera.nearClipPlane = 0.3f;
            _camera.farClipPlane = 120f;

            var camData = _camera.GetUniversalAdditionalCameraData();
            if (camData != null)
            {
                camData.renderPostProcessing = true;
                camData.renderShadows = true;
                camData.antialiasing = AntialiasingMode.None;
            }
        }

        private void SyncDepthOfField(Vector3 focusWorldPoint)
        {
            if (!autoSyncDepthOfFieldFocus || postProcessVolume == null || postProcessVolume.sharedProfile == null)
                return;

            if (postProcessVolume.sharedProfile.TryGet(out DepthOfField dof))
            {
                float dist = Vector3.Distance(transform.position, focusWorldPoint);
                dof.focusDistance.value = Mathf.Max(1f, dist);
            }
        }
    }
}
