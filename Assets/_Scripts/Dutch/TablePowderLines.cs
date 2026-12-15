using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DutchGame
{
    /// <summary>
    /// Spawns and animates 3 diegetic lines of white powder on each side of the card table
    /// (3 for the Player, 3 for the Dealer — matching their 3 lives).
    /// When a side loses a round, that specific line is progressively snorted away along its length.
    /// </summary>
    public class TablePowderLines : MonoBehaviour
    {
        [Header("Table Placement")]
        [SerializeField] private float _tableTopY = 0.7832f;
        [SerializeField] private float _dealerZ = 0.485f;
        [SerializeField] private float _playerZ = -0.485f;
        [SerializeField] private float _lineSpacingX = 0.125f;
        [SerializeField] private float _lineLength = 0.088f;
        [SerializeField] private float _lineWidth = 0.017f;

        private const int LinesPerSide = 3;

        private Texture2D _powderTexture;
        private Texture2D _glowTexture;
        private Texture2D _baggieFilmTexture;
        private Texture2D _baggiePowderTexture;
        private Texture2D _pourStreamTexture;
        private Material _baseMaterial;
        private Material _glowBaseMaterial;
        private Shader _spriteShader;

        private readonly PowderLine[] _dealerLines = new PowderLine[LinesPerSide];
        private readonly PowderLine[] _playerLines = new PowderLine[LinesPerSide];
        private readonly List<BaggieVisual> _activeBaggies = new List<BaggieVisual>();

        private bool _playerSelectionActive;
        private int _hoveredPlayerLineIndex = -1;

        private class BaggieVisual
        {
            public GameObject Root;
            public Transform TiltPivot;
            public MeshRenderer FilmRenderer;
            public Material FilmMat;
            public Transform PowderTransform;
            public MeshRenderer PowderRenderer;
            public Material PowderMat;
            public GameObject StreamObject;
            public Transform StreamTransform;
            public Material StreamMat;
            public float BasePowderHeight;
            public float BasePowderBottomY;
        }

        private static readonly Color NormalPowderColor = new Color(0.97f, 0.96f, 0.94f, 0.96f);
        private static readonly Color SelectablePowderTint = new Color(1.0f, 0.98f, 0.88f, 1.0f);
        private static readonly Color HoveredPowderTint = new Color(1.0f, 0.95f, 0.65f, 1.0f);
        private static readonly Color SelectableGlowColor = new Color(1.0f, 0.78f, 0.25f, 1.0f);
        private static readonly Color HoveredGlowColor = new Color(1.0f, 0.92f, 0.45f, 1.0f);

        public bool IsPlayerSelectionActive => _playerSelectionActive;

        private class PowderLine
        {
            public GameObject Root;
            public Transform MeshTransform;
            public MeshRenderer Renderer;
            public Material InstanceMat;
            public GameObject GlowObject;
            public Transform GlowTransform;
            public Material GlowMat;
            public BoxCollider Collider;
            public Vector3 BasePos;
            public float BaseLength;
            public float BaseWidth;
            public bool Consumed;
            public Coroutine ConsumeRoutine;
        }

        private void Awake()
        {
            _powderTexture = CreatePowderTexture();
            _glowTexture = CreateGlowTexture();
            _baggieFilmTexture = CreateBaggieFilmTexture();
            _baggiePowderTexture = CreateBaggiePowderFillTexture();
            _pourStreamTexture = CreatePourStreamTexture();

            _spriteShader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            _baseMaterial = new Material(_spriteShader)
            {
                name = "PowderLineMat",
                mainTexture = _powderTexture
            };
            _glowBaseMaterial = new Material(_spriteShader)
            {
                name = "PowderGlowMat",
                mainTexture = _glowTexture
            };

            BuildSideLines(_dealerLines, isDealer: true);
            BuildSideLines(_playerLines, isDealer: false);
        }

        private void OnDestroy()
        {
            CleanupActiveBaggies();
            DestroySideMaterials(_dealerLines);
            DestroySideMaterials(_playerLines);
            if (_baseMaterial != null) Destroy(_baseMaterial);
            if (_glowBaseMaterial != null) Destroy(_glowBaseMaterial);
            if (_powderTexture != null) Destroy(_powderTexture);
            if (_glowTexture != null) Destroy(_glowTexture);
            if (_baggieFilmTexture != null) Destroy(_baggieFilmTexture);
            if (_baggiePowderTexture != null) Destroy(_baggiePowderTexture);
            if (_pourStreamTexture != null) Destroy(_pourStreamTexture);
        }

        private void DestroySideMaterials(PowderLine[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i]?.InstanceMat != null)
                    Destroy(lines[i].InstanceMat);
                if (lines[i]?.GlowMat != null)
                    Destroy(lines[i].GlowMat);
            }
        }

        private void BuildSideLines(PowderLine[] target, bool isDealer)
        {
            float z = isDealer ? _dealerZ : _playerZ;
            string prefix = isDealer ? "DealerPowder" : "PlayerPowder";

            for (int i = 0; i < LinesPerSide; i++)
            {
                float x = (i - 1) * _lineSpacingX;
                // Slight natural hand-chopped angle variation
                float yaw = (i - 1) * 4.5f + (isDealer ? 2.5f : -2.5f);

                GameObject root = new GameObject($"{prefix}_{i + 1}");
                root.transform.SetParent(transform, false);
                root.transform.position = new Vector3(x, _tableTopY, z);
                root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

                // Generous collider for clicking (disabled unless player drug selection is active)
                BoxCollider col = root.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, 0.012f, 0f);
                col.size = new Vector3(_lineLength * 1.45f, 0.032f, _lineWidth * 3.8f);
                col.enabled = false;

                PowderLineTarget lineTarget = root.AddComponent<PowderLineTarget>();
                lineTarget.Initialize(this, i, isDealer);

                // Soft glow halo slightly beneath the powder strip (shown when selectable/hovered)
                GameObject glowQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                glowQuad.name = "Glow";
                glowQuad.transform.SetParent(root.transform, false);
                Destroy(glowQuad.GetComponent<Collider>());
                glowQuad.transform.localPosition = new Vector3(0f, -0.0004f, 0f);
                glowQuad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                glowQuad.transform.localScale = new Vector3(_lineLength * 1.65f, _lineWidth * 3.4f, 1f);

                MeshRenderer glowMr = glowQuad.GetComponent<MeshRenderer>();
                Material glowMat = new Material(_glowBaseMaterial);
                glowMat.color = new Color(SelectableGlowColor.r, SelectableGlowColor.g, SelectableGlowColor.b, 0f);
                glowMr.sharedMaterial = glowMat;
                glowMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                glowMr.receiveShadows = false;
                glowQuad.SetActive(false);

                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "Strip";
                quad.transform.SetParent(root.transform, false);
                Destroy(quad.GetComponent<Collider>());
                quad.transform.localPosition = Vector3.zero;
                quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                quad.transform.localScale = new Vector3(_lineLength, _lineWidth, 1f);

                MeshRenderer mr = quad.GetComponent<MeshRenderer>();
                Material mat = new Material(_baseMaterial);
                mat.color = NormalPowderColor;
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                target[i] = new PowderLine
                {
                    Root = root,
                    MeshTransform = quad.transform,
                    Renderer = mr,
                    InstanceMat = mat,
                    GlowObject = glowQuad,
                    GlowTransform = glowQuad.transform,
                    GlowMat = glowMat,
                    Collider = col,
                    BasePos = root.transform.position,
                    BaseLength = _lineLength,
                    BaseWidth = _lineWidth,
                    Consumed = false
                };
            }
        }

        private void Update()
        {
            if (!_playerSelectionActive) return;

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4.5f);

            for (int i = 0; i < _playerLines.Length; i++)
            {
                PowderLine line = _playerLines[i];
                if (line == null || line.Consumed) continue;

                bool hovered = (i == _hoveredPlayerLineIndex);

                if (line.GlowObject != null && !line.GlowObject.activeSelf)
                    line.GlowObject.SetActive(true);

                if (line.GlowMat != null)
                {
                    Color baseGlow = hovered ? HoveredGlowColor : SelectableGlowColor;
                    baseGlow.a = hovered ? 0.95f : Mathf.Lerp(0.38f, 0.72f, pulse);
                    line.GlowMat.color = baseGlow;
                }

                if (line.GlowTransform != null)
                {
                    float scaleBoost = hovered ? 1.18f : Mathf.Lerp(0.96f, 1.06f, pulse);
                    line.GlowTransform.localScale = new Vector3(
                        line.BaseLength * 1.65f * scaleBoost,
                        line.BaseWidth * 3.4f * scaleBoost,
                        1f
                    );
                }

                if (line.MeshTransform != null && line.ConsumeRoutine == null)
                {
                    float stripBoost = hovered ? 1.12f : Mathf.Lerp(1.0f, 1.04f, pulse);
                    line.MeshTransform.localScale = new Vector3(
                        line.BaseLength * stripBoost,
                        line.BaseWidth * stripBoost,
                        1f
                    );
                }

                if (line.InstanceMat != null && line.ConsumeRoutine == null)
                {
                    line.InstanceMat.color = hovered ? HoveredPowderTint : SelectablePowderTint;
                }
            }
        }

        /// <summary>
        /// Enables or disables click-to-snort selection and pulsing highlights on remaining Player lines.
        /// </summary>
        public void SetPlayerLinesSelectable(bool selectable)
        {
            _playerSelectionActive = selectable;
            if (!selectable)
                _hoveredPlayerLineIndex = -1;

            for (int i = 0; i < _playerLines.Length; i++)
            {
                PowderLine line = _playerLines[i];
                if (line == null) continue;

                bool canSelect = selectable && !line.Consumed;
                if (line.Collider != null)
                    line.Collider.enabled = canSelect;

                if (!canSelect)
                {
                    if (line.GlowObject != null)
                        line.GlowObject.SetActive(false);
                    if (!line.Consumed && line.ConsumeRoutine == null)
                    {
                        line.MeshTransform.localScale = new Vector3(line.BaseLength, line.BaseWidth, 1f);
                        line.InstanceMat.color = NormalPowderColor;
                    }
                }
                else
                {
                    if (line.GlowObject != null)
                        line.GlowObject.SetActive(true);
                }
            }
        }

        /// <summary>
        /// Updates which Player powder line is currently hovered by the mouse (-1 for none).
        /// </summary>
        public void SetHoveredPlayerLine(int index)
        {
            _hoveredPlayerLineIndex = _playerSelectionActive ? index : -1;
        }

        public bool IsLineAvailable(bool isDealer, int index)
        {
            PowderLine[] lines = isDealer ? _dealerLines : _playerLines;
            return index >= 0 && index < lines.Length && lines[index] != null && !lines[index].Consumed;
        }

        public bool HasAnyAvailableLine(bool isDealer)
        {
            PowderLine[] lines = isDealer ? _dealerLines : _playerLines;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] != null && !lines[i].Consumed)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Immediately hides all 6 powder lines (e.g. during wake-up intro & tutorial before the stakes are poured).
        /// </summary>
        public void HideAllLinesImmediate()
        {
            CleanupActiveBaggies();
            _playerSelectionActive = false;
            _hoveredPlayerLineIndex = -1;
            HideSide(_dealerLines);
            HideSide(_playerLines);
        }

        private void HideSide(PowderLine[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                PowderLine line = lines[i];
                if (line == null) continue;
                if (line.ConsumeRoutine != null)
                {
                    StopCoroutine(line.ConsumeRoutine);
                    line.ConsumeRoutine = null;
                }
                line.Consumed = false;
                if (line.Collider != null) line.Collider.enabled = false;
                if (line.GlowObject != null) line.GlowObject.SetActive(false);
                line.Root.SetActive(false);
            }
        }

        /// <summary>
        /// Restores all 6 powder lines (3 Dealer + 3 Player) for a fresh match.
        /// </summary>
        public void ResetAllLines()
        {
            CleanupActiveBaggies();
            _playerSelectionActive = false;
            _hoveredPlayerLineIndex = -1;
            ResetSide(_dealerLines);
            ResetSide(_playerLines);
        }

        /// <summary>
        /// Dramatic pre-round-1 sequence: brings out 3 translucent zip-lock plastic baggies
        /// per player (3 for the Dealer + 3 for the Player) and pours 1 full line from each baggie.
        /// </summary>
        public IEnumerator PlayPourLinesFromBaggiesRoutine(DutchAudio audio = null)
        {
            HideAllLinesImmediate();

            BaggieVisual[] dealerBaggies = new BaggieVisual[LinesPerSide];
            BaggieVisual[] playerBaggies = new BaggieVisual[LinesPerSide];
            Vector3[] dealerSpawn = new Vector3[LinesPerSide];
            Vector3[] dealerShowcase = new Vector3[LinesPerSide];
            Vector3[] playerSpawn = new Vector3[LinesPerSide];
            Vector3[] playerShowcase = new Vector3[LinesPerSide];

            for (int i = 0; i < LinesPerSide; i++)
            {
                float x = (i - 1) * _lineSpacingX;

                dealerSpawn[i] = new Vector3(x * 0.65f, _tableTopY + 0.28f, 0.72f);
                dealerShowcase[i] = new Vector3(x, _tableTopY + 0.145f, _dealerZ - 0.10f);
                dealerBaggies[i] = CreateBaggieVisual($"DealerBaggie_{i + 1}", dealerSpawn[i]);
                _activeBaggies.Add(dealerBaggies[i]);

                playerSpawn[i] = new Vector3(x * 0.75f, _tableTopY + 0.26f, 0.64f);
                playerShowcase[i] = new Vector3(x, _tableTopY + 0.145f, _playerZ + 0.12f);
                playerBaggies[i] = CreateBaggieVisual($"PlayerBaggie_{i + 1}", playerSpawn[i]);
                _activeBaggies.Add(playerBaggies[i]);
            }

            // Stage 1: Present 3 filled plastic baggies on Dealer's side and 3 on Player's side
            audio?.PlayPlasticRustle();
            float presentDur = 0.60f;
            float elapsed = 0f;
            while (elapsed < presentDur)
            {
                elapsed += Time.deltaTime;
                for (int i = 0; i < LinesPerSide; i++)
                {
                    float dT = Mathf.Clamp01((elapsed - i * 0.05f) / (presentDur - 0.12f));
                    float dEase = 1f - Mathf.Pow(1f - dT, 3f);
                    Vector3 dPos = Vector3.Lerp(dealerSpawn[i], dealerShowcase[i], dEase);
                    dPos.y += Mathf.Sin(dT * Mathf.PI) * 0.045f;
                    dealerBaggies[i].Root.transform.position = dPos;
                    dealerBaggies[i].TiltPivot.localRotation = Quaternion.Euler(0f, 0f, (i - 1) * -6f * dEase);

                    float pT = Mathf.Clamp01((elapsed - (0.08f + i * 0.05f)) / (presentDur - 0.12f));
                    float pEase = 1f - Mathf.Pow(1f - pT, 3f);
                    Vector3 pPos = Vector3.Lerp(playerSpawn[i], playerShowcase[i], pEase);
                    pPos.y += Mathf.Sin(pT * Mathf.PI) * 0.055f;
                    playerBaggies[i].Root.transform.position = pPos;
                    playerBaggies[i].TiltPivot.localRotation = Quaternion.Euler(0f, 0f, (i - 1) * -6f * pEase);
                }
                yield return null;
            }

            // Brief beat so the player clearly sees all 3 baggies per person hovering above the table
            float holdElapsed = 0f;
            while (holdElapsed < 0.36f)
            {
                holdElapsed += Time.deltaTime;
                for (int i = 0; i < LinesPerSide; i++)
                {
                    float dBob = Mathf.Sin((Time.time + i * 0.7f) * 3.8f) * 0.004f;
                    float pBob = Mathf.Sin((Time.time + i * 0.7f + 1.1f) * 3.8f) * 0.004f;
                    dealerBaggies[i].Root.transform.position = dealerShowcase[i] + Vector3.up * dBob;
                    playerBaggies[i].Root.transform.position = playerShowcase[i] + Vector3.up * pBob;
                }
                yield return null;
            }

            // Stage 2a: Dealer's 3 baggies pour Dealer's 3 lines (1 baggie per line, staggered)
            yield return StartCoroutine(PourSideBaggiesRoutine(dealerBaggies, _dealerLines, audio));

            // Stage 2b: Player's 3 baggies pour Player's 3 lines (1 baggie per line, staggered)
            yield return StartCoroutine(PourSideBaggiesRoutine(playerBaggies, _playerLines, audio));

            // Snap all 6 lines to crisp ready state
            ResetAllLines();
        }

        private IEnumerator PourSideBaggiesRoutine(BaggieVisual[] baggies, PowderLine[] lines, DutchAudio audio)
        {
            int remaining = LinesPerSide;
            for (int i = 0; i < LinesPerSide; i++)
            {
                int idx = i;
                StartCoroutine(PourAndDiscardSingleBaggieRoutine(
                    baggies[idx],
                    lines[idx],
                    sideDir: idx == 0 ? -1f : 1f,
                    audio: audio,
                    onDone: () => remaining--
                ));
                if (i < LinesPerSide - 1)
                    yield return new WaitForSeconds(0.18f);
            }

            while (remaining > 0)
                yield return null;
        }

        private IEnumerator PourAndDiscardSingleBaggieRoutine(
            BaggieVisual bag,
            PowderLine line,
            float sideDir,
            DutchAudio audio,
            System.Action onDone)
        {
            yield return StartCoroutine(PourSingleLineWithBaggie(bag, line, 1.0f, 0.0f, audio));
            audio?.PlayPlasticRustle();
            yield return StartCoroutine(DiscardEmptyBaggieRoutine(bag, sideDir));
            onDone?.Invoke();
        }

        private IEnumerator PourSingleLineWithBaggie(BaggieVisual bag, PowderLine line, float startFill, float endFill, DutchAudio audio)
        {
            if (bag == null || line == null) yield break;

            float halfLen = line.BaseLength * 0.5f;
            Vector3 leftWorld = line.Root.transform.TransformPoint(new Vector3(-halfLen, 0f, 0f));
            Vector3 rightWorld = line.Root.transform.TransformPoint(new Vector3(halfLen, 0f, 0f));

            // Offset bag slightly above & to the right of the pour mouth (since it tilts left-downward by +128 deg Z)
            Vector3 mouthOffset = new Vector3(0.030f, 0.115f, -0.006f);
            Vector3 startPos = leftWorld + mouthOffset;
            Vector3 endPos = rightWorld + mouthOffset;

            // 1. Glide baggie into pour position and tilt mouth downward
            Vector3 fromPos = bag.Root.transform.position;
            Quaternion fromRot = bag.TiltPivot.localRotation;
            Quaternion pourRot = Quaternion.Euler(0f, 0f, 128f);

            float moveDur = 0.24f;
            float t = 0f;
            while (t < moveDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / moveDur);
                float smooth = u * u * (3f - 2f * u);
                Vector3 pos = Vector3.Lerp(fromPos, startPos, smooth);
                pos.y += Mathf.Sin(u * Mathf.PI) * 0.03f;
                bag.Root.transform.position = pos;
                bag.TiltPivot.localRotation = Quaternion.Slerp(fromRot, pourRot, smooth);
                yield return null;
            }

            // Prepare the target powder line at 0 length so it grows cleanly as powder hits the table
            PrepareLineForPour(line);
            if (bag.StreamObject != null)
                bag.StreamObject.SetActive(true);
            audio?.PlayPowderPour();

            // 2. Sweep baggie left -> right while powder pours out and line forms on the table
            float pourDur = audio != null ? audio.PowderPourDuration : 0.40f;
            t = 0f;
            while (t < pourDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / pourDur);
                float ease = Mathf.SmoothStep(0f, 1f, u);

                Vector3 tipWorld = Vector3.Lerp(leftWorld, rightWorld, ease);
                float jitterX = Mathf.Sin(t * 48f) * 0.002f;
                float jitterY = Mathf.Cos(t * 36f) * 0.002f;
                bag.Root.transform.position = tipWorld + mouthOffset + new Vector3(jitterX, jitterY, 0f);
                bag.TiltPivot.localRotation = Quaternion.Euler(0f, 0f, 128f + Mathf.Sin(t * 42f) * 5.5f);

                // Update falling stream visual between tilted mouth and table contact point
                if (bag.StreamTransform != null && bag.StreamMat != null)
                {
                    bag.StreamTransform.position = tipWorld + new Vector3(0.002f, 0.048f, -0.002f);
                    bag.StreamMat.mainTextureOffset = new Vector2(0f, t * 5.5f);
                    Color sc = bag.StreamMat.color;
                    sc.a = 0.88f * Mathf.Sin(Mathf.Clamp01(u * 1.15f) * Mathf.PI * 0.88f + 0.12f);
                    bag.StreamMat.color = sc;
                }

                // Shrink white powder inside the translucent baggie
                float fill = Mathf.Lerp(startFill, endFill, ease);
                SetBaggieFill(bag, fill);

                // Progressively grow the powder strip on the felt from left to right
                ApplyLinePourProgress(line, ease);

                yield return null;
            }

            // Finalize line & stop falling stream
            ApplyLinePourProgress(line, 1f);
            SetBaggieFill(bag, endFill);
            if (bag.StreamObject != null)
                bag.StreamObject.SetActive(false);

            // Briefly right the baggie slightly before moving on
            bag.TiltPivot.localRotation = Quaternion.Euler(0f, 0f, 22f);
            bag.Root.transform.position = endPos + Vector3.up * 0.025f;
        }

        private void PrepareLineForPour(PowderLine line)
        {
            line.Consumed = false;
            line.Root.SetActive(true);
            if (line.Collider != null) line.Collider.enabled = false;
            if (line.GlowObject != null) line.GlowObject.SetActive(false);
            ApplyLinePourProgress(line, 0.01f);
        }

        private void ApplyLinePourProgress(PowderLine line, float progress01)
        {
            float p = Mathf.Clamp(progress01, 0.01f, 1f);
            float curLen = line.BaseLength * p;
            float shiftX = -(line.BaseLength - curLen) * 0.5f;
            line.MeshTransform.localScale = new Vector3(curLen, line.BaseWidth * Mathf.Lerp(0.65f, 1f, p), 1f);
            line.MeshTransform.localPosition = new Vector3(shiftX, 0f, 0f);
            line.InstanceMat.mainTextureScale = new Vector2(p, 1f);
            line.InstanceMat.mainTextureOffset = Vector2.zero;

            Color c = NormalPowderColor;
            c.a = NormalPowderColor.a * Mathf.Clamp01(p * 3.5f);
            line.InstanceMat.color = c;
        }

        private IEnumerator DiscardEmptyBaggieRoutine(BaggieVisual bag, float sideDir)
        {
            if (bag == null || bag.Root == null) yield break;

            Vector3 startPos = bag.Root.transform.position;
            Vector3 endPos = startPos + new Vector3(sideDir * 0.34f, 0.12f, 0.18f);
            Quaternion startRot = bag.TiltPivot.localRotation;
            Quaternion endRot = Quaternion.Euler(0f, 0f, sideDir * -190f);

            float dur = 0.34f;
            float elapsed = 0f;
            while (elapsed < dur)
            {
                if (bag.Root == null) yield break;
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / dur);
                float ease = u * u;
                Vector3 pos = Vector3.Lerp(startPos, endPos, u);
                pos.y += Mathf.Sin(u * Mathf.PI) * 0.06f;
                bag.Root.transform.position = pos;
                bag.TiltPivot.localRotation = Quaternion.Slerp(startRot, endRot, u);

                if (bag.FilmMat != null)
                {
                    Color fc = bag.FilmMat.color;
                    fc.a = Mathf.Lerp(1f, 0f, ease);
                    bag.FilmMat.color = fc;
                }
                yield return null;
            }

            DestroySingleBaggie(bag);
        }

        private BaggieVisual CreateBaggieVisual(string goName, Vector3 worldPos)
        {
            GameObject root = new GameObject(goName);
            root.transform.SetParent(transform, false);
            root.transform.position = worldPos;
            // Tilt slightly back around X so the translucent baggie faces directly toward the seated FP camera
            root.transform.rotation = Quaternion.Euler(26f, 0f, 0f);

            GameObject pivotGo = new GameObject("TiltPivot");
            pivotGo.transform.SetParent(root.transform, false);

            const float bagW = 0.064f;
            const float bagH = 0.084f;

            // Inner white powder pile (sits slightly behind front plastic sheen so seams & glare overlay it)
            GameObject powderQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            powderQuad.name = "InnerPowder";
            powderQuad.transform.SetParent(pivotGo.transform, false);
            Destroy(powderQuad.GetComponent<Collider>());

            float maxPowderH = bagH * 0.56f;
            float bottomY = -bagH * 0.44f;
            powderQuad.transform.localPosition = new Vector3(0f, bottomY + maxPowderH * 0.5f, 0.0008f);
            powderQuad.transform.localScale = new Vector3(bagW * 0.84f, maxPowderH, 1f);

            MeshRenderer powderMr = powderQuad.GetComponent<MeshRenderer>();
            Material powderMat = new Material(_spriteShader)
            {
                name = "BaggieInnerPowderMat",
                mainTexture = _baggiePowderTexture,
                color = new Color(0.98f, 0.97f, 0.95f, 0.96f)
            };
            powderMr.sharedMaterial = powderMat;
            powderMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            powderMr.receiveShadows = false;

            // Outer translucent zip-lock plastic film
            GameObject filmQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            filmQuad.name = "PlasticFilm";
            filmQuad.transform.SetParent(pivotGo.transform, false);
            Destroy(filmQuad.GetComponent<Collider>());
            filmQuad.transform.localPosition = Vector3.zero;
            filmQuad.transform.localScale = new Vector3(bagW, bagH, 1f);

            MeshRenderer filmMr = filmQuad.GetComponent<MeshRenderer>();
            Material filmMat = new Material(_spriteShader)
            {
                name = "BaggiePlasticFilmMat",
                mainTexture = _baggieFilmTexture,
                color = Color.white
            };
            filmMr.sharedMaterial = filmMat;
            filmMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            filmMr.receiveShadows = false;

            // Falling powder stream (positioned in world space beneath the tilted mouth while pouring)
            GameObject streamQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            streamQuad.name = "PourStream";
            streamQuad.transform.SetParent(root.transform, false);
            Destroy(streamQuad.GetComponent<Collider>());
            streamQuad.transform.localScale = new Vector3(0.014f, 0.105f, 1f);

            MeshRenderer streamMr = streamQuad.GetComponent<MeshRenderer>();
            Material streamMat = new Material(_spriteShader)
            {
                name = "PowderPourStreamMat",
                mainTexture = _pourStreamTexture,
                color = new Color(0.98f, 0.97f, 0.95f, 0.85f)
            };
            streamMr.sharedMaterial = streamMat;
            streamMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            streamMr.receiveShadows = false;
            streamQuad.SetActive(false);

            return new BaggieVisual
            {
                Root = root,
                TiltPivot = pivotGo.transform,
                FilmRenderer = filmMr,
                FilmMat = filmMat,
                PowderTransform = powderQuad.transform,
                PowderRenderer = powderMr,
                PowderMat = powderMat,
                StreamObject = streamQuad,
                StreamTransform = streamQuad.transform,
                StreamMat = streamMat,
                BasePowderHeight = maxPowderH,
                BasePowderBottomY = bottomY
            };
        }

        private void SetBaggieFill(BaggieVisual bag, float fill01)
        {
            if (bag == null || bag.PowderTransform == null) return;
            float f = Mathf.Clamp01(fill01);
            if (f <= 0.01f)
            {
                bag.PowderTransform.gameObject.SetActive(false);
                return;
            }
            bag.PowderTransform.gameObject.SetActive(true);
            float h = bag.BasePowderHeight * f;
            bag.PowderTransform.localScale = new Vector3(bag.PowderTransform.localScale.x, h, 1f);
            bag.PowderTransform.localPosition = new Vector3(0f, bag.BasePowderBottomY + h * 0.5f, 0.0008f);
        }

        private void DestroySingleBaggie(BaggieVisual bag)
        {
            if (bag == null) return;
            _activeBaggies.Remove(bag);
            if (bag.FilmMat != null) Destroy(bag.FilmMat);
            if (bag.PowderMat != null) Destroy(bag.PowderMat);
            if (bag.StreamMat != null) Destroy(bag.StreamMat);
            if (bag.Root != null) Destroy(bag.Root);
        }

        private void CleanupActiveBaggies()
        {
            for (int i = _activeBaggies.Count - 1; i >= 0; i--)
            {
                BaggieVisual bag = _activeBaggies[i];
                if (bag == null) continue;
                if (bag.FilmMat != null) Destroy(bag.FilmMat);
                if (bag.PowderMat != null) Destroy(bag.PowderMat);
                if (bag.StreamMat != null) Destroy(bag.StreamMat);
                if (bag.Root != null) Destroy(bag.Root);
            }
            _activeBaggies.Clear();
        }

        private void ResetSide(PowderLine[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                PowderLine line = lines[i];
                if (line == null) continue;
                if (line.ConsumeRoutine != null)
                {
                    StopCoroutine(line.ConsumeRoutine);
                    line.ConsumeRoutine = null;
                }
                line.Consumed = false;
                line.Root.SetActive(true);
                if (line.Collider != null) line.Collider.enabled = false;
                if (line.GlowObject != null) line.GlowObject.SetActive(false);
                line.MeshTransform.localPosition = Vector3.zero;
                line.MeshTransform.localScale = new Vector3(line.BaseLength, line.BaseWidth, 1f);
                line.InstanceMat.color = NormalPowderColor;
                line.InstanceMat.mainTextureScale = Vector2.one;
                line.InstanceMat.mainTextureOffset = Vector2.zero;
            }
        }

        /// <summary>
        /// Returns the world position of the next unconsumed line for the given side.
        /// </summary>
        public Vector3 GetNextLineWorldPosition(bool isDealer)
        {
            PowderLine[] lines = isDealer ? _dealerLines : _playerLines;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] != null && !lines[i].Consumed)
                    return lines[i].BasePos;
            }
            return new Vector3(0f, _tableTopY, isDealer ? _dealerZ : _playerZ);
        }

        /// <summary>
        /// Progressively snorts away a specific powder line by index (falls back to next available).
        /// Returns the world position of the consumed line.
        /// </summary>
        public Vector3 ConsumeLine(bool isDealer, int index, float delayBeforeSnort = 0.30f, float snortDuration = 1.25f)
        {
            PowderLine[] lines = isDealer ? _dealerLines : _playerLines;
            PowderLine target = (index >= 0 && index < lines.Length && lines[index] != null && !lines[index].Consumed)
                ? lines[index]
                : null;

            if (target == null)
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i] != null && !lines[i].Consumed)
                    {
                        target = lines[i];
                        break;
                    }
                }
            }

            if (target == null)
                return new Vector3(0f, _tableTopY, isDealer ? _dealerZ : _playerZ);

            target.Consumed = true;
            if (target.Collider != null) target.Collider.enabled = false;
            if (target.GlowObject != null) target.GlowObject.SetActive(false);
            target.MeshTransform.localScale = new Vector3(target.BaseLength, target.BaseWidth, 1f);
            target.InstanceMat.color = NormalPowderColor;
            target.ConsumeRoutine = StartCoroutine(SnortLineRoutine(target, delayBeforeSnort, snortDuration));
            return target.BasePos;
        }

        /// <summary>
        /// Progressively snorts away the next unconsumed powder line for the losing side.
        /// Returns the world position of the consumed line.
        /// </summary>
        public Vector3 ConsumeNextLine(bool isDealer, float delayBeforeSnort = 0.35f, float snortDuration = 1.35f)
        {
            return ConsumeLine(isDealer, -1, delayBeforeSnort, snortDuration);
        }

        private IEnumerator SnortLineRoutine(PowderLine line, float delay, float duration)
        {
            if (delay > 0f)
                yield return new WaitForSeconds(delay);

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float remain = 1f - t;

                // Progressively shrink the line from left to right as it gets inhaled
                float curLen = Mathf.Max(0.002f, line.BaseLength * remain);
                float shiftX = (line.BaseLength - curLen) * 0.5f;
                line.MeshTransform.localScale = new Vector3(curLen, line.BaseWidth * Mathf.Lerp(1f, 0.75f, t), 1f);
                line.MeshTransform.localPosition = new Vector3(shiftX, 0f, 0f);
                line.InstanceMat.mainTextureScale = new Vector2(remain, 1f);
                line.InstanceMat.mainTextureOffset = new Vector2(t, 0f);

                Color c = line.InstanceMat.color;
                c.a = Mathf.Lerp(0.96f, 0.12f, t * t);
                line.InstanceMat.color = c;

                yield return null;
            }

            line.Root.SetActive(false);
            line.ConsumeRoutine = null;
        }

        /// <summary>
        /// Generates a realistic granular white powder strip texture with soft dusty edges.
        /// </summary>
        private Texture2D CreatePowderTexture()
        {
            const int w = 256;
            const int h = 64;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "ProceduralPowderLine",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[w * h];
            System.Random rng = new System.Random(7331);

            // Smooth random edge perturbations along X
            float[] topJitter = new float[w];
            float[] botJitter = new float[w];
            float curT = 0f, curB = 0f;
            for (int x = 0; x < w; x++)
            {
                curT = Mathf.Lerp(curT, (float)(rng.NextDouble() * 2.0 - 1.0) * 0.14f, 0.18f);
                curB = Mathf.Lerp(curB, (float)(rng.NextDouble() * 2.0 - 1.0) * 0.14f, 0.18f);
                topJitter[x] = curT;
                botJitter[x] = curB;
            }

            for (int y = 0; y < h; y++)
            {
                float ny = (y / (float)(h - 1)) * 2f - 1f; // -1..1
                for (int x = 0; x < w; x++)
                {
                    float nx = x / (float)(w - 1); // 0..1

                    // Tapered ends like a real chopped line
                    float endTaper = Mathf.Clamp01(Mathf.Min(nx / 0.10f, (1f - nx) / 0.10f));
                    float halfThick = (0.42f + topJitter[x] * 0.5f) * Mathf.Lerp(0.18f, 1f, endTaper);
                    float distY = Mathf.Abs(ny - botJitter[x] * 0.35f);

                    float core = Mathf.Clamp01(1f - Mathf.SmoothStep(halfThick * 0.45f, halfThick * 1.15f, distY));
                    float dust = Mathf.Clamp01(1f - Mathf.SmoothStep(halfThick * 0.8f, 0.96f, distY)) * 0.32f;

                    float grain = (float)rng.NextDouble();
                    float sparkle = grain > 0.82f ? 1.0f : Mathf.Lerp(0.86f, 0.98f, grain);
                    float dustGrain = grain > 0.58f ? dust * (0.4f + grain * 0.8f) : 0f;

                    float alpha = Mathf.Clamp01((core + dustGrain) * endTaper);
                    // Slightly brighter ridge along the middle of the pile
                    float ridge = Mathf.Lerp(0.88f, 1.0f, core);
                    float v = Mathf.Clamp01(ridge * sparkle);

                    pixels[y * w + x] = new Color(v, v * 0.99f, v * 0.96f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// Generates a soft pill-shaped radial glow texture used to highlight selectable powder lines.
        /// </summary>
        private Texture2D CreateGlowTexture()
        {
            const int w = 128;
            const int h = 64;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "ProceduralPowderGlow",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float ny = (y / (float)(h - 1)) * 2f - 1f;
                for (int x = 0; x < w; x++)
                {
                    float nx = (x / (float)(w - 1)) * 2f - 1f;
                    // Pill-shaped distance field along X
                    float dx = Mathf.Max(0f, Mathf.Abs(nx) - 0.45f) / 0.55f;
                    float dist = Mathf.Sqrt(dx * dx + ny * ny);
                    float alpha = Mathf.Clamp01(1f - Mathf.SmoothStep(0.15f, 1.0f, dist));
                    alpha = alpha * alpha;
                    pixels[y * w + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// Generates a realistic translucent zip-lock plastic baggie ("woreczek strunowy") texture
        /// with glossy polyethylene highlights, heat-sealed borders, and a crimson zip-lock stripe.
        /// </summary>
        private Texture2D CreateBaggieFilmTexture()
        {
            const int w = 128;
            const int h = 160;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "ProceduralPlasticBaggieFilm",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)(h - 1); // 0 = bottom, 1 = top
                for (int x = 0; x < w; x++)
                {
                    float nx = x / (float)(w - 1); // 0 = left, 1 = right

                    // Slight rounded margin
                    float edgeDistX = Mathf.Min(nx, 1f - nx);
                    float edgeDistY = Mathf.Min(ny, 1f - ny);
                    if (edgeDistX < 0.02f || edgeDistY < 0.015f)
                    {
                        pixels[y * w + x] = Color.clear;
                        continue;
                    }

                    // Base translucent plastic body
                    float r = 0.86f;
                    float g = 0.91f;
                    float b = 0.95f;
                    float a = 0.24f;

                    // Crisp heat-sealed plastic seams on left, right, and bottom
                    bool isSeam = edgeDistX < 0.075f || ny < 0.055f;
                    if (isSeam)
                    {
                        r = 0.93f;
                        g = 0.96f;
                        b = 1.0f;
                        a = 0.54f;
                    }

                    // Top grip flap above the zip-lock line
                    if (ny > 0.86f)
                    {
                        a = Mathf.Max(a, 0.30f);
                    }

                    // Signature red zip-lock seal stripe ("struna") near top
                    float zipDist = Mathf.Abs(ny - 0.82f);
                    if (zipDist < 0.022f && edgeDistX >= 0.04f)
                    {
                        float zipCore = 1f - Mathf.SmoothStep(0.008f, 0.022f, zipDist);
                        r = Mathf.Lerp(r, 0.92f, zipCore);
                        g = Mathf.Lerp(g, 0.16f, zipCore);
                        b = Mathf.Lerp(b, 0.20f, zipCore);
                        a = Mathf.Lerp(a, 0.88f, zipCore);
                    }
                    else if (Mathf.Abs(ny - 0.79f) < 0.009f && edgeDistX >= 0.05f)
                    {
                        // Secondary clear ridge below red seal
                        r = 0.96f; g = 0.98f; b = 1.0f;
                        a = Mathf.Max(a, 0.52f);
                    }

                    // Diagonal glossy polyethylene specular sheen & subtle crinkle lines
                    float diag1 = Mathf.Exp(-Mathf.Pow((nx * 0.9f + ny * 0.55f - 0.82f) / 0.065f, 2f)) * 0.32f;
                    float diag2 = Mathf.Exp(-Mathf.Pow((nx * 0.85f + ny * 0.6f - 0.42f) / 0.04f, 2f)) * 0.20f;
                    float crinkle = Mathf.Exp(-Mathf.Pow((nx * 0.6f - ny * 0.4f + 0.05f) / 0.022f, 2f)) * 0.14f;
                    float sheen = diag1 + diag2 + crinkle;

                    r = Mathf.Clamp01(r + sheen * 0.35f);
                    g = Mathf.Clamp01(g + sheen * 0.35f);
                    b = Mathf.Clamp01(b + sheen * 0.35f);
                    a = Mathf.Clamp01(a + sheen);

                    pixels[y * w + x] = new Color(r, g, b, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// Generates a granular mounded white powder pile texture for the inside of each plastic baggie.
        /// </summary>
        private Texture2D CreateBaggiePowderFillTexture()
        {
            const int w = 96;
            const int h = 96;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "ProceduralBaggiePowderFill",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[w * h];
            System.Random rng = new System.Random(2048);

            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)(h - 1);
                for (int x = 0; x < w; x++)
                {
                    float nx = (x / (float)(w - 1)) * 2f - 1f; // -1..1
                    // Gently mounded top ridge (higher in middle, tapering slightly at bag walls)
                    float topEdge = 0.88f - nx * nx * 0.14f + Mathf.Sin(nx * 5.2f) * 0.03f;
                    float alpha = 1f - Mathf.SmoothStep(topEdge - 0.12f, topEdge + 0.04f, ny);

                    // Soft horizontal rounding at bottom corners
                    float sideFade = 1f - Mathf.SmoothStep(0.86f, 1.0f, Mathf.Abs(nx));
                    alpha *= sideFade;

                    float grain = (float)rng.NextDouble();
                    float shade = Mathf.Lerp(0.87f, 1.0f, ny * 0.65f + grain * 0.35f);
                    pixels[y * w + x] = new Color(shade, shade * 0.99f, shade * 0.96f, Mathf.Clamp01(alpha));
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// Generates a vertically tiling granular falling powder stream texture.
        /// </summary>
        private Texture2D CreatePourStreamTexture()
        {
            const int w = 32;
            const int h = 128;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "ProceduralPowderPourStream",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[w * h];
            System.Random rng = new System.Random(4096);

            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)(h - 1);
                for (int x = 0; x < w; x++)
                {
                    float nx = (x / (float)(w - 1)) * 2f - 1f;
                    float core = 1f - Mathf.SmoothStep(0.15f, 0.85f, Mathf.Abs(nx));
                    float sparkle = (float)rng.NextDouble();
                    float streak = 0.55f + 0.45f * Mathf.Sin((ny * 6f + nx * 2f) * Mathf.PI);
                    float grainAlpha = sparkle > 0.35f ? core * streak * Mathf.Lerp(0.45f, 1.0f, sparkle) : core * 0.25f;
                    pixels[y * w + x] = new Color(0.98f, 0.97f, 0.94f, Mathf.Clamp01(grainAlpha));
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }
    }

    /// <summary>
    /// Clickable raycast target attached to each powder line root on the table.
    /// </summary>
    public class PowderLineTarget : MonoBehaviour
    {
        public TablePowderLines Owner { get; private set; }
        public int Index { get; private set; }
        public bool IsDealer { get; private set; }

        public void Initialize(TablePowderLines owner, int index, bool isDealer)
        {
            Owner = owner;
            Index = index;
            IsDealer = isDealer;
        }
    }
}
