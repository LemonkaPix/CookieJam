using UnityEngine;
using Template25D.Rendering;

namespace Template25D.Environment
{
    /// <summary>
    /// Interactive HD-2D stone torch / brazier (inspired by the reference showcase).
    /// Emits warm 3D shadow-casting flickering light and erupts with physical 3D bouncing pixel sparks when struck.
    /// </summary>
    public class TorchBrazier25D : MonoBehaviour, IHittable25D
    {
        [Header("Torch References")]
        public FlickeringLight25D flickeringLight;
        public ParticleSystem ambientEmbers;
        public ParticleSystem hitSparkBurst;

        [Header("Hit Reaction")]
        public int sparksOnHit = 36;
        public float flashMultiplier = 1.8f;

        private float _flashTimer;
        private float _savedBaseIntensity;

        private void Start()
        {
            if (flickeringLight != null)
                _savedBaseIntensity = flickeringLight.baseIntensity;
        }

        private void Update()
        {
            if (_flashTimer > 0f && flickeringLight != null)
            {
                _flashTimer -= Time.deltaTime;
                float lerp = Mathf.Clamp01(_flashTimer / 0.22f);
                flickeringLight.baseIntensity = Mathf.Lerp(_savedBaseIntensity, _savedBaseIntensity * flashMultiplier, lerp);
            }
        }

        public void OnHit25D(Vector3 hitOrigin, Vector3 hitDirection)
        {
            _flashTimer = 0.22f;
            if (hitSparkBurst != null)
            {
                var emitParams = new ParticleSystem.EmitParams
                {
                    applyShapeToPosition = true
                };
                hitSparkBurst.Emit(emitParams, sparksOnHit);
            }
        }
    }
}
