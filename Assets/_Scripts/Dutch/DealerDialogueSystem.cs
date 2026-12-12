using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DutchGame
{
    /// <summary>
    /// Inscryption-inspired Dealer dialogue engine and UI overlay.
    /// Loads all dialogue arrays from Assets/Resources/Dialogue/dealer_dialogue.json
    /// (with optional Inspector TextAsset or StreamingAssets override),
    /// handles random non-repeating line selection, priorities, cooldowns,
    /// typewriter reveal, punctuation pauses, tone styling, and Dealer voice ticks.
    /// </summary>
    public class DealerDialogueSystem : MonoBehaviour
    {
        [Header("Data Source")]
        [Tooltip("Optional override JSON TextAsset. If empty, loads Resources/Dialogue/dealer_dialogue.json (or StreamingAssets/dealer_dialogue.json if present).")]
        [SerializeField] private TextAsset _dialogueJsonOverride;
        [SerializeField] private string _resourcesPath = "Dialogue/dealer_dialogue";

        [Header("Pacing & Cooldowns")]
        [SerializeField] private float _normalCharsPerSecond = 38f;
        [SerializeField] private float _dramaticCharsPerSecond = 28f;
        [SerializeField] private float _globalAmbientCooldown = 4.5f;
        [SerializeField] private float _fadeDuration = 0.24f;
        [SerializeField] private int _voiceTickCharStep = 2;

        [Header("Layout")]
        [SerializeField] private float _topOffsetY = -24f;

        private DutchAudio _audio;

        private readonly Dictionary<DealerDialogueTrigger, DealerDialogueEntry> _entries =
            new Dictionary<DealerDialogueTrigger, DealerDialogueEntry>();
        private readonly Dictionary<DealerDialogueTrigger, float> _lastTriggerTime =
            new Dictionary<DealerDialogueTrigger, float>();
        private readonly Dictionary<DealerDialogueTrigger, int> _lastLineIndex =
            new Dictionary<DealerDialogueTrigger, int>();

        // UI elements
        private Canvas _canvas;
        private CanvasGroup _panelGroup;
        private RectTransform _panelRect;
        private Text _bodyText;
        private Text _advanceHint;
        private DialogueTextShakeEffect _shakeEffect;
        private readonly List<float> _shakeMaskBuffer = new List<float>();

        // Playback state & non-interrupting queue
        private struct QueuedDialogueLine
        {
            public DealerDialogueTrigger? Trigger;
            public string Text;
            public DialogueTone Tone;
            public int Priority;
            public float ExtraHoldSeconds;
            public bool PersistUntilNext;
            public bool BlockSkipping;
        }

        public event Action<DealerDialogueTrigger?, DialogueTone, int> OnLineStarted;
        public event Action OnAllLinesFinished;
        public event Action OnVoiceTick;

        private const int MaxQueueSize = 2;
        private const float MinHoldWhenQueued = 1.15f;
        private const float AdvanceHintDuration = 5f;

        private readonly List<QueuedDialogueLine> _queue = new List<QueuedDialogueLine>();
        private Coroutine _playRoutine;
        private bool _isShowing;
        private bool _isTyping;
        private bool _hasRemainingPages;
        private bool _blockSkipping;
        private bool _acceptsAdvance;
        private bool _revealPageRequested;
        private bool _advancePageRequested;
        private bool _advanceHintShown;
        private float _advanceHintHideAt;
        private int _currentPriority;
        private float _lastAmbientShownTime = -999f;

        // Inscryption-inspired palette
        private static readonly Color TextNormal = new Color(0.96f, 0.93f, 0.85f, 1f);
        private static readonly Color TextOminous = new Color(0.98f, 0.86f, 0.74f, 1f);
        private static readonly Color TextMocking = new Color(1.0f, 0.94f, 0.76f, 1f);
        private static readonly Color TextCheat = new Color(1.0f, 0.80f, 0.78f, 1f);

        public bool IsShowing => _isShowing;
        public bool IsTyping => _isTyping;
        public bool HasQueuedLines => _queue.Count > 0;
        public bool IsTypingOrQueued => _isTyping || _hasRemainingPages || _queue.Count > 0;

        private void Awake()
        {
            BuildUI();
            ReloadJson();
        }

        public void Initialize(DutchAudio audioRef)
        {
            _audio = audioRef;
        }

        /// <summary>
        /// Kept for API compatibility; dialogue now sits at top-center and never overlaps the Round Over panel.
        /// </summary>
        public void SetElevatedForRoundOver(bool elevated)
        {
        }

        /// <summary>
        /// Loads (or reloads) dialogue lines from JSON. Can be triggered from Inspector context menu.
        /// </summary>
        [ContextMenu("Reload Dialogue JSON")]
        public void ReloadJson()
        {
            _entries.Clear();
            string rawJson = LoadRawJsonText();
            if (string.IsNullOrEmpty(rawJson))
            {
                Debug.LogWarning($"[DealerDialogueSystem] Could not load dialogue JSON from Resources/{_resourcesPath}.");
                return;
            }

            DealerDialogueDatabase db = JsonUtility.FromJson<DealerDialogueDatabase>(rawJson);
            if (db == null || db.entries == null)
            {
                Debug.LogWarning("[DealerDialogueSystem] Dialogue JSON parsed to empty database.");
                return;
            }

            for (int i = 0; i < db.entries.Count; i++)
            {
                DealerDialogueEntry entry = db.entries[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.id)) continue;

                if (Enum.TryParse(entry.id.Trim(), ignoreCase: true, out DealerDialogueTrigger trigger))
                {
                    _entries[trigger] = entry;
                }
                else
                {
                    Debug.LogWarning($"[DealerDialogueSystem] Unknown trigger id '{entry.id}' in dealer_dialogue.json.");
                }
            }
        }

        private string LoadRawJsonText()
        {
            if (_dialogueJsonOverride != null)
                return _dialogueJsonOverride.text;

            // Optional user-editable override in StreamingAssets for builds
            string streamingPath = Path.Combine(Application.streamingAssetsPath, "dealer_dialogue.json");
            if (File.Exists(streamingPath))
            {
                try
                {
                    return File.ReadAllText(streamingPath);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[DealerDialogueSystem] Failed reading StreamingAssets JSON: {ex.Message}");
                }
            }

            TextAsset asset = Resources.Load<TextAsset>(_resourcesPath);
            return asset != null ? asset.text : null;
        }

        /// <summary>
        /// Attempts to trigger a Dealer dialogue line for the specified situation.
        /// Respects chance, cooldown, global ambient pacing, and priority rules unless force=true.
        /// </summary>
        public bool Trigger(
            DealerDialogueTrigger trigger,
            DialogueContext? context = null,
            bool force = false,
            float extraHoldSeconds = 0f,
            bool persistUntilNext = false)
        {
            if (!_entries.TryGetValue(trigger, out DealerDialogueEntry entry))
                return false;

            string[] lines = entry.GetLines(context.HasValue ? context.Value.DealerIntoxicationStage : 0);
            if (lines == null || lines.Length == 0)
                return false;

            float now = Time.unscaledTime;

            if (!force)
            {
                // Per-trigger cooldown
                if (entry.cooldown > 0f && _lastTriggerTime.TryGetValue(trigger, out float lastTime))
                {
                    if (now - lastTime < entry.cooldown)
                        return false;
                }

                // Soft global cooldown for low-priority ambient remarks
                if (entry.priority <= 2 && now - _lastAmbientShownTime < _globalAmbientCooldown)
                    return false;

                // Probability roll
                if (entry.chance < 1f && UnityEngine.Random.value > entry.chance)
                    return false;

                // While Dealer is already speaking, skip low-priority ambient remarks
                // instead of interrupting or cluttering the queue
                if (_isShowing && entry.priority <= 2)
                    return false;
            }

            string rawLine = PickRandomLine(trigger, lines);
            if (string.IsNullOrWhiteSpace(rawLine))
                return false;

            string finalLine = context.HasValue ? context.Value.Format(rawLine) : rawLine;

            _lastTriggerTime[trigger] = now;
            if (entry.priority <= 2)
                _lastAmbientShownTime = now;

            EnqueueOrPlayLine(trigger, finalLine, entry.GetTone(), entry.priority, extraHoldSeconds, persistUntilNext, entry.blockSkipping);
            return true;
        }

        /// <summary>
        /// Directly displays (or queues) a custom line from code without cutting off the current line.
        /// </summary>
        public void SpeakCustom(string text, DialogueTone tone = DialogueTone.Normal, int priority = 4, float extraHoldSeconds = 0f, bool persistUntilNext = false, bool blockSkipping = false)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            EnqueueOrPlayLine(null, text, tone, priority, extraHoldSeconds, persistUntilNext, blockSkipping);
        }

        public void AdvanceDialogue()
        {
            if (!_isShowing || _blockSkipping || !_acceptsAdvance) return;
            _advanceHint?.gameObject.SetActive(false);
            if (_isTyping)
                _revealPageRequested = true;
            else
                _advancePageRequested = true;
        }

        private void SetAdvanceAvailable(bool available)
        {
            _acceptsAdvance = available;
            // Once per game session, including across pages, rounds and rematches.
            if (available && !_blockSkipping && !_advanceHintShown && _advanceHint != null)
            {
                _advanceHintShown = true;
                _advanceHintHideAt = Time.unscaledTime + AdvanceHintDuration;
                _advanceHint.gameObject.SetActive(true);
            }
        }

        public void HideImmediately()
        {
            _queue.Clear();
            if (_playRoutine != null)
            {
                StopCoroutine(_playRoutine);
                _playRoutine = null;
            }
            bool wasShowing = _isShowing;
            _isShowing = false;
            _isTyping = false;
            _hasRemainingPages = false;
            _revealPageRequested = false;
            _advancePageRequested = false;
            SetAdvanceAvailable(false);
            _currentPriority = 0;
            _shakeEffect?.ClearShake();
            if (_panelGroup != null)
            {
                _panelGroup.alpha = 0f;
                _panelGroup.gameObject.SetActive(false);
            }
            if (wasShowing)
                OnAllLinesFinished?.Invoke();
        }

        private string PickRandomLine(DealerDialogueTrigger trigger, string[] lines)
        {
            // Collect non-empty indices
            List<int> valid = new List<int>(lines.Length);
            for (int i = 0; i < lines.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(lines[i]))
                    valid.Add(i);
            }

            if (valid.Count == 0) return null;
            if (valid.Count == 1)
            {
                _lastLineIndex[trigger] = valid[0];
                return lines[valid[0]];
            }

            // Avoid picking the exact same line twice in a row
            int lastIdx = _lastLineIndex.TryGetValue(trigger, out int prev) ? prev : -1;
            int chosenIdx;
            if (lastIdx >= 0 && valid.Contains(lastIdx))
            {
                valid.Remove(lastIdx);
                chosenIdx = valid[UnityEngine.Random.Range(0, valid.Count)];
            }
            else
            {
                chosenIdx = valid[UnityEngine.Random.Range(0, valid.Count)];
            }

            _lastLineIndex[trigger] = chosenIdx;
            return lines[chosenIdx];
        }

        private void EnqueueOrPlayLine(DealerDialogueTrigger? trigger, string text, DialogueTone tone, int priority, float extraHoldSeconds = 0f, bool persistUntilNext = false, bool blockSkipping = false)
        {
            QueuedDialogueLine item = new QueuedDialogueLine
            {
                Trigger = trigger,
                Text = text,
                Tone = tone,
                Priority = priority,
                ExtraHoldSeconds = extraHoldSeconds,
                PersistUntilNext = persistUntilNext,
                BlockSkipping = blockSkipping
            };

            if (_isShowing)
            {
                // Never cut off the active line mid-speech; queue the next line cleanly
                if (_queue.Count >= MaxQueueSize)
                    _queue.RemoveAt(0);
                _queue.Add(item);
                return;
            }

            StartLinePlayback(item);
        }

        private void StartLinePlayback(QueuedDialogueLine item)
        {
            _blockSkipping = item.BlockSkipping;
            _revealPageRequested = false;
            _advancePageRequested = false;
            SetAdvanceAvailable(false);
            _currentPriority = item.Priority;
            OnLineStarted?.Invoke(item.Trigger, item.Tone, item.Priority);
            _playRoutine = StartCoroutine(TypewriterRoutine(item.Text, item.Tone, item.ExtraHoldSeconds, item.PersistUntilNext));
        }

        private IEnumerator TypewriterRoutine(string fullText, DialogueTone tone, float extraHoldSeconds, bool persistUntilNext)
        {
            _isShowing = true;
            _isTyping = true;

            List<DialogueRichTextParser.ParsedDialogue> pages = DialogueRichTextParser.ParsePages(fullText);

            ApplyToneVisuals(tone);
            _shakeEffect?.ClearShake();

            if (_panelGroup != null)
                _panelGroup.gameObject.SetActive(true);
            if (_bodyText != null)
                _bodyText.text = string.Empty;

            // Smooth fade-in
            float fadeT = 0f;
            float startAlpha = _panelGroup != null ? _panelGroup.alpha : 0f;
            while (fadeT < _fadeDuration)
            {
                fadeT += Time.unscaledDeltaTime;
                if (_panelGroup != null)
                    _panelGroup.alpha = Mathf.Lerp(startAlpha, 1f, Mathf.Clamp01(fadeT / _fadeDuration));
                yield return null;
            }
            if (_panelGroup != null)
                _panelGroup.alpha = 1f;

            // Typewriter reveal with rich-text tags, punctuation pauses, and Dealer voice ticks
            float cps = (tone == DialogueTone.Cheat || tone == DialogueTone.Ominous)
                ? _dramaticCharsPerSecond
                : _normalCharsPerSecond;
            float baseCharDelay = 1f / Mathf.Max(10f, cps);

            // Pages belong to one queue item and keep its trigger, tone and priority.
            for (int pageIndex = 0; pageIndex < pages.Count; pageIndex++)
            {
                DialogueRichTextParser.ParsedDialogue parsed = pages[pageIndex];
                _hasRemainingPages = pageIndex < pages.Count - 1;
                _isTyping = true;
                _revealPageRequested = false;
                _advancePageRequested = false;
                SetAdvanceAvailable(true);
                _shakeEffect?.ClearShake();
                if (_bodyText != null)
                    _bodyText.text = string.Empty;
                float baseToneShake = (tone == DialogueTone.Cheat && !parsed.HasAnyShake) ? 0.85f : 0f;

                int voicedChars = 0;
                for (int i = 0; i < parsed.Length; i++)
                {
                    if (_revealPageRequested) break;
                    char ch = parsed.Chars[i].Char;
                    string rendered = DialogueRichTextParser.BuildVisibleRichText(parsed, i + 1, _shakeMaskBuffer);

                    if (_bodyText != null)
                        _bodyText.text = rendered;
                    _shakeEffect?.SetShakeMask(_shakeMaskBuffer, baseToneShake);

                    if (!char.IsWhiteSpace(ch) && !char.IsPunctuation(ch))
                    {
                        voicedChars++;
                        if (voicedChars == 1 || voicedChars % Mathf.Max(1, _voiceTickCharStep) == 0)
                        {
                            _audio?.PlayDealerVoiceTick(tone);
                            OnVoiceTick?.Invoke();
                        }
                    }

                    float delay = baseCharDelay;
                    if (ch == '.' || ch == '!' || ch == '?' || ch == '…')
                        delay += 0.18f;
                    else if (ch == ',' || ch == ';' || ch == ':' || ch == '—' || ch == '-')
                        delay += 0.08f;

                    float delayUntil = Time.unscaledTime + delay;
                    while (Time.unscaledTime < delayUntil && !_revealPageRequested)
                        yield return null;
                }

                if (_revealPageRequested)
                {
                    string rendered = DialogueRichTextParser.BuildVisibleRichText(parsed, parsed.Length, _shakeMaskBuffer);
                    if (_bodyText != null)
                        _bodyText.text = rendered;
                    _shakeEffect?.SetShakeMask(_shakeMaskBuffer, baseToneShake);
                }
                _revealPageRequested = false;
                _isTyping = false;
                SetAdvanceAvailable(true);

                // Every page gets reading time unless the player advances it. Only the
                // final page can persist (tutorial) or yield early to a queued dialogue.
                float holdTime = Mathf.Clamp(1.85f + parsed.Length * 0.045f, 2.5f, 5.5f);
                if (!_hasRemainingPages)
                    holdTime += Mathf.Max(0f, extraHoldSeconds);
                if (tone == DialogueTone.Cheat)
                    holdTime += 0.7f;

                float holdElapsed = 0f;
                while (!_advancePageRequested && ((!_hasRemainingPages && persistUntilNext) || holdElapsed < holdTime))
                {
                    holdElapsed += Time.unscaledDeltaTime;
                    if (!_hasRemainingPages && _queue.Count > 0 && holdElapsed >= MinHoldWhenQueued)
                        break;
                    yield return null;
                }
                SetAdvanceAvailable(false);
                _advancePageRequested = false;
            }

            _isTyping = false;
            _hasRemainingPages = false;

            // Smooth fade-out
            fadeT = 0f;
            float fadeOutDur = _queue.Count > 0 ? _fadeDuration * 0.85f : _fadeDuration * 1.4f;
            while (fadeT < fadeOutDur)
            {
                fadeT += Time.unscaledDeltaTime;
                if (_panelGroup != null)
                    _panelGroup.alpha = Mathf.Lerp(1f, 0f, Mathf.Clamp01(fadeT / fadeOutDur));
                yield return null;
            }

            _shakeEffect?.ClearShake();

            // Play the next queued line if one is waiting
            if (_queue.Count > 0)
            {
                QueuedDialogueLine next = _queue[0];
                _queue.RemoveAt(0);
                StartLinePlayback(next);
                yield break;
            }

            if (_panelGroup != null)
            {
                _panelGroup.alpha = 0f;
                _panelGroup.gameObject.SetActive(false);
            }

            _isShowing = false;
            _currentPriority = 0;
            _playRoutine = null;
            OnAllLinesFinished?.Invoke();
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
                AdvanceDialogue();
            if (_advanceHint != null && _advanceHint.gameObject.activeSelf && Time.unscaledTime >= _advanceHintHideAt)
                _advanceHint.gameObject.SetActive(false);
            if (_isShowing && _bodyText != null && _shakeEffect != null && _shakeEffect.HasActiveShake)
            {
                _bodyText.SetVerticesDirty();
            }
        }

        private void ApplyToneVisuals(DialogueTone tone)
        {
            Color textColor = tone switch
            {
                DialogueTone.Cheat => TextCheat,
                DialogueTone.Ominous => TextOminous,
                DialogueTone.Mocking => TextMocking,
                _ => TextNormal
            };

            if (_bodyText != null) _bodyText.color = textColor;
        }

        private void BuildUI()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
                font = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Liberation Serif", "DejaVu Serif", "Arial" }, 20);

            GameObject canvasGo = new GameObject("DealerDialogue_Canvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 15;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Borderless top-center container in place of the removed top info banner
            GameObject panelGo = new GameObject("DealerDialogueBox", typeof(RectTransform), typeof(CanvasGroup));
            panelGo.transform.SetParent(canvasGo.transform, false);
            _panelRect = panelGo.GetComponent<RectTransform>();
            _panelRect.anchorMin = new Vector2(0.5f, 1f);
            _panelRect.anchorMax = new Vector2(0.5f, 1f);
            _panelRect.pivot = new Vector2(0.5f, 1f);
            _panelRect.anchoredPosition = new Vector2(0f, _topOffsetY);
            _panelRect.sizeDelta = new Vector2(860f, 96f);

            _panelGroup = panelGo.GetComponent<CanvasGroup>();
            _panelGroup.alpha = 0f;
            _panelGroup.blocksRaycasts = false;
            _panelGroup.interactable = false;

            // Typewriter dialogue line, centered and borderless with crisp dark drop shadow
            GameObject bodyGo = new GameObject("DialogueBody", typeof(RectTransform), typeof(Text));
            bodyGo.transform.SetParent(panelGo.transform, false);
            RectTransform bodyRect = bodyGo.GetComponent<RectTransform>();
            bodyRect.anchorMin = new Vector2(0f, 0f);
            bodyRect.anchorMax = new Vector2(1f, 1f);
            bodyRect.pivot = new Vector2(0.5f, 0.5f);
            bodyRect.offsetMin = new Vector2(16f, 0f);
            bodyRect.offsetMax = new Vector2(-16f, -4f);

            _bodyText = bodyGo.GetComponent<Text>();
            _bodyText.font = font;
            _bodyText.fontSize = 25;
            _bodyText.fontStyle = FontStyle.Normal;
            _bodyText.supportRichText = true;
            _bodyText.color = TextNormal;
            _bodyText.alignment = TextAnchor.UpperCenter;
            _bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            _bodyText.raycastTarget = false;

            // Added BEFORE Shadow so drop shadows shake in lockstep with <shake> characters
            _shakeEffect = bodyGo.AddComponent<DialogueTextShakeEffect>();

            Shadow bodyShadow = bodyGo.AddComponent<Shadow>();
            bodyShadow.effectColor = new Color(0f, 0f, 0f, 0.94f);
            bodyShadow.effectDistance = new Vector2(2f, -2f);

            Shadow bodyShadowSoft = bodyGo.AddComponent<Shadow>();
            bodyShadowSoft.effectColor = new Color(0f, 0f, 0f, 0.72f);
            bodyShadowSoft.effectDistance = new Vector2(-1.2f, 1.2f);

            GameObject hintGo = new GameObject("DialogueAdvanceHint", typeof(RectTransform), typeof(Text));
            hintGo.transform.SetParent(canvasGo.transform, false);
            RectTransform hintRect = hintGo.GetComponent<RectTransform>();
            hintRect.anchorMin = hintRect.anchorMax = new Vector2(0.5f, 1f);
            hintRect.pivot = new Vector2(0.5f, 1f);
            hintRect.anchoredPosition = new Vector2(0f, _topOffsetY - _panelRect.sizeDelta.y - 8f);
            hintRect.sizeDelta = new Vector2(400f, 32f);
            _advanceHint = hintGo.GetComponent<Text>();
            _advanceHint.font = font;
            _advanceHint.fontSize = 17;
            _advanceHint.color = TextNormal;
            _advanceHint.alignment = TextAnchor.MiddleCenter;
            _advanceHint.raycastTarget = false;
            _advanceHint.text = "F, aby pominąć";
            hintGo.SetActive(false);

            panelGo.SetActive(false);
        }
    }
}
