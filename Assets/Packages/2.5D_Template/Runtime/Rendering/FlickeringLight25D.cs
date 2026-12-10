using UnityEngine;

namespace Template25D.Rendering
{
    /// <summary>
    /// Smooth Perlin-noise flicker for 3D point lights on torches, campfires, and lanterns.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class FlickeringLight25D : MonoBehaviour
    {
        [Header("Intensity & Range")]
        public float baseIntensity = 4.2f;
        public float intensityJitter = 0.85f;
        public float baseRange = 7.5f;
        public float rangeJitter = 0.55f;

        [Header("Flicker Motion")]
        public float flickerSpeed = 6.5f;
        public Color warmCoreColor = new Color(1.0f, 0.64f, 0.24f);
        public Color warmPeakColor = new Color(1.0f, 0.78f, 0.38f);

        private Light _light;
        private float _phaseSeed;
        private Vector3 _initialLocalPos;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _phaseSeed = Random.Range(0f, 100f);
            _initialLocalPos = transform.localPosition;
        }

        private void Update()
        {
            if (_light == null) return;

            float t = Time.time * flickerSpeed + _phaseSeed;
            float n = Mathf.PerlinNoise(t, _phaseSeed * 0.37f);
            float n2 = Mathf.PerlinNoise(_phaseSeed * 0.71f, t * 1.4f);

            float centered = (n - 0.5f) * 2f;
            _light.intensity = Mathf.Max(0.1f, baseIntensity + centered * intensityJitter);
            _light.range = Mathf.Max(1f, baseRange + (n2 - 0.5f) * 2f * rangeJitter);
            _light.color = Color.Lerp(warmCoreColor, warmPeakColor, n);

            transform.localPosition = _initialLocalPos + new Vector3(
                (n - 0.5f) * 0.05f,
                (n2 - 0.5f) * 0.05f,
                0f
            );
        }
    }
}
