using UnityEngine;

namespace Template25D.Environment
{
    /// <summary>
    /// Interactive pixel-art bush / tall foliage that rustles with squash-and-stretch
    /// and emits flying leaf particles when walked through or attacked.
    /// </summary>
    public class InteractiveFoliage25D : MonoBehaviour, IHittable25D
    {
        [Header("Rustle Bounce")]
        public float rustleDuration = 0.35f;
        public float squashAmount = 0.16f;
        public ParticleSystem leafBurstParticles;

        private Vector3 _baseScale = Vector3.one;
        private float _rustleTimer;

        private void Awake()
        {
            _baseScale = transform.localScale;
        }

        private void Update()
        {
            if (_rustleTimer <= 0f)
                return;

            _rustleTimer -= Time.deltaTime;
            float t = 1f - Mathf.Clamp01(_rustleTimer / Mathf.Max(0.05f, rustleDuration));
            float wave = Mathf.Sin(t * Mathf.PI * 3f) * (1f - t) * squashAmount;

            transform.localScale = new Vector3(
                _baseScale.x * (1f + wave),
                _baseScale.y * (1f - wave * 0.8f),
                _baseScale.z
            );

            if (_rustleTimer <= 0f)
                transform.localScale = _baseScale;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other.GetComponent<CharacterController>() != null)
            {
                TriggerRustle(4);
            }
        }

        public void OnHit25D(Vector3 hitOrigin, Vector3 hitDirection)
        {
            TriggerRustle(12);
        }

        public void TriggerRustle(int particleCount = 6)
        {
            _rustleTimer = rustleDuration;
            if (leafBurstParticles != null && particleCount > 0)
            {
                leafBurstParticles.Emit(particleCount);
            }
        }
    }
}
