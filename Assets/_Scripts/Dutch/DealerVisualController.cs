using System;
using System.Collections.Generic;
using UnityEngine;

namespace DutchGame
{
    public enum DealerPose
    {
        Dealer_Penalty_SnortTable,
        Dealer_Penalty_TakeDrug,
        S0_Idle_Neutral,
        S0_Mocking_Smirk,
        S0_Ominous_LeanIn,
        S0_Annoyed_Glare,
        S1_Idle_Buzzed,
        S1_Mocking_Manic,
        S1_Ominous_Intense,
        S1_Annoyed_Twitch,
        S2_Idle_High,
        S2_Cheat_Unhinged,
        S2_Ominous_Paranoid,
        S2_Laugh_LostIt,
        Dealer_Bored_Impatient,
        Dealer_HoldCard,
        Dealer_Defeated_Overdosed,
        Dealer_Victory_Boss
    }

    /// <summary>
    /// Controls the 2D standing Dealer sprite behind the card table.
    /// Automatically loads all 17 poses from Resources/DealerSprites/,
    /// tracks drug-intoxication stage (based on remaining Dealer lives: 3 -> 2 -> 1 -> 0),
    /// reacts to dialogue triggers & gameplay actions, and adds subtle 2D breathing,
    /// high-stage sway, pose-switch pop, lean-in zoom, and voice-synced talking bounce.
    /// </summary>
    public class DealerVisualController : MonoBehaviour
    {
        [Header("Placement Behind Table")]
        [SerializeField] private Vector3 _standingPosition = new Vector3(0f, 0.76f, 0.80f);
        [SerializeField] private float _baseScale = 0.94f;
        [SerializeField] private float _leanInScaleMultiplier = 1.07f;
        [SerializeField] private float _leanInZOffset = -0.06f;

        [Header("Darkness Eyes")]
        [SerializeField] private Material _eyesMaterial;

        [Header("Atmospheric Lighting Tint")]
        [SerializeField] private Color _ambientTint = new Color(0.84f, 0.80f, 0.76f, 1f);
        [SerializeField] private Color _cheatTint = new Color(1.0f, 0.62f, 0.58f, 1f);

        private SpriteRenderer _renderer;
        private readonly Dictionary<DealerPose, Sprite> _sprites = new Dictionary<DealerPose, Sprite>();
        private readonly List<Sprite> _runtimeCreatedSprites = new List<Sprite>();
        private readonly List<Texture2D> _runtimeCreatedTextures = new List<Texture2D>();
        private readonly List<Material> _runtimeCreatedMaterials = new List<Material>();

        // Darkness-intro glowing red irises & subtle shadow veil
        private DealerDarknessLighting _darknessLighting;
        private MaterialPropertyBlock _eyeProperties;
        private SpriteRenderer _leftIrisRenderer;
        private SpriteRenderer _rightIrisRenderer;
        private SpriteRenderer _darknessVeilRenderer;
        private float _emergeBlend = 1f; // 0 = hidden in darkness (only red irises), 1 = fully emerged
        private bool _isEmerging;
        private float _emergeElapsed;
        private float _emergeDuration = 2.3f;
        private float _darkBlinkTimer = 3.2f;
        private float _darkBlinkElapsed;
        private bool _darkBlinking;

        private static readonly Vector3 LeftIrisLocalPos = new Vector3(-0.0365f, 0.7088f, -0.004f);
        private static readonly Vector3 RightIrisLocalPos = new Vector3(0.0390f, 0.7090f, -0.004f);
        private static readonly Vector3 IrisBaseScale = new Vector3(0.12f, 0.12f, 1f);

        public bool IsHiddenInDarkness => _emergeBlend < 0.99f;
        public bool IsEmerging => _isEmerging;

        private int _dealerLives = 3;
        private bool _matchOverLocked;
        private DealerPose _currentPose = DealerPose.S0_Idle_Neutral;
        private float _returnToIdleTimer;
        private bool _hasFollowUpPose;
        private DealerPose _followUpPose;
        private float _followUpDuration;

        // Procedural 2D animation state
        private float _popAmount;
        private float _talkBounce;
        private float _leanBlend;
        private float _snortTargetX;
        private float _snortCurrentX;
        private Color _currentColor;

        // Collapse-under-table state when Dealer snorts her final (3rd) line
        private bool _isCollapsingUnderTable;
        private float _collapseElapsed;
        private const float CollapseStaggerDuration = 2.15f;
        private const float CollapseFallDuration = 0.34f;

        private const string ResourcesFolder = "DealerSprites";
        private const float PixelsPerUnit = 192f;

