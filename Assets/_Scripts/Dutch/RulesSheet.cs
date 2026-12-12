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
        public bool IsHiddenOnTable { get; private set; }

        [SerializeField] private MeshRenderer _highlightRenderer;
        [SerializeField] private float _readDistance = 0.37f;
        [SerializeField] private float _readScale = 1.18f;
        [SerializeField] private float _lerpSpeed = 12f;

        private Vector3 _restPosition;
        private Quaternion _restRotation;
        private Vector3 _restScale;
        private Camera _readCamera;
        private bool _isHovered;

        // Toss-onto-table animation state (used at the end of the Tutorial)
        private bool _isTossing;
        private Vector3 _tossStartPos;
        private Quaternion _tossStartRot;
        private float _tossElapsed;
        private float _tossDuration = 0.62f;
        private float _highlightPulseTimer;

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

        public void SetHiddenForTutorial(bool hidden)
        {
            IsHiddenOnTable = hidden;
            _isTossing = false;
            _highlightPulseTimer = 0f;
            if (hidden)
            {
                IsReading = false;
                _isHovered = false;
                if (_highlightRenderer != null)
                    _highlightRenderer.enabled = false;
            }
            gameObject.SetActive(!hidden);
        }

        public void EnsureVisibleOnTable()
        {
            IsHiddenOnTable = false;
            _isTossing = false;
            _highlightPulseTimer = 0f;
            IsReading = false;
            gameObject.SetActive(true);
            transform.position = _restPosition;
            transform.rotation = _restRotation;
            transform.localScale = _restScale;
        }

        /// <summary>
        /// Dramatically tosses the Rules Sheet from the Dealer's side onto the table
        /// and briefly flashes its highlight so the player notices the cheat sheet.
        /// </summary>
        public void TossOntoTable()
        {
            IsHiddenOnTable = false;
            IsReading = false;
            gameObject.SetActive(true);

            _tossStartPos = _restPosition + new Vector3(-0.34f, 0.20f, 0.58f);
            _tossStartRot = _restRotation * Quaternion.Euler(14f, 48f, -10f);
            transform.position = _tossStartPos;
            transform.rotation = _tossStartRot;
            transform.localScale = _restScale;

            _tossElapsed = 0f;
            _isTossing = true;
            _highlightPulseTimer = 3.2f;
        }

        public void SetHover(bool hovered)
        {
            _isHovered = hovered && !IsReading && !IsHiddenOnTable;
            UpdateHighlightVisibility();
        }

        public void SetReading(bool reading, Camera cam)
        {
            if (IsHiddenOnTable) return;
            IsReading = reading;
            _readCamera = cam;
            if (reading)
            {
                _isTossing = false;
                _highlightPulseTimer = 0f;
                SetHover(false);
            }
        }

        private void UpdateHighlightVisibility()
        {
            if (_highlightRenderer == null) return;
            bool pulseOn = _highlightPulseTimer > 0f && Mathf.Sin(Time.time * 10f) > -0.25f;
            _highlightRenderer.enabled = !IsReading && (_isHovered || pulseOn);
        }

        private void LateUpdate()
        {
            if (_highlightPulseTimer > 0f)
            {
                _highlightPulseTimer = Mathf.Max(0f, _highlightPulseTimer - Time.deltaTime);
                UpdateHighlightVisibility();
            }

            if (_isTossing)
            {
                _tossElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(_tossElapsed / _tossDuration);
                float ease = 1f - Mathf.Pow(1f - t, 3f);

                Vector3 pos = Vector3.Lerp(_tossStartPos, _restPosition, ease);
                pos.y += 4f * t * (1f - t) * 0.14f;
                transform.position = pos;
                transform.rotation = Quaternion.Slerp(_tossStartRot, _restRotation, ease);
                transform.localScale = _restScale;

                if (t >= 1f)
                {
                    _isTossing = false;
                    transform.position = _restPosition;
                    transform.rotation = _restRotation;
                }
                return;
            }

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
