using UnityEngine;

namespace DutchGame
{
    /// <summary>
    /// Physical 3D paper Rules Sheet lying on the table.
    /// Click it (or press [H]) to smoothly pick it up in front of the First-Person camera and read the rules;
    /// click anywhere (or press [H] / [Esc] / [Space]) to place it back onto the table.
    /// Local +Y = printed front normal, Local +Z = top of sheet.
    /// </summary>
    public class RulesSheet : MonoBehaviour
    {
        public bool IsReading { get; private set; }

        [SerializeField] private MeshRenderer _highlightRenderer;
        [SerializeField] private float _readDistance = 0.34f;
        [SerializeField] private float _readScale = 1.25f;
        [SerializeField] private float _lerpSpeed = 12f;

        private Vector3 _restPosition;
        private Quaternion _restRotation;
        private Vector3 _restScale;
        private Camera _readCamera;
        private bool _isHovered;

        private void Awake()
        {
            _restPosition = transform.position;
            _restRotation = transform.rotation;
            _restScale = transform.localScale;
            if (_highlightRenderer != null)
                _highlightRenderer.enabled = false;
        }

        public void Initialize(MeshRenderer highlightRenderer)
        {
            _highlightRenderer = highlightRenderer;
            if (_highlightRenderer != null)
                _highlightRenderer.enabled = false;
        }

        public void SetHover(bool hovered)
        {
            _isHovered = hovered && !IsReading;
            if (_highlightRenderer != null)
                _highlightRenderer.enabled = _isHovered;
        }

        public void SetReading(bool reading, Camera cam)
        {
            IsReading = reading;
            _readCamera = cam;
            if (reading)
                SetHover(false);
        }

        private void LateUpdate()
        {
            Vector3 targetPos;
            Quaternion targetRot;
            Vector3 targetScale;

            if (IsReading && _readCamera != null)
            {
                Transform ct = _readCamera.transform;
                targetPos = ct.position + ct.forward * _readDistance - ct.up * 0.008f;
                // Local +Z (top of sheet) = cam.up; Local +Y (front normal) = -cam.forward (facing player's eyes)
                targetRot = Quaternion.LookRotation(ct.up, -ct.forward);
                targetScale = _restScale * _readScale;
            }
            else
            {
                float lift = _isHovered ? 0.012f : 0f;
                targetPos = _restPosition + Vector3.up * lift;
                targetRot = _restRotation;
                targetScale = _restScale;
            }

            float dt = Time.deltaTime * _lerpSpeed;
            transform.position = Vector3.Lerp(transform.position, targetPos, dt);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt);
            transform.localScale = Vector3.Lerp(transform.localScale, targetScale, dt);
        }
    }
}
