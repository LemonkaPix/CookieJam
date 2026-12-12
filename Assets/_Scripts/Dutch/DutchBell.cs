using UnityEngine;

namespace DutchGame
{
    /// <summary>
    /// Tactile physical brass desk bell sitting on the table.
    /// Click it on your turn to call "DUTCH!".
    /// </summary>
    public class DutchBell : MonoBehaviour
    {
        [SerializeField] private Transform _plunger;
        [SerializeField] private MeshRenderer _domeRenderer;

        private Vector3 _plungerRestPos;
        private float _pressAnim;
        private bool _hovered;
        private bool _canUse = true;
        private MaterialPropertyBlock _mpb;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (_plunger != null)
                _plungerRestPos = _plunger.localPosition;
        }

        public void Initialize(Transform plunger, MeshRenderer dome)
        {
            _plunger = plunger;
            _domeRenderer = dome;
            if (_plunger != null)
                _plungerRestPos = _plunger.localPosition;
        }

        public void SetInteractable(bool canUse)
        {
            _canUse = canUse;
            UpdateGlow();
        }

        public void SetHover(bool hovered)
        {
            _hovered = hovered;
            UpdateGlow();
        }

        public void Ring()
        {
            _pressAnim = 1f;
        }

        private void UpdateGlow()
        {
            if (_domeRenderer == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _domeRenderer.GetPropertyBlock(_mpb);

            Color em = Color.black;
            if (_canUse && _hovered)
                em = new Color(0.55f, 0.38f, 0.08f, 1f);
            else if (!_canUse)
                em = Color.black;

            _mpb.SetColor(EmissionColorId, em);
            _domeRenderer.SetPropertyBlock(_mpb);
        }

        private void Update()
        {
            if (_pressAnim > 0f)
            {
                _pressAnim = Mathf.Max(0f, _pressAnim - Time.deltaTime * 4.5f);
                float dip = Mathf.Sin(_pressAnim * Mathf.PI) * 0.012f;
                if (_plunger != null)
                    _plunger.localPosition = _plungerRestPos - Vector3.up * dip;

                // Subtle vibration on bell body
                float wobble = Mathf.Sin(_pressAnim * 38f) * _pressAnim * 3f;
                transform.localRotation = Quaternion.Euler(wobble, 0f, -wobble);
            }
            else
            {
                if (_plunger != null)
                    _plunger.localPosition = _plungerRestPos;
                transform.localRotation = Quaternion.identity;
            }
        }
    }
}