        private void Awake()
        {
            _currentColor = _ambientTint;
            EnsureSpriteRenderer();
            BuildDarknessEyesVisuals();
            _darknessLighting = GetComponent<DealerDarknessLighting>();
            if (_darknessLighting == null) _darknessLighting = gameObject.AddComponent<DealerDarknessLighting>();
            LoadAllPoseSprites();

            transform.position = _standingPosition;
            transform.rotation = Quaternion.identity;
            SetPoseImmediate(DealerPose.S0_Idle_Neutral);
            UpdateDarknessOverlays(1f);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _runtimeCreatedSprites.Count; i++)
            {
                if (_runtimeCreatedSprites[i] != null)
                    Destroy(_runtimeCreatedSprites[i]);
            }
            _runtimeCreatedSprites.Clear();

            for (int i = 0; i < _runtimeCreatedTextures.Count; i++)
            {
                if (_runtimeCreatedTextures[i] != null)
                    Destroy(_runtimeCreatedTextures[i]);
            }
            _runtimeCreatedTextures.Clear();

            for (int i = 0; i < _runtimeCreatedMaterials.Count; i++)
            {
                if (_runtimeCreatedMaterials[i] != null)
                    Destroy(_runtimeCreatedMaterials[i]);
            }
            _runtimeCreatedMaterials.Clear();
        }

        private void EnsureSpriteRenderer()
        {
            _renderer = GetComponentInChildren<SpriteRenderer>();
            if (_renderer == null)
            {
                GameObject spriteGo = new GameObject("DealerSprite");
                spriteGo.transform.SetParent(transform, false);
                spriteGo.transform.localPosition = Vector3.zero;
                spriteGo.transform.localRotation = Quaternion.identity;
                _renderer = spriteGo.AddComponent<SpriteRenderer>();
            }

            // Use default unlit sprite shader so the 2D art isn't blown out by the table spotlight
            Shader spriteShader = Shader.Find("Sprites/Default");
            if (spriteShader != null)
            {
                Material mat = new Material(spriteShader) { name = "Dealer2DSpriteMat" };
                _renderer.sharedMaterial = mat;
                _runtimeCreatedMaterials.Add(mat);
            }
            _renderer.sortingOrder = 0;
            _renderer.color = _ambientTint;
        }

        private void BuildDarknessEyesVisuals()
        {
            if (_renderer == null) return;

            Shader spriteShader = Shader.Find("Sprites/Default");
            Material sharedOverlayMat = spriteShader != null ? new Material(spriteShader) { name = "DealerDarkEyesMat" } : null;
            if (sharedOverlayMat != null)
                _runtimeCreatedMaterials.Add(sharedOverlayMat);

            // 1. Soft radial darkness veil behind her head/shoulders so the dark side of the table feels deep & ominous
            Texture2D veilTex = CreateDarknessVeilTexture();
            _runtimeCreatedTextures.Add(veilTex);
            Sprite veilSprite = Sprite.Create(veilTex, new Rect(0f, 0f, veilTex.width, veilTex.height), new Vector2(0.5f, 0.5f), veilTex.width);
            _runtimeCreatedSprites.Add(veilSprite);

            GameObject veilGo = new GameObject("DarknessVeil");
            veilGo.transform.SetParent(_renderer.transform, false);
            veilGo.transform.localPosition = new Vector3(0f, 0.62f, 0.015f);
            veilGo.transform.localScale = new Vector3(1.55f, 1.35f, 1f);
            _darknessVeilRenderer = veilGo.AddComponent<SpriteRenderer>();
            _darknessVeilRenderer.sprite = veilSprite;
            if (sharedOverlayMat != null) _darknessVeilRenderer.sharedMaterial = sharedOverlayMat;
            _darknessVeilRenderer.sortingOrder = -1;
            _darknessVeilRenderer.color = new Color(0.01f, 0.008f, 0.012f, 0f);
            veilGo.SetActive(false);

            // 2. Piercing glowing red irises aligned to S0_Idle_Neutral's exact eye positions
            Texture2D irisTex = CreateRedIrisTexture();
            _runtimeCreatedTextures.Add(irisTex);
            Sprite irisSprite = Sprite.Create(irisTex, new Rect(0f, 0f, irisTex.width, irisTex.height), new Vector2(0.5f, 0.5f), irisTex.width);
            _runtimeCreatedSprites.Add(irisSprite);

            Shader eyeShader = Shader.Find("Dutch/Dealer Eyes") ?? spriteShader;
            Material eyeMaterial = _eyesMaterial;
            if (eyeMaterial == null && eyeShader != null)
            {
                eyeMaterial = new Material(eyeShader) { name = "DealerGlowingEyesMat" };
                _runtimeCreatedMaterials.Add(eyeMaterial);
            }
            _leftIrisRenderer = CreateIrisChild("RedIrisLeft", LeftIrisLocalPos, flipX: false, irisSprite, eyeMaterial);
            _rightIrisRenderer = CreateIrisChild("RedIrisRight", RightIrisLocalPos, flipX: true, irisSprite, eyeMaterial);
        }

