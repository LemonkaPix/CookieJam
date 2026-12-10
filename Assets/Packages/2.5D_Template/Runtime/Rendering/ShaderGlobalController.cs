using UnityEngine;

namespace Template25D.Rendering
{
    /// <summary>
    /// Broadcasts global HD-2D shader uniforms (_HD2D_PlayerPos and _HD2D_WindParams)
    /// for real-time foliage wind sway, player grass-bending, and drifting forest canopy shadows.
    /// </summary>
    [ExecuteAlways]
    public class ShaderGlobalController : MonoBehaviour
    {
        public static ShaderGlobalController Instance { get; private set; }

        [Header("Player Interaction Target")]
        public Transform playerTransform;

        [Header("Wind & Forest Canopy Gobo Shadows")]
        [Range(0f, 3f)] public float windSpeed = 1.0f;
        [Range(0f, 3f)] public float windStrengthMultiplier = 1.0f;
        [Range(0.05f, 1.0f)] public float canopyShadowScale = 0.26f;
        [Range(0f, 1f)] public float canopyShadowIntensity = 0.42f;

        private float _windClock;
        private float _extraBendPulse;

        private static readonly int PlayerPosId = Shader.PropertyToID("_HD2D_PlayerPos");
        private static readonly int WindParamsId = Shader.PropertyToID("_HD2D_WindParams");

        private void OnEnable()
        {
            Instance = this;
            PushGlobals(0f);
        }

        private void Update()
        {
            float dt = Application.isPlaying ? Time.deltaTime : 0.016f;
            PushGlobals(dt);
        }

        public void TriggerBendPulse(float impulse = 1.1f)
        {
            _extraBendPulse = Mathf.Max(_extraBendPulse, impulse);
        }

        private void PushGlobals(float dt)
        {
            _windClock += dt * windSpeed;
            _extraBendPulse = Mathf.MoveTowards(_extraBendPulse, 0f, dt * 3.5f);

            Vector3 p = playerTransform != null ? playerTransform.position : new Vector3(0f, -999f, 0f);
            Shader.SetGlobalVector(PlayerPosId, new Vector4(p.x, p.y, p.z, _extraBendPulse));
            Shader.SetGlobalVector(WindParamsId, new Vector4(
                Application.isPlaying ? _windClock : (float)Time.realtimeSinceStartup * windSpeed,
                windStrengthMultiplier,
                canopyShadowScale,
                canopyShadowIntensity
            ));
        }
    }
}
