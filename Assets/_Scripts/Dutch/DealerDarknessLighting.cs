using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DutchGame
{
    /// <summary>Temporarily blacks out the room while the Dealer's unlit eyes remain visible.</summary>
    public class DealerDarknessLighting : MonoBehaviour
    {
        private struct LightState { public Light Light; public bool Enabled; public float Intensity; }
        private struct ProbeState { public ReflectionProbe Probe; public float Intensity; }
        private readonly List<LightState> _lights = new List<LightState>();
        private readonly List<ProbeState> _probes = new List<ProbeState>();
        private readonly List<Renderer> _glowingRenderers = new List<Renderer>();
        private bool _active;
        private bool _fogEnabled;
        private FogMode _fogMode;
        private float _fogDensity, _fogStart, _fogEnd, _ambientIntensity, _reflectionIntensity;
        private AmbientMode _ambientMode;
        private Color _fogColor, _sky, _equator, _ground, _ambientLight, _cameraBackground;
        private SphericalHarmonicsL2 _ambientProbe;
        private Camera _camera;
        private Light _playerLight;
        private const float PlayerLightIntensity = .6f;

        public void BeginDarkness()
        {
            // Replaying the intro must not capture an already darkened room as its baseline.
            RestoreRoom();
            _lights.Clear(); _probes.Clear(); _glowingRenderers.Clear();
            foreach (var light in Object.FindObjectsByType<Light>())
                if (light != _playerLight)
                    _lights.Add(new LightState { Light = light, Enabled = light.enabled, Intensity = light.intensity });
            foreach (var probe in Object.FindObjectsByType<ReflectionProbe>())
                _probes.Add(new ProbeState { Probe = probe, Intensity = probe.intensity });
            foreach (var renderer in Object.FindObjectsByType<Renderer>())
            {
                if (!renderer.enabled || renderer.transform.IsChildOf(transform)) continue;
                bool glows = renderer is ParticleSystemRenderer;
                foreach (var material in renderer.sharedMaterials)
                    if (material != null && ((material.HasProperty("_EmissionColor") && material.GetColor("_EmissionColor").maxColorComponent > .01f)
                        || (material.shader != null && material.shader.name == "Dutch/Factory Light Shaft"))) glows = true;
                if (glows) _glowingRenderers.Add(renderer);
            }
            _fogEnabled = RenderSettings.fog; _fogMode = RenderSettings.fogMode;
            _fogDensity = RenderSettings.fogDensity; _fogStart = RenderSettings.fogStartDistance; _fogEnd = RenderSettings.fogEndDistance;
            _fogColor = RenderSettings.fogColor; _ambientMode = RenderSettings.ambientMode;
            _sky = RenderSettings.ambientSkyColor; _equator = RenderSettings.ambientEquatorColor;
            _ground = RenderSettings.ambientGroundColor; _ambientLight = RenderSettings.ambientLight;
            _ambientIntensity = RenderSettings.ambientIntensity; _reflectionIntensity = RenderSettings.reflectionIntensity;
            _ambientProbe = RenderSettings.ambientProbe;
            _camera = Camera.main;
            if (_camera != null) _cameraBackground = _camera.backgroundColor;
            if (_playerLight == null)
            {
                var go = new GameObject("IntroPlayerTableLight");
                go.transform.position = new Vector3(0f, 1.25f, -.78f);
                go.transform.LookAt(new Vector3(0f, .78f, -.35f));
                _playerLight = go.AddComponent<Light>();
                _playerLight.type = LightType.Spot;
                _playerLight.color = new Color(.65f, .77f, 1f);
                _playerLight.range = 1.1f;
                _playerLight.spotAngle = 95f;
                _playerLight.innerSpotAngle = 50f;
                _playerLight.shadows = LightShadows.None;
                // Unparented so the pool stays fixed while the Dealer moves.
            }
            _active = true;
            SetReveal(0f);
        }

        public void SetReveal(float reveal)
        {
            if (!_active) return;
            reveal = Mathf.Clamp01(reveal);
            if (reveal >= .999f) { RestoreRoom(); return; }
            foreach (var state in _lights)
                if (state.Light != null)
                {
                    state.Light.enabled = state.Enabled && reveal > .001f;
                    state.Light.intensity = state.Intensity * reveal;
                }
            if (_playerLight != null)
            {
                _playerLight.enabled = true;
                _playerLight.intensity = PlayerLightIntensity * (1f - reveal);
            }
            foreach (var state in _probes)
                if (state.Probe != null) state.Probe.intensity = state.Intensity * reveal;
            foreach (var renderer in _glowingRenderers)
                if (renderer != null) renderer.enabled = reveal > .35f;
            RenderSettings.ambientIntensity = _ambientIntensity * reveal;
            RenderSettings.reflectionIntensity = _reflectionIntensity * reveal;
            RenderSettings.ambientSkyColor = Color.Lerp(Color.black, _sky, reveal);
            RenderSettings.ambientEquatorColor = Color.Lerp(Color.black, _equator, reveal);
            RenderSettings.ambientGroundColor = Color.Lerp(Color.black, _ground, reveal);
            RenderSettings.ambientLight = Color.Lerp(Color.black, _ambientLight, reveal);
            var ambient = _ambientProbe;
            for (int channel = 0; channel < 3; channel++)
                for (int coefficient = 0; coefficient < 9; coefficient++) ambient[channel, coefficient] *= reveal;
            RenderSettings.ambientProbe = ambient;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(Color.black, _fogColor, reveal);
            RenderSettings.fogDensity = Mathf.Lerp(.9f, _fogDensity, reveal);
            if (_camera != null) _camera.backgroundColor = Color.Lerp(Color.black, _cameraBackground, reveal);
        }

        public void RestoreRoom()
        {
            if (!_active) return;
            _active = false;
            if (_playerLight != null) _playerLight.enabled = false;
            foreach (var state in _lights)
                if (state.Light != null) { state.Light.intensity = state.Intensity; state.Light.enabled = state.Enabled; }
            foreach (var state in _probes)
                if (state.Probe != null) state.Probe.intensity = state.Intensity;
            foreach (var renderer in _glowingRenderers)
                if (renderer != null) renderer.enabled = true;
            RenderSettings.ambientMode = _ambientMode;
            RenderSettings.ambientSkyColor = _sky; RenderSettings.ambientEquatorColor = _equator;
            RenderSettings.ambientGroundColor = _ground; RenderSettings.ambientLight = _ambientLight;
            RenderSettings.ambientIntensity = _ambientIntensity; RenderSettings.ambientProbe = _ambientProbe;
            RenderSettings.reflectionIntensity = _reflectionIntensity;
            RenderSettings.fog = _fogEnabled; RenderSettings.fogMode = _fogMode;
            RenderSettings.fogColor = _fogColor; RenderSettings.fogDensity = _fogDensity;
            RenderSettings.fogStartDistance = _fogStart; RenderSettings.fogEndDistance = _fogEnd;
            if (_camera != null) _camera.backgroundColor = _cameraBackground;
        }

        private void OnDisable() => RestoreRoom();

        private void OnDestroy()
        {
            RestoreRoom();
            if (_playerLight != null) Destroy(_playerLight.gameObject);
        }
    }
}