        private SpriteRenderer CreateIrisChild(string goName, Vector3 localPos, bool flipX, Sprite irisSprite, Material mat)
        {
            GameObject go = new GameObject(goName);
            go.transform.SetParent(_renderer.transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = IrisBaseScale;

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = irisSprite;
            sr.flipX = flipX;
            if (mat != null) sr.sharedMaterial = mat;
            sr.sortingOrder = 3;
            sr.color = new Color(1f, 1f, 1f, 0f);
            go.SetActive(false);
            return sr;
        }

        /// <summary>
        /// Immediately hides the Dealer in darkness behind the table so only her glowing red irises are visible.
        /// </summary>
        public void SetHiddenInDarknessImmediate()
        {
            _darknessLighting?.BeginDarkness();
            _emergeBlend = 0f;
            _isEmerging = false;
            _emergeElapsed = 0f;
            _darkBlinking = false;
            _darkBlinkTimer = UnityEngine.Random.Range(2.4f, 4.2f);
            SetPoseImmediate(DealerPose.S0_Idle_Neutral);
            UpdateDarknessOverlays(0f);
            if (_renderer != null)
                _renderer.color = new Color(0.01f, 0.01f, 0.015f, 0f);
        }

        /// <summary>
        /// Smoothly brings the Dealer forward out of the darkness into the overhead table light,
        /// seamlessly dissolving the glowing red iris overlay into her real eyes.
        /// </summary>
        public void PlayEmergeFromDarkness(float duration = 2.3f)
        {
            _isEmerging = true;
            _emergeElapsed = 0f;
            _emergeDuration = Mathf.Max(0.6f, duration);
            _darkBlinking = false;
        }

        /// <summary>
        /// Immediately restores full Dealer visibility with darkness overlays turned off.
        /// </summary>
        public void SetFullyVisibleImmediate()
        {
            _darknessLighting?.RestoreRoom();
            _emergeBlend = 1f;
            _isEmerging = false;
            _emergeElapsed = 0f;
            _darkBlinking = false;
            UpdateDarknessOverlays(1f);
            if (_renderer != null)
            {
                _currentColor = _ambientTint;
                _renderer.color = _currentColor;
            }
        }

        private void UpdateDarknessOverlays(float emergeBlend)
        {
            bool showEyes = emergeBlend < 0.98f;

            // Keep eyes bright in shadow and during silhouette reveal, then dissolve smoothly into real sprite eyes
            float irisAlpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 0.96f, emergeBlend));
            float voiceBoost = 1f + _talkBounce * 0.24f;
            float idlePulse = 0.92f + 0.08f * Mathf.Sin(Time.time * 2.4f);
            Color irisCol = new Color(
                3.5f * voiceBoost * idlePulse,
                0.14f,
                0.035f,
                irisAlpha
            );

            // Subtle realistic eye blink while staring from the dark
            float blinkScaleY = 1f;
            if (showEyes && !_isEmerging)
            {
                if (_darkBlinking)
                {
                    _darkBlinkElapsed += Time.deltaTime;
                    float bp = Mathf.Clamp01(_darkBlinkElapsed / 0.16f);
                    blinkScaleY = bp < 0.5f
                        ? Mathf.Lerp(1f, 0.07f, bp / 0.5f)
                        : Mathf.Lerp(0.07f, 1f, (bp - 0.5f) / 0.5f);
                    if (_darkBlinkElapsed >= 0.16f)
                    {
                        _darkBlinking = false;
                        _darkBlinkTimer = UnityEngine.Random.Range(3.0f, 5.2f);
                    }
                }
                else
                {
                    _darkBlinkTimer -= Time.deltaTime;
                    if (_darkBlinkTimer <= 0f)
                    {
                        _darkBlinking = true;
                        _darkBlinkElapsed = 0f;
                    }
                }
            }

            Vector3 eyeScale = new Vector3(IrisBaseScale.x, IrisBaseScale.y * blinkScaleY, 1f);

            if (_leftIrisRenderer != null)
            {
                _leftIrisRenderer.gameObject.SetActive(showEyes);
                if (showEyes)
                {
                    ApplyEyeColor(_leftIrisRenderer, irisCol);
                    _leftIrisRenderer.transform.localScale = eyeScale;
                }
            }
            if (_rightIrisRenderer != null)
            {
                _rightIrisRenderer.gameObject.SetActive(showEyes);
                if (showEyes)
                {
                    ApplyEyeColor(_rightIrisRenderer, irisCol);
                    _rightIrisRenderer.transform.localScale = eyeScale;
                }
            }

