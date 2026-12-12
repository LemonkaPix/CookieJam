using UnityEngine;
using UnityEngine.InputSystem;

namespace DutchGame
{
    /// <summary>
    /// Buckshot-Roulette-style First-Person seated camera at the card table.
    /// Keeps cursor unlocked for effortless card clicking while adding subtle head parallax,
    /// breathing motion, and impact screen shake.
    /// </summary>
    public class FirstPersonTableCamera : MonoBehaviour
    {
        [Header("Seated Pose")]
        [SerializeField] private Vector3 _basePosition = new Vector3(0f, 1.46f, -1.06f);
        [SerializeField] private Vector3 _baseEuler = new Vector3(44f, 0f, 0f);

        [Header("Subtle Parallax & Idle")]
        [SerializeField] private float _maxYawOffset = 6.5f;
        [SerializeField] private float _maxPitchOffset = 4.5f;
        [SerializeField] private float _smoothSpeed = 5.5f;
        [SerializeField] private float _breathAmplitude = 0.005f;
        [SerializeField] private float _breathFrequency = 0.9f;

        private Vector2 _currentOffset;
        private float _shakeIntensity;
        private float _shakeDecay = 5.5f;

        private void Start()
        {
            transform.position = _basePosition;
            transform.rotation = Quaternion.Euler(_baseEuler);
        }

        public void TriggerShake(float intensity = 0.018f)
        {
            _shakeIntensity = Mathf.Max(_shakeIntensity, intensity);
        }

        private void LateUpdate()
        {
            Vector2 targetOffset = Vector2.zero;
            if (Mouse.current != null && Screen.width > 0 && Screen.height > 0)
            {
                Vector2 mousePos = Mouse.current.position.ReadValue();
                float nx = Mathf.Clamp((mousePos.x / Screen.width) * 2f - 1f, -1f, 1f);
                float ny = Mathf.Clamp((mousePos.y / Screen.height) * 2f - 1f, -1f, 1f);
                targetOffset = new Vector2(nx * _maxYawOffset, -ny * _maxPitchOffset);
            }

            _currentOffset = Vector2.Lerp(_currentOffset, targetOffset, Time.deltaTime * _smoothSpeed);

            float breathY = Mathf.Sin(Time.time * _breathFrequency) * _breathAmplitude;
            Vector3 shakeOffset = Vector3.zero;
            if (_shakeIntensity > 0.0005f)
            {
                shakeOffset = Random.insideUnitSphere * _shakeIntensity;
                _shakeIntensity = Mathf.Lerp(_shakeIntensity, 0f, Time.deltaTime * _shakeDecay);
            }

            transform.position = _basePosition + new Vector3(0f, breathY, 0f) + shakeOffset;
            transform.rotation = Quaternion.Euler(
                _baseEuler.x + _currentOffset.y,
                _baseEuler.y + _currentOffset.x,
                _baseEuler.z
            );
        }
    }
}
