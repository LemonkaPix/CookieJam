using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DutchGame
{
    /// <summary>
    /// Full-screen procedural intoxication & pass-out visual effects for the Player:
    /// - Smoothly ramping dark tunnel vignette after snorting lines
    /// - Heavy sluggish eyelids / blinking (full brief blackout blinks ~every 20s after 2nd line)
    /// - Full pass-out sequence (struggling blinks -> 100% pitch-black) when snorting the final (3rd) line
    /// </summary>
    public class PlayerIntoxicationFX : MonoBehaviour
    {
        private Canvas _canvas;
        private Texture2D _vignetteTexture;
        private Texture2D _eyelidGradientTexture;

        private RawImage _vignetteImage;
        private RawImage _topEyelid;
        private RawImage _bottomEyelid;
        private RawImage _blackoutImage;

        private int _stage; // 0 = sober, 1 = 1 line, 2 = 2 lines, 3 = passed out
        private float _currentIntensity; // smoothly ramps toward target stage intensity (no sudden pop!)
        private float _targetIntensity;
        private float _blinkTimer;
        private float _blinkDuration;
        private float _blinkElapsed;
        private float _blinkPeakClose;
        private bool _isBlinking;
        private bool _isPassingOut;
        private bool _passedOut;
        private bool _isWakingUp;
        private float _currentEyelidClose;
        private float _currentBlackoutAlpha;
        private Coroutine _passOutRoutine;
        private Coroutine _wakeUpRoutine;

        public bool IsWakingUp => _isWakingUp;

        private void Awake()
        {
            BuildTextures();
            BuildOverlayUI();
            ResetEffects();
        }

        private void OnDestroy()
        {
            if (_vignetteTexture != null) Destroy(_vignetteTexture);
            if (_eyelidGradientTexture != null) Destroy(_eyelidGradientTexture);
        }

        public void SetIntoxicationStage(int stage)
        {
            _stage = Mathf.Clamp(stage, 0, 3);
            if (_stage == 0)
            {
                ResetEffects();
                return;
            }

            _targetIntensity = GetTargetIntensityForStage(_stage);
            if (_blinkTimer <= 0f)
                ScheduleNextBlink();
        }

        /// <summary>
        /// Smoothly ramps intoxication effects up to the new stage after snorting a line.
        /// </summary>
        public void TriggerSnortRush(int newStage)
        {
            _stage = Mathf.Clamp(newStage, 0, 3);
            _targetIntensity = GetTargetIntensityForStage(_stage);
            ScheduleNextBlink();
        }

        /// <summary>
        /// Plays the pass-out sequence after the player collapses onto the table on the final (3rd) line:
        /// eyelids struggle briefly and close completely into 100% pitch-black.
        /// </summary>
        public void TriggerPassOut()
        {
            if (_wakeUpRoutine != null)
            {
                StopCoroutine(_wakeUpRoutine);
                _wakeUpRoutine = null;
            }
            _isWakingUp = false;
            _stage = 3;
            _targetIntensity = 1.2f;
            _isPassingOut = true;
            _passedOut = false;

            if (_passOutRoutine != null)
                StopCoroutine(_passOutRoutine);
            _passOutRoutine = StartCoroutine(PassOutRoutine());
        }

        /// <summary>
        /// Immediately snaps eyelids completely shut and screen to 100% pitch-black
        /// (exact starting state before waking up at the table).
        /// </summary>
        public void SetEyesClosedImmediate()
        {
            if (_passOutRoutine != null)
            {
                StopCoroutine(_passOutRoutine);
                _passOutRoutine = null;
            }
            if (_wakeUpRoutine != null)
            {
                StopCoroutine(_wakeUpRoutine);
                _wakeUpRoutine = null;
            }

            _stage = 0;
            _currentIntensity = 0f;
            _targetIntensity = 0f;
            _isBlinking = false;
            _isPassingOut = false;
            _passedOut = false;
            _isWakingUp = true;

            _currentEyelidClose = 1.1f;
            _currentBlackoutAlpha = 1f;
            ApplyEyelidClose(_currentEyelidClose);
            if (_blackoutImage != null)
                _blackoutImage.color = Color.black;
            if (_vignetteImage != null)
                _vignetteImage.color = new Color(0.02f, 0.01f, 0.03f, 0.60f);
        }

        /// <summary>
        /// Plays the waking-up sequence (reverse of PassOutRoutine):
        /// eyelids struggle open from pitch-black, blink heavily once, then open clearly onto the table.
        /// </summary>
        public Coroutine PlayWakeUp(float speedScale = 1f)
        {
            SetEyesClosedImmediate();
            _wakeUpRoutine = StartCoroutine(WakeUpRoutine(Mathf.Max(0.4f, speedScale)));
            return _wakeUpRoutine;
        }

        public void ResetEffects()
        {
            if (_passOutRoutine != null)
            {
                StopCoroutine(_passOutRoutine);
                _passOutRoutine = null;
            }
            if (_wakeUpRoutine != null)
            {
                StopCoroutine(_wakeUpRoutine);
                _wakeUpRoutine = null;
            }

            _stage = 0;
            _currentIntensity = 0f;
            _targetIntensity = 0f;
            _isBlinking = false;
            _isPassingOut = false;
            _passedOut = false;
            _isWakingUp = false;
            _currentEyelidClose = 0f;
            _currentBlackoutAlpha = 0f;
            _blinkTimer = 10f;

            ApplyEyelidClose(0f);
            if (_vignetteImage != null)
                _vignetteImage.color = new Color(0f, 0f, 0f, 0f);
            if (_blackoutImage != null)
                _blackoutImage.color = new Color(0f, 0f, 0f, 0f);
        }

        private static float GetTargetIntensityForStage(int stage)
        {
            return stage switch
            {
                1 => 0.55f,
                2 => 1.0f,
                3 => 1.2f,
                _ => 0f
            };
        }

        private IEnumerator PassOutRoutine()
        {
            // Beat 1: Heavy droop while lying on the table
            yield return AnimateEyelids(_currentEyelidClose, 0.80f, 0.45f);
            yield return AnimateEyelids(0.80f, 0.48f, 0.25f);

            // Beat 2: Eyelids slam completely shut + fade to 100% pitch-black blackout
            float elapsed = 0f;
            float closeDur = 0.62f;
            float startClose = _currentEyelidClose;
            float startBlack = _currentBlackoutAlpha;
            while (elapsed < closeDur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / closeDur);
                float smooth = t * t * (3f - 2f * t);
                _currentEyelidClose = Mathf.Lerp(startClose, 1.1f, smooth);
                _currentBlackoutAlpha = Mathf.Lerp(startBlack, 1f, smooth);
                ApplyEyelidClose(_currentEyelidClose);
                if (_blackoutImage != null)
                    _blackoutImage.color = new Color(0f, 0f, 0f, _currentBlackoutAlpha);
                yield return null;
            }

            _currentEyelidClose = 1.1f;
            _currentBlackoutAlpha = 1f;
            ApplyEyelidClose(_currentEyelidClose);
            if (_blackoutImage != null)
                _blackoutImage.color = Color.black;

            _passedOut = true;
            _passOutRoutine = null;
        }

        private IEnumerator WakeUpRoutine(float speedScale)
        {
            float s = 1f / speedScale;

            // Brief beat in complete darkness before waking
            yield return new WaitForSeconds(0.42f * s);

            // Beat 1: Groggy first opening — blackout lifts slightly while eyelids crack open
            yield return AnimateWakeUpSegment(1.1f, 0.56f, 1.0f, 0.38f, 0.60f, 0.48f, 0.92f * s);

            // Beat 2: Heavy reluctant blink shut again
            yield return AnimateWakeUpSegment(0.56f, 0.96f, 0.38f, 0.78f, 0.48f, 0.52f, 0.34f * s);
            yield return new WaitForSeconds(0.14f * s);

            // Beat 3: Eyelids open wide, vision clears
            yield return AnimateWakeUpSegment(0.96f, 0.16f, 0.78f, 0.08f, 0.52f, 0.18f, 0.92f * s);

            // Beat 4: Quick clearing blink -> completely awake
            yield return AnimateWakeUpSegment(0.16f, 0.44f, 0.08f, 0.14f, 0.18f, 0.14f, 0.16f * s);
            yield return AnimateWakeUpSegment(0.44f, 0.0f, 0.14f, 0.0f, 0.14f, 0.0f, 0.44f * s);

            _currentEyelidClose = 0f;
            _currentBlackoutAlpha = 0f;
            ApplyEyelidClose(0f);
            if (_blackoutImage != null)
                _blackoutImage.color = new Color(0f, 0f, 0f, 0f);
            if (_vignetteImage != null)
                _vignetteImage.color = new Color(0.02f, 0.01f, 0.03f, 0f);

            _isWakingUp = false;
            _wakeUpRoutine = null;
        }

        private IEnumerator AnimateWakeUpSegment(
            float fromLid, float toLid,
            float fromBlack, float toBlack,
            float fromVig, float toVig,
            float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
                float smooth = t * t * (3f - 2f * t);

                _currentEyelidClose = Mathf.Lerp(fromLid, toLid, smooth);
                _currentBlackoutAlpha = Mathf.Lerp(fromBlack, toBlack, smooth);
                float vig = Mathf.Lerp(fromVig, toVig, smooth);

                ApplyEyelidClose(_currentEyelidClose);
                if (_blackoutImage != null)
                    _blackoutImage.color = new Color(0f, 0f, 0f, _currentBlackoutAlpha);
                if (_vignetteImage != null)
                    _vignetteImage.color = new Color(0.02f, 0.01f, 0.03f, vig);

                yield return null;
            }

            _currentEyelidClose = toLid;
            _currentBlackoutAlpha = toBlack;
            ApplyEyelidClose(toLid);
            if (_blackoutImage != null)
                _blackoutImage.color = new Color(0f, 0f, 0f, toBlack);
            if (_vignetteImage != null)
                _vignetteImage.color = new Color(0.02f, 0.01f, 0.03f, toVig);
        }

        private IEnumerator AnimateEyelids(float from, float to, float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float smooth = t * t * (3f - 2f * t);
                _currentEyelidClose = Mathf.Lerp(from, to, smooth);
                ApplyEyelidClose(_currentEyelidClose);

                if (_blackoutImage != null)
                {
                    _currentBlackoutAlpha = Mathf.Max(_currentBlackoutAlpha, _currentEyelidClose * 0.45f);
                    _blackoutImage.color = new Color(0f, 0f, 0f, _currentBlackoutAlpha);
                }
                yield return null;
            }
            _currentEyelidClose = to;
            ApplyEyelidClose(to);
        }

        private void ScheduleNextBlink()
        {
            // Stage 2: full blackout-like blink roughly every ~20s
            // Stage 1: gentle heavy blink every ~12-18s
            _blinkTimer = _stage >= 2
                ? Random.Range(17f, 23f)
                : Random.Range(12f, 18f);
        }

        private void StartBlink(float duration, float peakClose)
        {
            _isBlinking = true;
            _blinkElapsed = 0f;
            _blinkDuration = Mathf.Max(0.35f, duration);
            _blinkPeakClose = Mathf.Clamp(peakClose, 0f, 1.1f);
        }

        private void Update()
        {
            if (_isWakingUp)
                return;

            if (_stage <= 0 && _currentIntensity <= 0.001f && !_isPassingOut)
                return;

            float dt = Time.deltaTime;
            float time = Time.time;

            // Smoothly ramp intensity so the effect creeps in gently instead of popping suddenly
            _currentIntensity = Mathf.MoveTowards(_currentIntensity, _targetIntensity, dt * 0.22f);

            // 1. Heavy eyelids & periodic sluggish blinks (when not overridden by PassOutRoutine)
            if (!_isPassingOut && !_passedOut)
            {
                float baseDroop = _currentIntensity * 0.20f;
                baseDroop += Mathf.Sin(time * (_stage >= 2 ? 1.4f : 0.85f)) * (0.025f * _currentIntensity);

                float blinkClose = 0f;
                float blinkBlackout = 0f;
                if (_isBlinking)
                {
                    _blinkElapsed += dt;
                    float p = Mathf.Clamp01(_blinkElapsed / _blinkDuration);
                    float curve;
                    if (_stage >= 2 && _blinkPeakClose >= 1.0f)
                    {
                        // Full blackout-like blink after 2 doses: closes all the way, holds dark briefly, then reopens
                        if (p < 0.30f)
                            curve = Mathf.SmoothStep(0f, 1f, p / 0.30f);
                        else if (p < 0.46f)
                            curve = 1f;
                        else
                            curve = Mathf.SmoothStep(1f, 0f, (p - 0.46f) / 0.54f);

                        blinkBlackout = Mathf.SmoothStep(0.75f, 1.0f, curve);
                    }
                    else
                    {
                        // Asymmetric heavy blink: faster drop, sluggish reluctant open
                        curve = p < 0.38f
                            ? Mathf.SmoothStep(0f, 1f, p / 0.38f)
                            : Mathf.SmoothStep(1f, 0f, (p - 0.38f) / 0.62f);
                    }

                    blinkClose = curve * _blinkPeakClose;

                    if (_blinkElapsed >= _blinkDuration)
                    {
                        _isBlinking = false;
                        ScheduleNextBlink();
                    }
                }
                else if (_stage >= 1)
                {
                    _blinkTimer -= dt;
                    if (_blinkTimer <= 0f)
                    {
                        float dur = _stage >= 2 ? Random.Range(1.05f, 1.50f) : Random.Range(0.70f, 1.10f);
                        float peak = _stage >= 2 ? 1.1f : Random.Range(0.58f, 0.82f);
                        StartBlink(dur, peak);
                    }
                }

                float desiredClose = Mathf.Clamp(Mathf.Max(baseDroop, blinkClose), 0f, 1.1f);
                _currentEyelidClose = Mathf.Lerp(_currentEyelidClose, desiredClose, dt * 8f);
                ApplyEyelidClose(_currentEyelidClose);

                // Brief full-black flash at the peak of a stage-2 full blink
                _currentBlackoutAlpha = Mathf.Lerp(_currentBlackoutAlpha, blinkBlackout, dt * 12f);
                if (_blackoutImage != null)
                    _blackoutImage.color = new Color(0f, 0f, 0f, _currentBlackoutAlpha);
            }

            // 2. Smooth pulsing dark tunnel vignette
            if (_vignetteImage != null)
            {
                float baseVig = _currentIntensity * 0.60f;
                float pulse = Mathf.Sin(time * (_stage >= 2 ? 2.1f : 1.25f)) * (0.06f * _currentIntensity);
                float vigAlpha = Mathf.Clamp01(baseVig + pulse);
                _vignetteImage.color = new Color(0.02f, 0.01f, 0.03f, vigAlpha);
            }
        }

        private void ApplyEyelidClose(float close01)
        {
            float c = Mathf.Clamp(close01, 0f, 1.1f);
            float height = Mathf.Lerp(0f, 640f, c);

            if (_topEyelid != null)
                _topEyelid.rectTransform.sizeDelta = new Vector2(0f, height);
            if (_bottomEyelid != null)
                _bottomEyelid.rectTransform.sizeDelta = new Vector2(0f, height);
        }

        private void BuildOverlayUI()
        {
            GameObject canvasGo = new GameObject("PlayerIntoxicationFX_Canvas");
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Below DutchHUD (10) and DealerDialogueSystem (15) so menus, prompts, and dialogue stay readable!
            _canvas.sortingOrder = 5;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 1. Tunnel Vignette
            _vignetteImage = CreateFullScreenRawImage(canvasGo.transform, "TunnelVignette", _vignetteTexture);

            // 2. Heavy Eyelids (Top & Bottom feathered curtains)
            _topEyelid = CreateEyelid(canvasGo.transform, "TopEyelid", isTop: true);
            _bottomEyelid = CreateEyelid(canvasGo.transform, "BottomEyelid", isTop: false);

            // 3. Full Blackout Curtain (for pass-out & stage-2 full blink)
            _blackoutImage = CreateFullScreenRawImage(canvasGo.transform, "PassOutBlackout", null);
            _blackoutImage.color = new Color(0f, 0f, 0f, 0f);
        }

        private RawImage CreateFullScreenRawImage(Transform parent, string name, Texture2D tex)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            RawImage img = go.GetComponent<RawImage>();
            img.texture = tex;
            img.raycastTarget = false;
            img.color = new Color(0f, 0f, 0f, 0f);
            return img;
        }

        private RawImage CreateEyelid(Transform parent, string name, bool isTop)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();

            if (isTop)
            {
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
            }
            else
            {
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
            }

            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 0f);

            RawImage img = go.GetComponent<RawImage>();
            img.texture = _eyelidGradientTexture;
            img.uvRect = isTop ? new Rect(0f, 0f, 1f, 1f) : new Rect(0f, 1f, 1f, -1f);
            img.raycastTarget = false;
            img.color = new Color(0.01f, 0.01f, 0.015f, 0.99f);
            return img;
        }

        private void BuildTextures()
        {
            // 1. Tunnel vignette texture
            const int vigSize = 128;
            _vignetteTexture = new Texture2D(vigSize, vigSize, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] vigPixels = new Color[vigSize * vigSize];
            for (int y = 0; y < vigSize; y++)
            {
                float ny = (y / (float)(vigSize - 1)) * 2f - 1f;
                for (int x = 0; x < vigSize; x++)
                {
                    float nx = (x / (float)(vigSize - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.SmoothStep(0.38f, 1.25f, r);
                    vigPixels[y * vigSize + x] = new Color(1f, 1f, 1f, a);
                }
            }
            _vignetteTexture.SetPixels(vigPixels);
            _vignetteTexture.Apply();

            // 2. Soft feathered eyelid gradient (opaque at top y=1, feathered down to transparent at y=0)
            const int lidH = 64;
            _eyelidGradientTexture = new Texture2D(4, lidH, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] lidPixels = new Color[4 * lidH];
            for (int y = 0; y < lidH; y++)
            {
                float ny = y / (float)(lidH - 1);
                float a = Mathf.SmoothStep(0f, 0.32f, ny);
                Color c = new Color(1f, 1f, 1f, a);
                for (int x = 0; x < 4; x++)
                    lidPixels[y * 4 + x] = c;
            }
            _eyelidGradientTexture.SetPixels(lidPixels);
            _eyelidGradientTexture.Apply();
        }
    }
}