            if (_darknessVeilRenderer != null)
            {
                float veilAlpha = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.90f, emergeBlend))) * 0.86f;
                bool showVeil = veilAlpha > 0.005f;
                _darknessVeilRenderer.gameObject.SetActive(showVeil);
                if (showVeil)
                    _darknessVeilRenderer.color = new Color(0.01f, 0.008f, 0.012f, veilAlpha);
            }
        }

        private void ApplyEyeColor(SpriteRenderer renderer, Color color)
        {
            renderer.color = color;
            if (_eyeProperties == null) _eyeProperties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(_eyeProperties);
            _eyeProperties.SetColor("_EyeColor", color);
            renderer.SetPropertyBlock(_eyeProperties);
        }

        private Texture2D CreateRedIrisTexture()
        {
            const int w = 128;
            const int h = 64;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "DealerRedIrisProcedural",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float ny = (y / (float)(h - 1)) * 2f - 1f; // -1..1
                for (int x = 0; x < w; x++)
                {
                    float nx = (x / (float)(w - 1)) * 2f - 1f; // -1..1

                    // Slightly angled fierce almond eye opening (outer-left corner tilted gently up)
                    float tiltY = ny - nx * 0.14f;
                    float upperLid = 0.42f * (1f - nx * nx * 0.88f) + 0.06f;
                    float lowerLid = -0.34f * (1f - nx * nx * 0.95f) - 0.04f;

                    float insideUpper = 1f - Mathf.SmoothStep(upperLid - 0.08f, upperLid + 0.08f, tiltY);
                    float insideLower = Mathf.SmoothStep(lowerLid - 0.08f, lowerLid + 0.08f, tiltY);
                    float insideHoriz = 1f - Mathf.SmoothStep(0.62f, 0.92f, Mathf.Abs(nx));
                    float eyeMask = insideUpper * insideLower * insideHoriz;

                    // Circular iris & pupil centered in the eye (compensate 2:1 texture aspect)
                    float ix = (nx - 0.02f) * 1.95f;
                    float iy = tiltY - 0.02f;
                    float dist = Mathf.Sqrt(ix * ix + iy * iy);

                    // Outer dark-crimson aura softly bleeding beyond the eye edges
                    float softHalo = Mathf.Exp(-dist * dist * 2.8f) * 0.48f;

                    // Crisp glowing crimson iris ring
                    float irisDisc = 1f - Mathf.SmoothStep(0.36f, 0.48f, dist);
                    float pupil = 1f - Mathf.SmoothStep(0.13f, 0.19f, dist);

                    // Radial iris sheen (brighter lower crescent & mid-ring)
                    float lowerCrescent = Mathf.Clamp01((-iy + 0.22f) * 1.4f) * 0.35f;
                    float ringBoost = Mathf.Exp(-Mathf.Pow((dist - 0.28f) / 0.11f, 2f)) * 0.55f;

                    // Tiny pinpoint specular glint upper-left of pupil
                    float gx = ix + 0.14f;
                    float gy = iy - 0.13f;
                    float glint = Mathf.Exp(-(gx * gx + gy * gy) * 110f) * 0.9f;

                    float redCore = Mathf.Clamp01((0.78f + ringBoost + lowerCrescent) * irisDisc * (1f - pupil * 0.92f));
                    float greenCore = Mathf.Clamp01((0.06f + lowerCrescent * 0.25f) * irisDisc * (1f - pupil) + glint * 0.72f);
                    float blueCore = Mathf.Clamp01((0.08f + lowerCrescent * 0.20f) * irisDisc * (1f - pupil) + glint * 0.75f);

                    float r = Mathf.Clamp01(redCore + glint + softHalo * 0.95f);
                    float g = Mathf.Clamp01(greenCore + softHalo * 0.06f);
                    float b = Mathf.Clamp01(blueCore + softHalo * 0.08f);

                    float coreAlpha = Mathf.Clamp01(irisDisc * eyeMask * 0.98f);
                    float haloAlpha = softHalo * Mathf.Lerp(0.35f, 1.0f, eyeMask);
                    float alpha = Mathf.Clamp01(Mathf.Max(coreAlpha, haloAlpha));

                    pixels[y * w + x] = new Color(r, g, b, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private Texture2D CreateDarknessVeilTexture()
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "DealerDarknessVeil",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = 1f - Mathf.SmoothStep(0.28f, 1.0f, r);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private void LoadAllPoseSprites()
        {
            _sprites.Clear();
            foreach (DealerPose pose in Enum.GetValues(typeof(DealerPose)))
            {
                string path = $"{ResourcesFolder}/{pose}";
                Sprite spr = Resources.Load<Sprite>(path);
                if (spr == null)
                {
                    Texture2D tex = Resources.Load<Texture2D>(path);
                    if (tex != null)
                    {
                        tex.filterMode = FilterMode.Bilinear;
                        tex.wrapMode = TextureWrapMode.Clamp;
                        spr = Sprite.Create(
                            tex,
                            new Rect(0f, 0f, tex.width, tex.height),
                            new Vector2(0.5f, 0f), // bottom-center pivot so hips stay anchored to the table!
                            tex.height
                        );
                        spr.name = pose.ToString();
                        _runtimeCreatedSprites.Add(spr);
                    }
                }

                if (spr != null)
                    _sprites[pose] = spr;
                else
                    Debug.LogWarning($"[DealerVisualController] Missing sprite at Resources/{path}");
            }
        }

        /// <summary>
        /// Updates Dealer's current lives (3 = sober, 2 = buzzed, 1 = high/cheat, 0 = overdosed).
        /// </summary>
        public void SetLives(int lives, bool snapToIdle = false)
        {
            _dealerLives = Mathf.Clamp(lives, 0, 3);
            if (_dealerLives > 0)
            {
                _matchOverLocked = false;
                _isCollapsingUnderTable = false;
                _collapseElapsed = 0f;
            }

            if (snapToIdle)
                ShowIdleForStage();
        }

        public int GetIntoxicationStage()
        {
            if (_dealerLives >= 3) return 0;
            if (_dealerLives == 2) return 1;
            return 2;
        }

        public void ShowIdleForStage()
        {
            if (_dealerLives <= 0)
            {
                ShowPose(DealerPose.Dealer_Defeated_Overdosed);
                return;
            }

            DealerPose idle = GetIntoxicationStage() switch
            {
                0 => DealerPose.S0_Idle_Neutral,
                1 => DealerPose.S1_Idle_Buzzed,
                _ => DealerPose.S2_Idle_High
            };
            ShowPose(idle);
        }

        public void ShowMockingForStage(float holdSeconds = 0f)
        {
            DealerPose pose = GetIntoxicationStage() switch
            {
                0 => DealerPose.S0_Mocking_Smirk,
                1 => DealerPose.S1_Mocking_Manic,
                _ => DealerPose.S2_Laugh_LostIt
            };
            ShowPose(pose, holdSeconds);
        }

        public void ShowOminousForStage(float holdSeconds = 0f)
        {
            DealerPose pose = GetIntoxicationStage() switch
            {
                0 => DealerPose.S0_Ominous_LeanIn,
                1 => DealerPose.S1_Ominous_Intense,
                _ => DealerPose.S2_Ominous_Paranoid
            };
            ShowPose(pose, holdSeconds);
        }

        public void ShowAnnoyedForStage(float holdSeconds = 0f)
        {
            DealerPose pose = GetIntoxicationStage() switch
            {
                0 => DealerPose.S0_Annoyed_Glare,
                1 => DealerPose.S1_Annoyed_Twitch,
                _ => DealerPose.S2_Ominous_Paranoid
            };
            ShowPose(pose, holdSeconds);
        }

        /// <summary>
        /// Plays the 2-beat drug-taking penalty sequence when Dealer loses a round:
        /// 1) Leans down onto the table over the exact powder line (targetLineX) to snort it
        /// 2) Pulls back covering her nose as it hits (Dealer_Penalty_TakeDrug)
        /// 3) Settles into her new higher intoxication stage (or Overdosed if 0 lives).
        /// </summary>
        public void PlayTakeDrugPenalty(float snortDuration = 1.85f, float recoverDuration = 1.6f, float targetLineX = 0f)
        {
            _snortTargetX = targetLineX;
            _hasFollowUpPose = true;
            _followUpPose = DealerPose.Dealer_Penalty_TakeDrug;
            _followUpDuration = recoverDuration;
            ShowPose(DealerPose.Dealer_Penalty_SnortTable, snortDuration, keepFollowUp: true);
        }

        public void ShowHoldingCard(float holdSeconds = 1.4f)
        {
            if (_matchOverLocked) return;
            ShowPose(DealerPose.Dealer_HoldCard, holdSeconds);
        }

        public void ShowMatchOutcome(bool dealerWon)
        {
            _matchOverLocked = true;
            if (!dealerWon && _isCollapsingUnderTable)
                return;
            ShowPose(dealerWon ? DealerPose.Dealer_Victory_Boss : DealerPose.Dealer_Defeated_Overdosed);
        }

        /// <summary>
        /// Plays the dramatic collapse-under-the-table animation after Dealer snorts her final (3rd) line.
        /// She staggers briefly in overdosed shock, then slides/tumbles sideways beneath the tabletop.
        /// </summary>
        public void PlayCollapseUnderTable()
        {
            _matchOverLocked = true;
            _hasFollowUpPose = false;
            _returnToIdleTimer = 0f;
            _isCollapsingUnderTable = true;
            _collapseElapsed = 0f;
            ShowPose(DealerPose.Dealer_Defeated_Overdosed);
        }

        public void ReturnToIdleIfNotMatchOver()
        {
            if (_matchOverLocked || _emergeBlend < 0.75f) return;
            // Don't cut short the drug-taking penalty sequence while it's playing
            if ((_currentPose == DealerPose.Dealer_Penalty_SnortTable || _currentPose == DealerPose.Dealer_Penalty_TakeDrug) && _returnToIdleTimer > 0f)
                return;
            ShowIdleForStage();
        }

        public void NotifyVoiceTick()
        {
            _talkBounce = 1f;
        }

        public void ShowPose(DealerPose pose, float returnToIdleAfter = 0f, bool keepFollowUp = false)
        {
            if (!keepFollowUp)
                _hasFollowUpPose = false;
            _returnToIdleTimer = returnToIdleAfter;
            if (_currentPose == pose && _renderer != null && _renderer.sprite != null)
                return;

            SetPoseImmediate(pose);
            _popAmount = 1f;
        }

        private void SetPoseImmediate(DealerPose pose)
        {
            _currentPose = pose;
            if (_renderer != null && _sprites.TryGetValue(pose, out Sprite spr))
                _renderer.sprite = spr;
        }

        /// <summary>
        /// Automatically picks the best Dealer pose for any dialogue trigger & tone.
        /// </summary>
        public void OnDialogueStarted(DealerDialogueTrigger? trigger, DialogueTone tone, int priority)
        {
            // While hidden in darkness, stay on Neutral pose so glowing red irises remain locked to exact eye positions
            if (_emergeBlend < 0.75f)
                return;

            if (trigger.HasValue)
            {
                switch (trigger.Value)
                {
                    // Intro Sequence (after emerging)
                    case DealerDialogueTrigger.IntroWakeUpDarkFirst:
                    case DealerDialogueTrigger.IntroWakeUpDarkReturning:
                    case DealerDialogueTrigger.IntroBeforeEmerge:
                        return;
                    case DealerDialogueTrigger.IntroEmergeTutorial:
                        ShowPose(DealerPose.S0_Idle_Neutral);
                        return;
                    case DealerDialogueTrigger.IntroEmergeSkipTutorial:
                        ShowPose(DealerPose.S0_Mocking_Smirk);
                        return;
                    case DealerDialogueTrigger.IntroPouringBaggies:
                    case DealerDialogueTrigger.IntroGameBegins:
                        ShowOminousForStage();
                        return;

                    // Match End
                    case DealerDialogueTrigger.MatchOverDealerWin:
                        ShowMatchOutcome(dealerWon: true);
                        return;
                    case DealerDialogueTrigger.MatchOverPlayerWin:
                    case DealerDialogueTrigger.MatchOverPlayerWinAfterCheat:
                        ShowMatchOutcome(dealerWon: false);
                        return;

                    // Dealer lost round -> glare/annoyed while speaking; actual snort animation is triggered by DutchGameManager AFTER dialogue finishes!
                    case DealerDialogueTrigger.DealerTakesDrugPenalty:
                    case DealerDialogueTrigger.RoundOverPlayerWin:
                    case DealerDialogueTrigger.RoundOverDealerFailedDutch:
                    case DealerDialogueTrigger.RoundOverZeroPointsPlayer:
                        if (_currentPose != DealerPose.Dealer_Penalty_SnortTable && _currentPose != DealerPose.Dealer_Penalty_TakeDrug)
                            ShowAnnoyedForStage();
                        return;

                    // Player lost round -> Dealer watches menacingly as Player takes the drug!
                    case DealerDialogueTrigger.PlayerTakesDrugPenalty:
                        ShowOminousForStage();
                        return;

                    // Cheat Mode & Cheats
                    case DealerDialogueTrigger.RoundStartDealerCheatMode:
                    case DealerDialogueTrigger.DealerCheatBrazenSwap:
                    case DealerDialogueTrigger.DealerCheatSleeveDig:
                    case DealerDialogueTrigger.DealerCheatIllegalDumpScramble:
                    case DealerDialogueTrigger.RulesSheetReadAfterCheat:
                        ShowPose(DealerPose.S2_Cheat_Unhinged);
                        return;

                    // Bored / Impatient
                    case DealerDialogueTrigger.PlayerIdleTurn:
                    case DealerDialogueTrigger.InitialPeekSlow:
                    case DealerDialogueTrigger.RulesSheetReadAgain:
                        ShowPose(DealerPose.Dealer_Bored_Impatient);
                        return;

                    // Holding / Inspecting Card
                    case DealerDialogueTrigger.DealerAbilityQueenOwn:
                    case DealerDialogueTrigger.DealerTakeFromDiscard:
                    case DealerDialogueTrigger.InitialPeekFirstCard:
                        ShowPose(DealerPose.Dealer_HoldCard);
                        return;

                    // Annoyed / Warning
                    case DealerDialogueTrigger.TouchDealerCardsForbidden:
                    case DealerDialogueTrigger.PlayerAbilityJackStoleGood:
                    case DealerDialogueTrigger.LockedBellClicked:
                        ShowAnnoyedForStage();
                        return;

                    // Mocking / Gloating
                    case DealerDialogueTrigger.PlayerMatchFail:
                    case DealerDialogueTrigger.PlayerMatchFailHandLimit:
                    case DealerDialogueTrigger.PlayerSwapDiscardGoodCard:
                    case DealerDialogueTrigger.PlayerAbilityJackBadTrade:
                    case DealerDialogueTrigger.PlayerAbilityQueenPeekOwn:
                    case DealerDialogueTrigger.DealerAbilityJackStealKnown:
                    case DealerDialogueTrigger.DealerMatchChain:
                    case DealerDialogueTrigger.RoundOverDealerWin:
                    case DealerDialogueTrigger.RoundOverPlayerFailedDutch:
                    case DealerDialogueTrigger.RoundOverPlayerFailedDutchTie:
                    case DealerDialogueTrigger.RoundOverZeroPointsDealer:
                    case DealerDialogueTrigger.RoundOverPlayerDisaster:
                    case DealerDialogueTrigger.MatchRematchAfterDealerWin:
                        ShowMockingForStage();
                        return;

                    // Ominous / Intense
                    case DealerDialogueTrigger.MatchStartFirst:
                    case DealerDialogueTrigger.MatchRematchAfterPlayerWin:
                    case DealerDialogueTrigger.RoundStartPlayerLastLife:
                    case DealerDialogueTrigger.RoundStartSuddenDeath:
                    case DealerDialogueTrigger.PlayerCallDutch:
                    case DealerDialogueTrigger.PlayerCallDutchEarly:
                    case DealerDialogueTrigger.DealerCallDutch:
                    case DealerDialogueTrigger.DealerLowCardCount:
                    case DealerDialogueTrigger.PlayerMatchDownToLowCards:
                    case DealerDialogueTrigger.PlayerTakeLowFromDiscard:
                    case DealerDialogueTrigger.PlayerDiscardDrawnLow:
                    case DealerDialogueTrigger.PlayerAbilityQueenPeekDealer:
                    case DealerDialogueTrigger.DealerAbilityQueenPlayer:
                    case DealerDialogueTrigger.RoundOverCloseCall:
                    case DealerDialogueTrigger.TutorialCallDutch:
                    case DealerDialogueTrigger.TutorialDutchCalled:
                        ShowOminousForStage();
                        return;

                    // Tutorial helpful poses
                    case DealerDialogueTrigger.TutorialStartPeek:
                    case DealerDialogueTrigger.TutorialPeekConfirm:
                    case DealerDialogueTrigger.TutorialDealerTurn:
                        ShowPose(DealerPose.Dealer_HoldCard);
                        return;
                    case DealerDialogueTrigger.TutorialFinishWin:
                    case DealerDialogueTrigger.TutorialFinishLose:
                        ShowPose(DealerPose.S0_Mocking_Smirk);
                        return;
                }
            }

            // Fallback based on dialogue tone
            switch (tone)
            {
                case DialogueTone.Cheat:
                    ShowPose(DealerPose.S2_Cheat_Unhinged);
                    break;
                case DialogueTone.Mocking:
                    ShowMockingForStage();
                    break;
                case DialogueTone.Ominous:
                    ShowOminousForStage();
                    break;
                default:
                    ShowIdleForStage();
                    break;
            }
        }

        private bool IsLeanInPose(DealerPose pose)
        {
            return pose == DealerPose.S0_Ominous_LeanIn ||
                   pose == DealerPose.S1_Ominous_Intense ||
                   pose == DealerPose.S2_Cheat_Unhinged ||
                   pose == DealerPose.S2_Ominous_Paranoid;
        }

        private void Update()
        {
            if (_returnToIdleTimer > 0f)
            {
                _returnToIdleTimer -= Time.deltaTime;
                if (_returnToIdleTimer <= 0f)
                {
                    if (_hasFollowUpPose)
                    {
                        _hasFollowUpPose = false;
                        ShowPose(_followUpPose, _followUpDuration);
                    }
                    else if (!_matchOverLocked)
                    {
                        ShowIdleForStage();
                    }
                }
            }

            // Decay pose-switch pop and voice talking bounce
            _popAmount = Mathf.Lerp(_popAmount, 0f, Time.deltaTime * 12f);
            _talkBounce = Mathf.Lerp(_talkBounce, 0f, Time.deltaTime * 16f);

            float targetLean = IsLeanInPose(_currentPose) ? 1f : 0f;
            _leanBlend = Mathf.Lerp(_leanBlend, targetLean, Time.deltaTime * 6f);

            int stage = GetIntoxicationStage();

            // Subtle 2D breathing & drug-intoxication sway
            float breathFreq = stage == 0 ? 1.55f : (stage == 1 ? 2.15f : 2.85f);
            float breathWave = Mathf.Sin(Time.time * breathFreq);
            float breathScaleY = 1f + breathWave * (stage == 2 ? 0.011f : 0.007f);

            float swayX = stage == 0
                ? 0f
                : Mathf.Sin(Time.time * (stage == 1 ? 1.1f : 1.75f)) * (stage == 1 ? 0.006f : 0.014f);
            float swayRotZ = stage == 0
                ? 0f
                : Mathf.Sin(Time.time * (stage == 1 ? 0.9f : 1.5f)) * (stage == 1 ? 0.6f : 1.5f);

            // Pose-switch squash & stretch + voice syllable micro-hop
            float popScaleX = 1f - _popAmount * 0.03f;
            float popScaleY = 1f + _popAmount * 0.035f;
            float talkY = _talkBounce * 0.008f;

            // Advance emergence from darkness animation
            if (_isEmerging)
            {
                _emergeElapsed += Time.deltaTime;
                float rawT = Mathf.Clamp01(_emergeElapsed / _emergeDuration);
                _emergeBlend = rawT * rawT * (3f - 2f * rawT);
                if (rawT >= 1f)
                {
                    _emergeBlend = 1f;
                    _isEmerging = false;
                }
            }
            UpdateDarknessOverlays(_emergeBlend);
            _darknessLighting?.SetReveal(_emergeBlend);

            float emergeRemain = 1f - _emergeBlend;
            float hiddenZ = emergeRemain * 0.30f;
            float hiddenY = -emergeRemain * 0.03f;
            float hiddenScale = Mathf.Lerp(0.93f, 1f, _emergeBlend);

            float scaleFactor = _baseScale * hiddenScale * Mathf.Lerp(1f, _leanInScaleMultiplier, _leanBlend);
            transform.localScale = new Vector3(
                scaleFactor * popScaleX,
                scaleFactor * breathScaleY * popScaleY,
                scaleFactor
            );

            bool isSnorting = _currentPose == DealerPose.Dealer_Penalty_SnortTable;
            float desiredSnortX = isSnorting ? _snortTargetX : 0f;
            _snortCurrentX = Mathf.Lerp(_snortCurrentX, desiredSnortX, Time.deltaTime * 7.5f);

            float extraZ = isSnorting ? -0.22f : 0f;
            float extraY = isSnorting ? 0.015f : 0f;

            // Dramatic stagger & collapse under the table on final line overdose
            float collapseX = 0f;
            float collapseY = 0f;
            float collapseZ = 0f;
            float collapseRotZ = 0f;
            if (_isCollapsingUnderTable)
            {
                _collapseElapsed += Time.deltaTime;
                if (_collapseElapsed < CollapseStaggerDuration)
                {
                    float st = _collapseElapsed / CollapseStaggerDuration;
                    // Slow, heavy dizzy swaying/wobbling before suddenly dropping
                    float amp = Mathf.Lerp(0.03f, 0.08f, st);
                    collapseX = Mathf.Sin(st * Mathf.PI * 3f) * amp;
                    collapseRotZ = Mathf.Sin(st * Mathf.PI * 3f) * Mathf.Lerp(6f, 16f, st);
                    collapseY = -0.05f * st * st;
                }
                else
                {
                    float ft = Mathf.Clamp01((_collapseElapsed - CollapseStaggerDuration) / CollapseFallDuration);
                    // Sudden, abrupt drop off the chair under the table
                    float gravity = ft * ft;
                    collapseX = Mathf.Lerp(0f, 0.22f, ft);
                    collapseY = Mathf.Lerp(-0.05f, -1.25f, gravity);
                    collapseZ = Mathf.Lerp(0f, 0.10f, ft);
                    collapseRotZ = Mathf.Lerp(0f, -54f, Mathf.Pow(ft, 0.75f));
                }
            }

            transform.position = _standingPosition + new Vector3(
                swayX + _snortCurrentX + collapseX,
                talkY + extraY + collapseY + hiddenY,
                _leanInZOffset * _leanBlend + extraZ + collapseZ + hiddenZ
            );

            transform.rotation = Quaternion.Euler(0f, 0f, swayRotZ + collapseRotZ);

            // Smooth color tint (hidden -> dark silhouette -> warm moody ambient -> crimson pulse during cheat)
            if (_renderer != null)
            {
                Color baseTarget = _currentPose == DealerPose.S2_Cheat_Unhinged ? _cheatTint : _ambientTint;
                if (_emergeBlend < 0.999f)
                {
                    float bodyAlpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.48f, _emergeBlend));
                    float lightReveal = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 1.0f, _emergeBlend));
                    Color silhouette = new Color(0.03f, 0.025f, 0.035f, bodyAlpha);
                    Color litTarget = new Color(
                        Mathf.Lerp(silhouette.r, baseTarget.r, lightReveal),
                        Mathf.Lerp(silhouette.g, baseTarget.g, lightReveal),
                        Mathf.Lerp(silhouette.b, baseTarget.b, lightReveal),
                        bodyAlpha
                    );
                    _currentColor = litTarget;
                }
                else
                {
                    _currentColor = Color.Lerp(_currentColor, baseTarget, Time.deltaTime * 6f);
                }
                _renderer.color = _currentColor;
            }
        }
    }
}
