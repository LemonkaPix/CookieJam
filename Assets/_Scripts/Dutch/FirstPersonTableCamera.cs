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
        [SerializeField] private float _maxPitchUpOffset = 22f;
        [SerializeField] private float _maxPitchDownOffset = 5f;
        [SerializeField] private float _smoothSpeed = 5.5f;
        [SerializeField] private float _breathAmplitude = 0.005f;
        [SerializeField] private float _breathFrequency = 0.9f;

        private Vector2 _currentOffset;
        private float _shakeIntensity;
        private float _shakeDecay = 5.5f;

        // First-person drug penalty dip animation (when Player loses a round)
        private float _drugAnimTimer;
        private float _drugAnimDuration = 1.95f;
        private float _drugTargetX;

        // Progressive intoxication dizziness & pass-out state
        private Camera _cam;
        private float _baseFov = 58f;
        private int _intoxicationStage; // 0 = sober, 1 = 1 line, 2 = 2 lines, 3 = pass-out
        private float _dizzyIntensity; // smoothly ramps up so stage 1 creeps in gently
        private float _targetDizzyIntensity;
        private bool _isPassingOut;
        private float _passOutProgress;
        private const float PassOutDuration = 1.45f;

        // Opening wake-up & intro camera framing state
        private bool _isWakingUp;
        private bool _wakeUpAnimating;
        private float _wakeUpProgress = 1f;
        private float _wakeUpDuration = 3.2f;
        private float _introPitchTarget;
        private float _introPitchCurrent;
        private float _introParallaxTarget = 1f;
        private float _introParallaxCurrent = 1f;

        private void Start()
        {
            _cam = GetComponent<Camera>();
            if (_cam != null)
                _baseFov = _cam.fieldOfView;
            transform.position = _basePosition;
            transform.rotation = Quaternion.Euler(_baseEuler);
        }

        public void TriggerShake(float intensity = 0.018f)
        {
            _shakeIntensity = Mathf.Max(_shakeIntensity, intensity);
        }

        public void SetIntoxicationStage(int stage)
        {
            _intoxicationStage = Mathf.Clamp(stage, 0, 3);
            if (_intoxicationStage == 0)
            {
                ResetIntoxication();
                return;
            }
            _targetDizzyIntensity = GetTargetDizzyForStage(_intoxicationStage);
        }

        public void TriggerSnortRush(int newStage)
        {
            _intoxicationStage = Mathf.Clamp(newStage, 0, 3);
            _targetDizzyIntensity = GetTargetDizzyForStage(_intoxicationStage);
        }

        public void TriggerPassOut()
        {
            _intoxicationStage = 3;
            _targetDizzyIntensity = 1.15f;
            _isPassingOut = true;
            _passOutProgress = 0f;
            TriggerShake(0.020f);
        }

        public void ResetIntoxication()
        {
            _intoxicationStage = 0;
            _dizzyIntensity = 0f;
            _targetDizzyIntensity = 0f;
            _isPassingOut = false;
            _passOutProgress = 0f;
            if (_cam != null)
                _cam.fieldOfView = _baseFov;
        }

        /// <summary>
        /// Immediately positions the camera slumped over the table (reverse of pass-out pose)
        /// ready to wake up and lift the gaze toward the opposite side of the table.
        /// The cinematic pitch is absolute, independent of the seated gameplay pitch.
        /// </summary>
        public void SetWakeUpPoseImmediate(float lookPitch = 18f)
        {
            _isPassingOut = false;
            _passOutProgress = 0f;
            _isWakingUp = true;
            _wakeUpAnimating = false;
            _wakeUpProgress = 0f;
            _introPitchTarget = lookPitch - _baseEuler.x;
            _introPitchCurrent = _introPitchTarget;
            _introParallaxTarget = 0.22f;
            _introParallaxCurrent = 0f;
        }

        /// <summary>
        /// Cancels the opening head lift and restores the gameplay camera immediately.
        /// </summary>
        public void FinishWakeUpImmediate()
        {
            _isWakingUp = false;
            _wakeUpAnimating = false;
            _wakeUpProgress = 1f;
            _introPitchTarget = _introPitchCurrent = 0f;
            _introParallaxTarget = _introParallaxCurrent = 1f;
        }

        /// <summary>
        /// Smoothly raises the player's head from the table into seated eye-level.
        /// </summary>
        public void PlayWakeUp(float duration = 3.2f)
        {
            _isWakingUp = true;
            _wakeUpAnimating = true;
            _wakeUpProgress = 0f;
            _wakeUpDuration = Mathf.Max(0.8f, duration);
        }

        /// <summary>
        /// Smoothly guides vertical gaze pitch and mouse parallax responsiveness during intro beats.
        /// Pass (0f, 1f) to restore normal gameplay camera control.
        /// </summary>
        public void SetIntroLookOffset(float pitchOffset, float parallaxWeight = 1f)
        {
            _introPitchTarget = pitchOffset;
            _introParallaxTarget = Mathf.Clamp01(parallaxWeight);
        }

        private static float GetTargetDizzyForStage(int stage)
        {
            return stage switch
            {
                1 => 0.48f,
                2 => 1.0f,
                3 => 1.15f,
                _ => 0f
            };
        }

        /// <summary>
        /// Smoothly dips the first-person camera down toward the exact powder line (targetLineX)
        /// on the table as the player snorts the drug penalty.
        /// </summary>
        public void PlayPlayerDrugPenaltyAnimation(float targetLineX = 0f, float duration = 1.95f)
        {
            _drugTargetX = targetLineX;
            _drugAnimDuration = Mathf.Max(0.6f, duration);
            _drugAnimTimer = _drugAnimDuration;
            TriggerShake(0.020f);
        }

        private void LateUpdate()
        {
            if (DutchPauseMenu.IsPaused) return;
            Vector2 targetOffset = Vector2.zero;
            if (Mouse.current != null && Screen.width > 0 && Screen.height > 0)
            {
                Vector2 mousePos = Mouse.current.position.ReadValue();
                float nx = Mathf.Clamp((mousePos.x / Screen.width) * 2f - 1f, -1f, 1f);
                float ny = Mathf.Clamp((mousePos.y / Screen.height) * 2f - 1f, -1f, 1f);
                float pitchOffset = ny >= 0f
                    ? -ny * _maxPitchUpOffset
                    : -ny * _maxPitchDownOffset;
                targetOffset = new Vector2(nx * _maxYawOffset, pitchOffset);
            }

            _currentOffset = Vector2.Lerp(_currentOffset, targetOffset, Time.deltaTime * _smoothSpeed);

            float breathY = Mathf.Sin(Time.time * _breathFrequency) * _breathAmplitude;
            Vector3 shakeOffset = Vector3.zero;
            if (_shakeIntensity > 0.0005f)
            {
                shakeOffset = Random.insideUnitSphere * _shakeIntensity;
                _shakeIntensity = Mathf.Lerp(_shakeIntensity, 0f, Time.deltaTime * _shakeDecay);
            }

            Vector3 drugPosOffset = Vector3.zero;
            float drugPitchOffset = 0f;
            float drugRollOffset = 0f;
            if (_drugAnimTimer > 0f)
            {
                _drugAnimTimer = Mathf.Max(0f, _drugAnimTimer - Time.deltaTime);
                float p = 1f - (_drugAnimTimer / _drugAnimDuration);
                float sinP = Mathf.Sin(p * Mathf.PI);
                float dip = Mathf.Pow(Mathf.Max(0f, sinP), 0.72f); // smooth lean down, brief dwell while snorting, smooth rise
                float sweepX = Mathf.Lerp(-0.04f, 0.04f, p) * dip;
                drugPosOffset = new Vector3(_drugTargetX * dip + sweepX, -0.32f * dip, 0.28f * dip);
                drugPitchOffset = 18f * dip;
                drugRollOffset = Mathf.Sin(p * Mathf.PI * 3f) * 3.0f * dip;
            }

            // Progressive dizziness / head-spinning sway after snorting lines (ramps in smoothly!)
            _dizzyIntensity = Mathf.MoveTowards(_dizzyIntensity, _targetDizzyIntensity, Time.deltaTime * 0.22f);

            Vector3 dizzyPosOffset = Vector3.zero;
            float dizzyPitch = 0f;
            float dizzyYaw = 0f;
            float dizzyRoll = 0f;
            float fovOffset = 0f;

            if (_dizzyIntensity > 0.001f)
            {
                float t = Time.time;
                float speed = _intoxicationStage >= 2 ? 1.45f : 0.95f;
                dizzyYaw = Mathf.Sin(t * speed) * 3.2f * _dizzyIntensity;
                dizzyPitch = Mathf.Sin(t * speed * 1.4f + 0.8f) * 2.2f * _dizzyIntensity;
                dizzyRoll = Mathf.Sin(t * speed * 0.85f + 1.3f) * 4.8f * _dizzyIntensity;
                dizzyPosOffset = new Vector3(
                    Mathf.Cos(t * speed * 0.9f) * 0.020f * _dizzyIntensity,
                    Mathf.Sin(t * speed * 1.3f) * 0.012f * _dizzyIntensity,
                    0f
                );
                fovOffset = Mathf.Sin(t * speed * 1.1f) * 2.8f * _dizzyIntensity;
            }

            // Visible collapse onto the table when snorting the final (3rd) line
            Vector3 passOutPosOffset = Vector3.zero;
            float passOutPitch = 0f;
            float passOutYaw = 0f;
            float passOutRoll = 0f;
            if (_isPassingOut)
            {
                _passOutProgress = Mathf.Min(1f, _passOutProgress + Time.deltaTime / PassOutDuration);
                // Brief dizzy sway, then unmistakable sideways fall onto the table
                float fall = Mathf.Pow(_passOutProgress, 1.85f);
                float smooth = _passOutProgress * _passOutProgress * (3f - 2f * _passOutProgress);
                float wobble = Mathf.Sin(_passOutProgress * Mathf.PI * 3f) * (1f - _passOutProgress) * 6f;
                passOutPosOffset = new Vector3(0.14f * smooth, -0.52f * fall, 0.22f * smooth);
                passOutPitch = 14f * fall;
                passOutYaw = 14f * smooth;
                passOutRoll = -52f * smooth + wobble;
                fovOffset += -3.5f * smooth;
            }

            // Visible wake-up head lift off the table (reverse of pass-out posture)
            Vector3 wakePosOffset = Vector3.zero;
            float wakePitch = 0f;
            float wakeYaw = 0f;
            float wakeRoll = 0f;
            float wakeParallaxMask = 1f;
            if (_isWakingUp)
            {
                if (_wakeUpAnimating)
                {
                    _wakeUpProgress = Mathf.Min(1f, _wakeUpProgress + Time.deltaTime / _wakeUpDuration);
                    if (_wakeUpProgress >= 1f)
                    {
                        _wakeUpAnimating = false;
                        _isWakingUp = false;
                    }
                }

                float remain = 1f - _wakeUpProgress;
                float smoothRemain = remain * remain * (3f - 2f * remain);
                float liftCurve = Mathf.Pow(remain, 1.45f);
                float groggySway = Mathf.Sin(_wakeUpProgress * Mathf.PI * 2.5f) * remain * 3.8f;

                wakePosOffset = new Vector3(0.11f * smoothRemain, -0.40f * liftCurve, 0.16f * smoothRemain);
                wakePitch = 12f * liftCurve;
                wakeYaw = 10f * smoothRemain;
                wakeRoll = -34f * smoothRemain + groggySway;
                fovOffset += -3.0f * smoothRemain;
                wakeParallaxMask = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_wakeUpProgress - 0.55f) / 0.45f));
            }

            _introPitchCurrent = Mathf.Lerp(_introPitchCurrent, _introPitchTarget, Time.deltaTime * 2.8f);
            _introParallaxCurrent = Mathf.Lerp(_introParallaxCurrent, _introParallaxTarget, Time.deltaTime * 3.2f);

            if (_cam != null)
                _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, _baseFov + fovOffset, Time.deltaTime * 6f);

            float parallaxScale = (_isPassingOut ? (1f - _passOutProgress) : 1f) * _introParallaxCurrent * wakeParallaxMask;

            transform.position = _basePosition + new Vector3(0f, breathY, 0f) + shakeOffset + drugPosOffset + dizzyPosOffset + passOutPosOffset + wakePosOffset;
            transform.rotation = Quaternion.Euler(
                _baseEuler.x + _introPitchCurrent + _currentOffset.y * parallaxScale + drugPitchOffset + dizzyPitch + passOutPitch + wakePitch,
                _baseEuler.y + _currentOffset.x * parallaxScale + dizzyYaw + passOutYaw + wakeYaw,
                _baseEuler.z + drugRollOffset + dizzyRoll + passOutRoll + wakeRoll
            );
        }
    }
}
