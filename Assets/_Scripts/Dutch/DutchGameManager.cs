using System.Collections;
using System.Collections.Generic;
using System.Text;
using NaughtyAttributes;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace DutchGame
{
    /// <summary>
    /// Complete rule engine and 3D table controller for the card game Dutch (Player vs Dealer).
    /// Implements all rules:
    /// - Initial 4 face-down cards + peek 2 (only free peek!)
    /// - Round starts with 1 card flipped face-up to Discard Pile
    /// - Matching discard at any time (with +1 penalty card on wrong memory!)
    /// - Draw from Deck (swap or discard) or take from Discard Pile (swap)
    /// - Special card privileges whenever discarded: Jack (blind swap), Queen (peek any), Ace (give opponent a card)
    /// - Calling "Dutch!" (by Player or Dealer) giving opponent 1 final turn
    /// - Scoring: Red King = 0, Ace = 1, 2-10 = face value, J = 11, Q = 12, Black King = 13
    /// </summary>
    public class DutchGameManager : MonoBehaviour
    {
        [Header("Core Assets")]
        [SerializeField] private CardSpriteAtlas _spriteAtlas;
        [SerializeField] private Material _cardFaceMaterial;
        [SerializeField] private Material _cardBackMaterial;
        [SerializeField] private Material _cardEdgeMaterial;
        [SerializeField] private Material _cardHighlightMaterial;

        [Header("Scene References")]
        [SerializeField] private Camera _mainCamera;
        [SerializeField] private FirstPersonTableCamera _fpCamera;
        [SerializeField] private DutchBell _dutchBell;
        [SerializeField] private RulesSheet _rulesSheet;
        [SerializeField] private DutchHUD _hud;
        [SerializeField] private DutchAudio _audio;
        [SerializeField] private DealerDialogueSystem _dialogue;
        [SerializeField] private DealerVisualController _dealerVisual;
        [SerializeField] private TablePowderLines _powderLines;
        [SerializeField] private PlayerIntoxicationFX _playerIntoxFX;
        [SerializeField] private Transform _cardsRoot;

        [Header("Table Geometry")]
        [SerializeField] private float _tableTopY = 0.78f;
        [SerializeField] private Vector3 _deckOrigin = new Vector3(-0.14f, 0.782f, 0.01f);
        [SerializeField] private Vector3 _discardOrigin = new Vector3(0.14f, 0.782f, 0.01f);
        [SerializeField] private float _playerHandZ = -0.34f;
        [SerializeField] private float _dealerHandZ = 0.34f;

        private const int MaxLives = 3;
        private const int MaxHandSize = 7;
        private const int FailedDutchPenalty = 10;
        private const string TutorialCompletedPrefKey = "Dutch_TutorialCompleted_v1";
        private const float ProgressResetHoldSeconds = 3f;
        private float _progressResetHoldTime;
        // Survives scene reload so one long press cannot repeatedly restart the game.
        private static bool _progressResetNeedsRelease;

        private bool _canSkipStory;
        private bool _suppressFirstRoundMatchStartDialogue;

        // Runtime card management
        private CardFaceGenerator _faceGenerator;
        private readonly List<CardEntity> _allCards = new List<CardEntity>();
        private readonly List<CardEntity> _deck = new List<CardEntity>();
        private readonly List<CardEntity> _discardPile = new List<CardEntity>();
        private readonly List<CardEntity> _playerHand = new List<CardEntity>();
        private readonly List<CardEntity> _dealerHand = new List<CardEntity>();

        private readonly DealerAI _dealerAI = new DealerAI();

        // Game / Round state
        private GamePhase _phase = GamePhase.Dealing;
        private int _roundNumber;
        private int _turnCount;
        private int _playerWins;
        private int _dealerWins;
        private int _playerTotalScore;
        private int _dealerTotalScore;
        private int _playerLives = MaxLives;
        private int _dealerLives = MaxLives;
        private bool _playerStartsThisRound = true;
        private bool _matchOver;
        private bool _dealerCheatedThisRound;
        private bool _dealerCheatedEverInMatch;
        private bool _hasCompletedAnyMatch;
        private bool _lastMatchPlayerWon;
        private bool _rulesReadThisMatch;
        private float _playerActionTimer;
        private bool _initialPeekFirstTriggered;
        private bool _initialPeekSlowTriggered;

        // Interactive Tutorial state (free practice round, zero life loss)
        private bool _isTutorialActive;
        private bool _tutorialMatchDone;
        private bool _tutorialDealerTurnExplained;
        private int _tutorialPlayerDrawCount;
        private readonly List<CardEntity> _tutorialCueCards = new List<CardEntity>();

        private Light _tableSpotLight;
        private Color _spotNormalColor = new Color(1.0f, 0.92f, 0.78f, 1f);
        private float _spotNormalIntensity = 3.2f;

        private bool IsDealerCheatModeActive => !_isTutorialActive && _dealerLives == 1 && _playerLives > 1;

        private bool _dutchCalled;
        private bool _dutchCalledByPlayer;
        private bool _finalTurnPending;

        // Initial peek tracking
        private readonly List<CardEntity> _initialPeekedCards = new List<CardEntity>();
        private readonly List<CardEntity> _dealerInitialPeekCards = new List<CardEntity>();

        // Held card & abilities
        private CardEntity _heldCard;
        private bool _heldFromDiscard;
        private CardEntity _jackSelectedOwnCard;
        private CardEntity _queenPeekedCard;
        private Vector3 _queenSavedPos;
        private Quaternion _queenSavedRot;
        private bool _matchThrowLockedThisTurn;
        private bool _isResolvingAction;
        private bool _pendingAbilityFromMatch;
        private GamePhase _phaseBeforeMatchAbility;

        // Hover tracking
        private CardEntity _hoveredCard;
        private bool _hoveredBell;
        private bool _hoveredRulesSheet;
        private int _hoveredPowderLineIndex = -1;
        private int _clickedPlayerPowderIndex = -1;

        private static readonly Color GoldHighlight = new Color(1f, 0.86f, 0.25f, 1f);
        private static readonly Color CyanHighlight = new Color(0.28f, 0.88f, 1f, 1f);
        private static readonly Color OrangeHighlight = new Color(1f, 0.66f, 0.12f, 1f);
        private static readonly Color RedHighlight = new Color(1f, 0.22f, 0.22f, 1f);

        private void Start()
        {
            if (GetComponent<DutchPauseMenu>() == null) gameObject.AddComponent<DutchPauseMenu>();
            if (_mainCamera == null) _mainCamera = Camera.main;
            if (_fpCamera == null && _mainCamera != null) _fpCamera = _mainCamera.GetComponent<FirstPersonTableCamera>();
            if (_audio == null) _audio = GetComponent<DutchAudio>() ?? gameObject.AddComponent<DutchAudio>();
            if (_dialogue == null) _dialogue = GetComponent<DealerDialogueSystem>() ?? FindAnyObjectByType<DealerDialogueSystem>() ?? gameObject.AddComponent<DealerDialogueSystem>();
            _dialogue.Initialize(_audio);
            _dialogue.OnLineStarted += HandleDialogueLineStarted;
            _dialogue.OnAllLinesFinished += HandleDialogueAllFinished;
            _dialogue.OnVoiceTick += HandleDialogueVoiceTick;

            if (_dealerVisual == null)
            {
                _dealerVisual = FindAnyObjectByType<DealerVisualController>();
                if (_dealerVisual == null)
                {
                    GameObject dealerGo = new GameObject("DealerVisual");
                    _dealerVisual = dealerGo.AddComponent<DealerVisualController>();
                }
            }
            _dealerVisual.SetLives(_dealerLives, snapToIdle: true);

            if (_powderLines == null)
            {
                _powderLines = FindAnyObjectByType<TablePowderLines>();
                if (_powderLines == null)
                {
                    GameObject powderGo = new GameObject("TablePowderLines");
                    _powderLines = powderGo.AddComponent<TablePowderLines>();
                }
            }

            if (_playerIntoxFX == null)
            {
                _playerIntoxFX = FindAnyObjectByType<PlayerIntoxicationFX>();
                if (_playerIntoxFX == null)
                {
                    GameObject fxGo = new GameObject("PlayerIntoxicationFX");
                    _playerIntoxFX = fxGo.AddComponent<PlayerIntoxicationFX>();
                }
            }

            if (_hud == null) _hud = FindAnyObjectByType<DutchHUD>();
            if (_dutchBell == null) _dutchBell = FindAnyObjectByType<DutchBell>();
            if (_rulesSheet == null) _rulesSheet = FindAnyObjectByType<RulesSheet>();

            if (_cardsRoot == null)
            {
                GameObject rootGo = new GameObject("CardsRoot");
                _cardsRoot = rootGo.transform;
            }

            GameObject spotObj = GameObject.Find("TableSpotLight");
            if (spotObj != null)
            {
                _tableSpotLight = spotObj.GetComponent<Light>();
                if (_tableSpotLight != null)
                {
                    _spotNormalColor = _tableSpotLight.color;
                    _spotNormalIntensity = _tableSpotLight.intensity;
                }
            }

            EnsureMaterials();

            _faceGenerator = new CardFaceGenerator(_spriteAtlas);
            _dealerAI.Difficulty = DealerDifficulty.Shark;

            if (_hud != null)
            {
                _hud.OnDiscardHeldClicked += HandleDiscardHeldCard;
                _hud.OnConfirmPeekClicked += HandleConfirmPeekOrCloseQueen;
                _hud.OnEndTurnClicked += HandlePlayerEndTurn;
                _hud.OnSkipAbilityClicked += HandleSkipAbility;
                _hud.OnNextRoundClicked += HandleNextRoundButton;
                _hud.OnResetMatchClicked += ResetEntireMatch;
                _hud.OnStartTutorialClicked += StartTutorialRound;
                _hud.OnSkipTutorialClicked += StartRealMatchFromScratch;
                _hud.OnAbortTutorialClicked += StartRealMatchFromScratch;
                _hud.OnSkipStoryClicked += HandleSkipStory;
            }

            SpawnDeckObjects();
            StackAllCardsOnDeckVisual();
            _hud?.HideStartupTutorialPrompt();
            StartCoroutine(OpeningSequenceRoutine());
        }

        private void OnDestroy()
        {
            if (_dialogue != null)
            {
                _dialogue.OnLineStarted -= HandleDialogueLineStarted;
                _dialogue.OnAllLinesFinished -= HandleDialogueAllFinished;
                _dialogue.OnVoiceTick -= HandleDialogueVoiceTick;
            }
            _faceGenerator?.Dispose();
        }

        private void HandleDialogueLineStarted(DealerDialogueTrigger? trigger, DialogueTone tone, int priority)
        {
            _dealerVisual?.OnDialogueStarted(trigger, tone, priority);
        }

        private void HandleDialogueAllFinished()
        {
            _dealerVisual?.ReturnToIdleIfNotMatchOver();
        }

        private void HandleDialogueVoiceTick()
        {
            _dealerVisual?.NotifyVoiceTick();
        }

        private void EnsureMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            if (_cardFaceMaterial == null)
            {
                _cardFaceMaterial = new Material(urpLit) { name = "RuntimeCardFace" };
                _cardFaceMaterial.SetFloat("_Smoothness", 0.28f);
                _cardFaceMaterial.SetFloat("_Metallic", 0f);
            }
            if (_cardBackMaterial == null)
            {
                _cardBackMaterial = new Material(urpLit) { name = "RuntimeCardBack" };
                _cardBackMaterial.SetFloat("_Smoothness", 0.30f);
                _cardBackMaterial.SetFloat("_Metallic", 0.05f);
            }
            if (_cardEdgeMaterial == null)
            {
                _cardEdgeMaterial = new Material(urpLit) { name = "RuntimeCardEdge" };
                _cardEdgeMaterial.color = new Color(0.92f, 0.89f, 0.83f, 1f);
                _cardEdgeMaterial.SetFloat("_Smoothness", 0.15f);
            }
            if (_cardHighlightMaterial == null)
            {
                _cardHighlightMaterial = new Material(urpLit) { name = "RuntimeCardHighlight" };
                _cardHighlightMaterial.color = GoldHighlight;
                _cardHighlightMaterial.EnableKeyword("_EMISSION");
                _cardHighlightMaterial.SetColor("_EmissionColor", GoldHighlight * 1.2f);
            }
        }

        private void SpawnDeckObjects()
        {
            _allCards.Clear();
            for (int s = 0; s < 4; s++)
            {
                for (int r = 1; r <= 13; r++)
                {
                    CardData data = new CardData((CardSuit)s, (CardRank)r);
                    CardEntity card = CardEntity.CreateCardObject(
                        _cardsRoot,
                        _cardFaceMaterial,
                        _cardBackMaterial,
                        _cardEdgeMaterial,
                        _cardHighlightMaterial
                    );
                    card.SetupCard(data, _faceGenerator);
                    _allCards.Add(card);
                }
            }
        }

        private void StackAllCardsOnDeckVisual()
        {
            _deck.Clear();
            _discardPile.Clear();
            _playerHand.Clear();
            _dealerHand.Clear();
            _deck.AddRange(_allCards);

            for (int i = 0; i < _deck.Count; i++)
            {
                CardEntity c = _deck[i];
                c.Owner = CardOwner.Deck;
                c.HandIndex = -1;
                c.IsFaceUp = false;
                c.SetHover(false);
                c.SetSelected(false);
                c.SetLevitating(false);
                c.FlashHighlight(Color.clear, false);
                c.SnapTo(GetDeckSlotPosition(i), CardEntity.GetFlatRotation(false, Random.Range(-1.2f, 1.2f)));
            }
        }

        private void TriggerDialogue(DealerDialogueTrigger trigger, string cardName = null, int playerScore = 0, int dealerScore = 0, bool force = false)
        {
            // During Tutorial, keep normal random banter silent so Dealer's guided instructions stay clear
            if (_isTutorialActive || _dialogue == null) return;
            DialogueContext ctx = new DialogueContext
            {
                CardName = cardName,
                PlayerScore = playerScore,
                DealerScore = dealerScore,
                RoundNumber = _roundNumber,
                // The penalty line is spoken BEFORE she takes the newly lost life's dose.
                DealerIntoxicationStage = Mathf.Max(0, MaxLives - _dealerLives -
                    (trigger == DealerDialogueTrigger.DealerTakesDrugPenalty ? 1 : 0))
            };
            _dialogue.Trigger(trigger, ctx, force);
        }

        private void TriggerTutorialDialogue(DealerDialogueTrigger trigger, string cardName = null)
        {
            if (!_isTutorialActive || _dialogue == null) return;
            DialogueContext ctx = new DialogueContext
            {
                CardName = cardName,
                RoundNumber = _roundNumber
            };
            _dialogue.Trigger(trigger, ctx, force: true, persistUntilNext: true);
        }

        private void MarkTutorialCompleted()
        {
            PlayerPrefs.SetInt(TutorialCompletedPrefKey, 1);
            PlayerPrefs.Save();
        }

        [Button("DEBUG: Resetuj Samouczek (PlayerPrefs)")]
        private void DebugResetTutorialFlag()
        {
            PlayerPrefs.DeleteKey(TutorialCompletedPrefKey);
            PlayerPrefs.Save();
            Debug.Log("[DutchGameManager] Zresetowano flagę ukończenia samouczka (Tutorial będzie odtworzony przy następnym starcie).");
        }

        [Button("DEBUG: Odtwórz Intro od nowa", EButtonEnableMode.Playmode)]
        private void DebugReplayOpeningIntro()
        {
            if (!Application.isPlaying) return;
            StopAllCoroutines();
            StartCoroutine(OpeningSequenceRoutine());
        }

        /// <summary>
        /// Full cinematic game opening:
        /// 1) Player wakes up at the table (reverse of pass-out eye-closing effect)
        /// 2) Dealer is hidden in darkness on the other side of the table — only glowing red irises visible + dialogue
        /// 3) Dealer emerges from the darkness into the table light
        /// 4) Guided tutorial round (without powder lines), unless manually skipped
        /// 5) Before Round 1 -> 3 plastic baggies pour out 3 lines for Dealer & 3 lines for Player + dialogue -> Round 1 starts!
        /// </summary>
        private IEnumerator OpeningSequenceRoutine()
        {
            _audio?.ResetForMatch();
            _phase = GamePhase.IntroSequence;
            _isResolvingAction = true;
            _isTutorialActive = false;
            _suppressFirstRoundMatchStartDialogue = false;

            _canSkipStory = true;
            _hud?.SetStorySkipVisible(true);

            ClearHover();
            ClearTutorialCueHighlights();
            _hud?.HideRoundOver();
            _hud?.HideStartupTutorialPrompt();
            _hud?.SetDutchBanner(false);
            _hud?.SetTutorialUI(false);
            _hud?.SetHoverHint("");
            _dialogue?.HideImmediately();
            StackAllCardsOnDeckVisual();

            _playerLives = MaxLives;
            _dealerLives = MaxLives;
            _matchOver = false;
            _powderLines?.HideAllLinesImmediate();

            _rulesSheet?.SetHiddenForTutorial(true);

            _dealerVisual?.SetLives(MaxLives, snapToIdle: true);
            _dealerVisual?.SetHiddenInDarknessImmediate();

            // Start completely pitch-black with eyelids shut and camera slumped over the table
            _playerIntoxFX?.SetEyesClosedImmediate();
            _fpCamera?.SetWakeUpPoseImmediate(lookPitch: 18f);
            RefreshUI();

            // 1. Wake up at the table (eyes struggle open, camera lifts toward the glowing red irises in darkness)
            _audio?.PlayWakeUpBreath();
            _fpCamera?.PlayWakeUp(duration: 3.1f);
            if (_playerIntoxFX != null)
                yield return _playerIntoxFX.PlayWakeUp(speedScale: 1.0f);
            else
                yield return new WaitForSeconds(2.6f);

            yield return new WaitForSeconds(0.35f);

            // 2. Dealer speaks from the darkness — only her red irises are visible
            TriggerDialogue(
                DealerDialogueTrigger.IntroWakeUpDarkFirst,
                force: true
            );
            yield return StartCoroutine(WaitForDialogueTypingToFinish(postTypePause: 1.10f));

            TriggerDialogue(DealerDialogueTrigger.IntroBeforeEmerge, force: true);
            yield return StartCoroutine(WaitForDialogueTypingToFinish(postTypePause: 0.85f));

            // 3. Dealer emerges from the darkness as the table lamp warms up
            const float emergeDuration = 2.3f;
            _audio?.PlayDealerEmerge();
            _dealerVisual?.PlayEmergeFromDarkness(emergeDuration);

            // DealerVisualController restores all room lighting and fog with the same reveal blend.
            yield return new WaitForSeconds(emergeDuration);
            RestoreLampLighting();

            yield return new WaitForSeconds(0.28f);

            // Every wake-up explains the premise, independently of the tutorial preference.
            // Play beats individually so the two-line ambient queue cannot discard story lines.
            DealerDialogueTrigger[] storyBeats =
            {
                DealerDialogueTrigger.IntroHangar,
                DealerDialogueTrigger.IntroPoisonedSupply,
                DealerDialogueTrigger.IntroSuspect,
                DealerDialogueTrigger.IntroCardWager,
                DealerDialogueTrigger.IntroStakes
            };
            foreach (DealerDialogueTrigger beat in storyBeats)
            {
                TriggerDialogue(beat, force: true);
                // Wait through the reading hold and fade before introducing the next beat.
                while (_dialogue != null && _dialogue.IsShowing)
                    yield return null;
            }

            // Tutorial is offered on every launch; the player can skip it explicitly.
            TriggerDialogue(DealerDialogueTrigger.IntroEmergeTutorial, force: true);
            yield return StartCoroutine(WaitForDialogueTypingToFinish(postTypePause: 1.25f));

            _fpCamera?.SetIntroLookOffset(0f, 1.0f);
            yield return new WaitForSeconds(0.45f);
            StartTutorialRound();
        }

        private void HideStorySkip()
        {
            _canSkipStory = false;
            _hud?.SetStorySkipVisible(false);
        }

        private void HandleSkipStory()
        {
            if (!_canSkipStory) return;
            _fpCamera?.FinishWakeUpImmediate();
            StartRealMatchFromScratch(skipPresentation: true);
        }

        /// <summary>
        /// Pre-Round-1 ritual: pours 3 lines for the Dealer and 3 lines for the Player from 3 translucent plastic baggies,
        /// delivers the kickoff dialogue, and deals Round 1.
        /// </summary>
        private IEnumerator PourBaggiesAndBeginRealMatchRoutine(bool playIntroGameBeginsDialogue, bool skipPresentation = false)
        {
            _phase = GamePhase.IntroSequence;
            _isResolvingAction = true;
            _isTutorialActive = false;

            ClearHover();
            ClearTutorialCueHighlights();
            _hud?.HideRoundOver();
            _hud?.HideStartupTutorialPrompt();
            _hud?.SetTutorialUI(false);
            _hud?.SetDutchBanner(false);
            _hud?.SetHoverHint("");
            _dialogue?.SetElevatedForRoundOver(false);
            _rulesSheet?.EnsureVisibleOnTable();

            _roundNumber = 0;
            _playerWins = 0;
            _dealerWins = 0;
            _playerTotalScore = 0;
            _dealerTotalScore = 0;
            _playerLives = MaxLives;
            _dealerLives = MaxLives;
            _matchOver = false;
            _dealerCheatedEverInMatch = false;
            _rulesReadThisMatch = false;
            _dealerAI.Difficulty = DealerDifficulty.Shark;

            RestoreLampLighting();
            _dealerVisual?.SetLives(MaxLives, snapToIdle: true);
            _dealerVisual?.SetFullyVisibleImmediate();
            StackAllCardsOnDeckVisual();
            _powderLines?.HideAllLinesImmediate();

            // Gently frame the whole tabletop so all 3 baggies and all 6 poured lines are clearly visible
            _fpCamera?.SetIntroLookOffset(-2f, 0.35f);
            RefreshUI();

            if (skipPresentation)
            {
                _powderLines?.ResetAllLines();
                _fpCamera?.SetIntroLookOffset(0f, 1f);
                _suppressFirstRoundMatchStartDialogue = true;
                StartNextRound();
                yield break;
            }

            TriggerDialogue(DealerDialogueTrigger.IntroPouringBaggies, force: true);
            yield return new WaitForSeconds(0.55f);

            if (_powderLines != null)
                yield return StartCoroutine(_powderLines.PlayPourLinesFromBaggiesRoutine(_audio));

            yield return StartCoroutine(WaitForDialogueTypingToFinish(postTypePause: 0.45f));

            // Restore full normal player camera control before dealing
            _fpCamera?.SetIntroLookOffset(0f, 1.0f);

            if (playIntroGameBeginsDialogue)
            {
                TriggerDialogue(DealerDialogueTrigger.IntroGameBegins, force: true);
                yield return StartCoroutine(WaitForDialogueTypingToFinish(postTypePause: 0.65f));
                _suppressFirstRoundMatchStartDialogue = true;
            }

            StartNextRound();
        }

        private IEnumerator RematchSequenceRoutine(bool wasPassedOut)
        {
            _audio?.ResetForMatch();
            _phase = GamePhase.IntroSequence;
            _isResolvingAction = true;
            _isTutorialActive = false;

            ClearHover();
            ClearTutorialCueHighlights();
            _hud?.HideRoundOver();
            _hud?.SetTutorialUI(false);
            _hud?.SetHoverHint("");
            _dialogue?.HideImmediately();
            _dialogue?.SetElevatedForRoundOver(false);

            _dealerVisual?.SetLives(MaxLives, snapToIdle: true);
            _dealerVisual?.SetFullyVisibleImmediate();
            StackAllCardsOnDeckVisual();
            _powderLines?.HideAllLinesImmediate();

            if (wasPassedOut)
            {
                // Player just passed out on the previous match — wake up smoothly back at the table
                _fpCamera?.ResetIntoxication();
                _fpCamera?.SetWakeUpPoseImmediate(lookPitch: 31f);
                _audio?.PlayWakeUpBreath(duration: 2f);
                _fpCamera?.PlayWakeUp(duration: 2.0f);
                if (_playerIntoxFX != null)
                    yield return _playerIntoxFX.PlayWakeUp(speedScale: 1.45f);
                else
                    yield return new WaitForSeconds(1.8f);
            }
            else
            {
                _playerIntoxFX?.ResetEffects();
                _fpCamera?.ResetIntoxication();
            }

            yield return StartCoroutine(PourBaggiesAndBeginRealMatchRoutine(playIntroGameBeginsDialogue: false));
        }

        private void StartTutorialRound()
        {
            HideStorySkip();
            _audio?.ResetForMatch();
            _hud?.HideStartupTutorialPrompt();
            _dialogue?.HideImmediately();
            _rulesSheet?.SetHiddenForTutorial(true);
            _isTutorialActive = true;
            _tutorialMatchDone = false;
            _tutorialDealerTurnExplained = false;
            _tutorialPlayerDrawCount = 0;
            _dealerAI.Difficulty = DealerDifficulty.Normal;

            _roundNumber = 0;
            _playerWins = 0;
            _dealerWins = 0;
            _playerTotalScore = 0;
            _dealerTotalScore = 0;
            _playerLives = MaxLives;
            _dealerLives = MaxLives;
            _matchOver = false;
            _dealerCheatedEverInMatch = false;
            _rulesReadThisMatch = false;
            _powderLines?.HideAllLinesImmediate();
            _playerIntoxFX?.ResetEffects();
            _fpCamera?.ResetIntoxication();
            _fpCamera?.SetIntroLookOffset(0f, 1.0f);
            _dealerVisual?.SetFullyVisibleImmediate();

            StartNextRound();
        }

        private void StartRealMatchFromScratch()
        {
            StartRealMatchFromScratch(skipPresentation: false);
        }

        private void StartRealMatchFromScratch(bool skipPresentation)
        {
            HideStorySkip();
            _audio?.ResetForMatch();
            MarkTutorialCompleted();
            StopAllCoroutines();

            _hud?.HideStartupTutorialPrompt();
            _hud?.SetTutorialUI(false);
            ClearTutorialCueHighlights();
            _dialogue?.HideImmediately();
            _rulesSheet?.EnsureVisibleOnTable();

            _isTutorialActive = false;
            _tutorialMatchDone = false;
            _tutorialDealerTurnExplained = false;
            _tutorialPlayerDrawCount = 0;
            _dealerAI.Difficulty = DealerDifficulty.Shark;
            _hasCompletedAnyMatch = false;
            _playerIntoxFX?.ResetEffects();
            _fpCamera?.ResetIntoxication();

            StartCoroutine(PourBaggiesAndBeginRealMatchRoutine(playIntroGameBeginsDialogue: true, skipPresentation: skipPresentation));
        }

        private void ClearTutorialCueHighlights()
        {
            for (int i = 0; i < _tutorialCueCards.Count; i++)
            {
                if (_tutorialCueCards[i] != null)
                    _tutorialCueCards[i].SetTutorialCue(false);
            }
            _tutorialCueCards.Clear();
        }

        private void AddTutorialCueCard(CardEntity card, Color color)
        {
            if (card == null) return;
            card.SetTutorialCue(true, color);
            _tutorialCueCards.Add(card);
        }

        private void BuildTutorialDeck()
        {
            // Build deterministic order so the player smoothly experiences every core rule:
            // Player starting hand: K♥ (0 pkt), 7♠ (7 pkt), K♠ (13 pkt), A♦ (1 pkt)
            // Dealer starting hand: 9♣, 10♠, 8♦, 6♥ (high total, no 7s)
            // Starter Discard card: 7♦ (matches Player's 7♠!)
            List<CardEntity> remaining = new List<CardEntity>(_allCards);
            for (int i = remaining.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (remaining[i], remaining[j]) = (remaining[j], remaining[i]);
            }

            CardEntity Pull(CardSuit suit, CardRank rank)
            {
                for (int i = 0; i < remaining.Count; i++)
                {
                    if (remaining[i].Data.Suit == suit && remaining[i].Data.Rank == rank)
                    {
                        CardEntity found = remaining[i];
                        remaining.RemoveAt(i);
                        return found;
                    }
                }
                return null;
            }

            CardEntity p0 = Pull(CardSuit.Hearts, CardRank.King);     // 0 pkt (Red King!)
            CardEntity p1 = Pull(CardSuit.Spades, CardRank.Seven);    // 7 pkt (matches starter 7♦!)
            CardEntity p2 = Pull(CardSuit.Spades, CardRank.King);     // 13 pkt (Black King!)
            CardEntity p3 = Pull(CardSuit.Diamonds, CardRank.Ace);    // 1 pkt

            CardEntity d0 = Pull(CardSuit.Clubs, CardRank.Nine);
            CardEntity d1 = Pull(CardSuit.Spades, CardRank.Ten);
            CardEntity d2 = Pull(CardSuit.Diamonds, CardRank.Eight);
            CardEntity d3 = Pull(CardSuit.Hearts, CardRank.Six);

            CardEntity starter = Pull(CardSuit.Diamonds, CardRank.Seven); // 7♦ onto Discard!

            // PopFromDeck pops from the END of _deck, so push the top-most cards last in reverse draw order!
            _deck.AddRange(remaining);
            void PushTop(CardEntity c) { if (c != null) _deck.Add(c); }

            PushTop(starter);
            PushTop(d3); PushTop(p3);
            PushTop(d2); PushTop(p2);
            PushTop(d1); PushTop(p1);
            PushTop(d0); PushTop(p0);
        }

        private CardEntity PopTutorialSpecificCard(CardRank rank, CardSuit suit)
        {
            for (int i = _deck.Count - 1; i >= 0; i--)
            {
                if (_deck[i].Data.Rank == rank && _deck[i].Data.Suit == suit)
                {
                    CardEntity c = _deck[i];
                    _deck.RemoveAt(i);
                    c.SetHover(false);
                    if (_hoveredCard == c) _hoveredCard = null;
                    return c;
                }
            }
            return PopFromDeck();
        }

        private void ToggleRulesSheet()
        {
            if (_rulesSheet == null || _rulesSheet.IsHiddenOnTable) return;
            bool nextState = !_rulesSheet.IsReading;
            _rulesSheet.SetReading(nextState, _mainCamera);
            if (nextState)
            {
                ClearHover();
                _audio?.PlayRulesPickup();

                if (_dealerCheatedThisRound)
                {
                    TriggerDialogue(DealerDialogueTrigger.RulesSheetReadAfterCheat);
                }
                else if (!_rulesReadThisMatch)
                {
                    _rulesReadThisMatch = true;
                    TriggerDialogue(DealerDialogueTrigger.RulesSheetReadFirst);
                }
                else
                {
                    TriggerDialogue(DealerDialogueTrigger.RulesSheetReadAgain);
                }
            }
            else
            {
                _audio?.PlayRulesPlace();
            }
        }

        private void HandleNextRoundButton()
        {
            if (_isTutorialActive)
                StartRealMatchFromScratch();
            else if (_matchOver)
                ResetEntireMatch();
            else
                StartNextRound();
        }

        private void ResetEntireMatch()
        {
            bool wasPassedOut = _playerLives <= 0;
            StopAllCoroutines();
            StartCoroutine(RematchSequenceRoutine(wasPassedOut));
        }

        private void StartNextRound()
        {
            StopAllCoroutines();
            _hud?.HideRoundOver();
            _hud?.SetDutchBanner(false);
            _dialogue?.SetElevatedForRoundOver(false);
            ClearTutorialCueHighlights();
            _dealerVisual?.SetLives(_dealerLives, snapToIdle: true);

            _roundNumber++;
            _playerStartsThisRound = _isTutorialActive || (_roundNumber % 2 == 1);
            _dealerCheatedThisRound = false;
            _initialPeekFirstTriggered = false;
            _initialPeekSlowTriggered = false;
            _playerActionTimer = 0f;
            RestoreLampLighting();
            _turnCount = 0;
            _dutchCalled = false;
            _dutchCalledByPlayer = false;
            _finalTurnPending = false;
            _heldCard = null;
            _jackSelectedOwnCard = null;
            _queenPeekedCard = null;
            _matchThrowLockedThisTurn = false;
            _isResolvingAction = false;
            _pendingAbilityFromMatch = false;
            _hoveredPowderLineIndex = -1;
            _clickedPlayerPowderIndex = -1;
            _powderLines?.SetPlayerLinesSelectable(false);
            _initialPeekedCards.Clear();
            _dealerInitialPeekCards.Clear();
            _dealerAI.ResetForRound();

            _deck.Clear();
            _discardPile.Clear();
            _playerHand.Clear();
            _dealerHand.Clear();

            if (_isTutorialActive)
            {
                BuildTutorialDeck();
            }
            else
            {
                // Shuffle all 52 cards
                _deck.AddRange(_allCards);
                for (int i = _deck.Count - 1; i > 0; i--)
                {
                    int j = Random.Range(0, i + 1);
                    (_deck[i], _deck[j]) = (_deck[j], _deck[i]);
                }
            }

            // Stack neatly on the draw deck spot
            for (int i = 0; i < _deck.Count; i++)
            {
                CardEntity c = _deck[i];
                c.Owner = CardOwner.Deck;
                c.HandIndex = -1;
                c.IsFaceUp = false;
                c.SetHover(false);
                c.SetSelected(false);
                c.SetLevitating(false);
                c.FlashHighlight(Color.clear, false);
                c.SnapTo(GetDeckSlotPosition(i), CardEntity.GetFlatRotation(false, Random.Range(-1.2f, 1.2f)));
            }

            StartCoroutine(DealRoundRoutine());
        }

        private IEnumerator DealRoundRoutine()
        {
            _phase = GamePhase.Dealing;
            RefreshUI();

            string starterLabel = _playerStartsThisRound ? "TY" : "DEALER";
            _hud?.SetPrompt(
                $"RUNDA {_roundNumber} — ROZDAWANIE",
                $"Zaczyna: {starterLabel}  •  Każdy otrzymuje 4 zakryte karty..."
            );

            yield return new WaitForSeconds(0.35f);
            _dealerVisual?.SetDealingCards(true);

            for (int i = 0; i < 4; i++)
            {
                Vector3 pDeckPos = GetDeckSlotPosition(Mathf.Max(0, _deck.Count - 1));
                CardEntity pCard = PopFromDeck();
                pCard.Owner = CardOwner.PlayerHand;
                pCard.IsFaceUp = false;
                _playerHand.Add(pCard);
                Vector3 pDestPos = GetHandSlotPosition(_playerHand, _playerHand.Count - 1, true);
                _dealerVisual?.PlayDealSingleCard(pDeckPos, pDestPos, reachToDeckDuration: 0.17f, slideDuration: 0.24f);
                yield return new WaitForSeconds(0.15f);
                RepositionHand(_playerHand, true, 0.36f);
                _audio?.PlayCardSlide();
                yield return new WaitForSeconds(0.34f);

                Vector3 dDeckPos = GetDeckSlotPosition(Mathf.Max(0, _deck.Count - 1));
                CardEntity dCard = PopFromDeck();
                dCard.Owner = CardOwner.DealerHand;
                dCard.IsFaceUp = false;
                _dealerHand.Add(dCard);
                Vector3 dDestPos = GetHandSlotPosition(_dealerHand, _dealerHand.Count - 1, false);
                _dealerVisual?.PlayDealSingleCard(dDeckPos, dDestPos, reachToDeckDuration: 0.17f, slideDuration: 0.24f);
                yield return new WaitForSeconds(0.15f);
                RepositionHand(_dealerHand, false, 0.36f);
                _audio?.PlayCardSlide();
                yield return new WaitForSeconds(0.34f);
            }

            _dealerVisual?.SetDealingCards(false);

            // Dealer memorizes its starting peek cards and visibly lifts them toward its side
            _dealerInitialPeekCards.Clear();
            _dealerInitialPeekCards.AddRange(_dealerAI.MemorizeInitialCards(_dealerHand));
            for (int i = 0; i < _dealerInitialPeekCards.Count; i++)
            {
                CardEntity dc = _dealerInitialPeekCards[i];
                dc.SetLevitating(true);
                dc.FlashHighlight(OrangeHighlight, true);
                Vector3 slotPos = GetHandSlotPosition(_dealerHand, dc.HandIndex, isPlayer: false);
                Vector3 liftPos = slotPos + Vector3.up * 0.14f;
                // Tilt front (+Y) toward Dealer (+Z) so Player clearly sees which cards Dealer peeks without seeing their faces
                dc.MoveTo(liftPos, Quaternion.Euler(58f, 0f, 0f), 0.30f, 0.03f);
            }
            if (_dealerInitialPeekCards.Count > 0)
                _audio?.PlayCardPickup();

            // Enter Initial Peek phase (player chooses 2 cards to inspect once!)
            _phase = GamePhase.InitialPeek;
            _playerActionTimer = 0f;
            RefreshUI();

            // Trigger atmospheric round/match opening dialogue (or Tutorial step 1)
            if (_isTutorialActive)
            {
                TriggerTutorialDialogue(DealerDialogueTrigger.TutorialStartPeek);
            }
            else if (_roundNumber == 1)
            {
                if (_suppressFirstRoundMatchStartDialogue)
                {
                    _suppressFirstRoundMatchStartDialogue = false;
                }
                else if (!_hasCompletedAnyMatch)
                    TriggerDialogue(DealerDialogueTrigger.MatchStartFirst, force: true);
                else if (_lastMatchPlayerWon)
                    TriggerDialogue(DealerDialogueTrigger.MatchRematchAfterPlayerWin, force: true);
                else
                    TriggerDialogue(DealerDialogueTrigger.MatchRematchAfterDealerWin, force: true);
            }
            else if (_playerLives == 1 && _dealerLives == 1)
            {
                TriggerDialogue(DealerDialogueTrigger.RoundStartSuddenDeath, force: true);
            }
            else if (IsDealerCheatModeActive)
            {
                TriggerDialogue(DealerDialogueTrigger.RoundStartDealerCheatMode, force: true);
            }
            else if (_playerLives == 1)
            {
                TriggerDialogue(DealerDialogueTrigger.RoundStartPlayerLastLife, force: true);
            }
            else
            {
                TriggerDialogue(_playerStartsThisRound
                    ? DealerDialogueTrigger.RoundStartPlayerFirst
                    : DealerDialogueTrigger.RoundStartDealerFirst);
            }
        }

        private void Update()
        {
            if (DutchPauseMenu.BlocksGameplayInput)
            {
                _progressResetHoldTime = 0f;
                return;
            }
            if (HandleProgressResetHold()) return;
            HandleKeyboardShortcuts();
            HandleMouseHoverAndClick();
            UpdateDialogueIdleTimers();
        }

        private bool HandleProgressResetHold()
        {
            Keyboard keyboard = Keyboard.current;
            if (!Application.isFocused || keyboard == null || !keyboard.deleteKey.isPressed)
            {
                _progressResetHoldTime = 0f;
                if (keyboard != null && !keyboard.deleteKey.isPressed)
                    _progressResetNeedsRelease = false;
                return false;
            }

            if (_progressResetNeedsRelease) return false;
            _progressResetHoldTime += Time.unscaledDeltaTime;
            if (_progressResetHoldTime < ProgressResetHoldSeconds) return false;

            _progressResetNeedsRelease = true;
            PlayerPrefs.DeleteKey(TutorialCompletedPrefKey);
            PlayerPrefs.Save();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            return true;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) _progressResetHoldTime = 0f;
        }

        private void OnDisable()
        {
            _progressResetHoldTime = 0f;
        }

        private void UpdateDialogueIdleTimers()
        {
            if (_isTutorialActive || _phase == GamePhase.IntroSequence || _phase == GamePhase.StartupPrompt || (_rulesSheet != null && _rulesSheet.IsReading))
                return;

            bool anyInput = (Mouse.current != null && (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame)) ||
                            (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame);
            if (anyInput)
            {
                _playerActionTimer = 0f;
                return;
            }

            if (_isResolvingAction)
                return;

            if (_phase == GamePhase.InitialPeek && _initialPeekedCards.Count == 2)
            {
                _playerActionTimer += Time.deltaTime;
                if (!_initialPeekSlowTriggered && _playerActionTimer >= 10f)
                {
                    _initialPeekSlowTriggered = true;
                    TriggerDialogue(DealerDialogueTrigger.InitialPeekSlow);
                }
            }
            else if (_phase == GamePhase.PlayerTurnChoose ||
                     _phase == GamePhase.PlayerHoldingDrawnCard ||
                     _phase == GamePhase.PlayerHoldingDiscardCard ||
                     _phase == GamePhase.PlayerTurnEnd)
            {
                _playerActionTimer += Time.deltaTime;
                if (_playerActionTimer >= 14f)
                {
                    _playerActionTimer = 0f;
                    TriggerDialogue(DealerDialogueTrigger.PlayerIdleTurn);
                }
            }
            else
            {
                _playerActionTimer = 0f;
            }
        }

        private void HandleKeyboardShortcuts()
        {
            if (Keyboard.current == null || _phase == GamePhase.IntroSequence || _phase == GamePhase.StartupPrompt) return;

            if (Keyboard.current.hKey.wasPressedThisFrame)
            {
                ToggleRulesSheet();
                return;
            }

            if (_rulesSheet != null && _rulesSheet.IsReading)
            {
                if (Keyboard.current.spaceKey.wasPressedThisFrame)
                    ToggleRulesSheet();
                return;
            }

            if (Keyboard.current.dKey.wasPressedThisFrame && CanPlayerCallDutch())
                HandlePlayerCallDutch();

            if (Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                if (_phase == GamePhase.InitialPeek && _initialPeekedCards.Count == 2)
                    HandleConfirmPeekOrCloseQueen();
                else if (_phase == GamePhase.PlayerAbilityQueenViewing)
                    HandleConfirmPeekOrCloseQueen();
                else if (_phase == GamePhase.PlayerHoldingDrawnCard)
                    HandleDiscardHeldCard();
                else if (_phase == GamePhase.PlayerTurnEnd)
                    HandlePlayerEndTurn();
            }

            if ((Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame) &&
                _phase == GamePhase.PlayerTurnEnd)
            {
                HandlePlayerEndTurn();
            }
        }

        private void HandleMouseHoverAndClick()
        {
            if (Mouse.current == null || _mainCamera == null || _phase == GamePhase.IntroSequence || _phase == GamePhase.StartupPrompt) return;

            bool leftClick = Mouse.current.leftButton.wasPressedThisFrame;
            bool rightClick = Mouse.current.rightButton.wasPressedThisFrame;
            bool pointerOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            // If currently holding up the physical Rules Sheet, any click puts it back down onto the table
            if (_rulesSheet != null && _rulesSheet.IsReading)
            {
                if ((leftClick || rightClick) && !pointerOverUI)
                    ToggleRulesSheet();
                return;
            }

            // Round Over: click anywhere on the screen to advance to the next round / new match!
            if (_phase == GamePhase.RoundOver && !_isResolvingAction)
            {
                if (leftClick && !pointerOverUI)
                {
                    ClearHover();
                    HandleNextRoundButton();
                }
                return;
            }

            if (pointerOverUI)
            {
                ClearHover();
                return;
            }

            Vector2 mousePos = Mouse.current.position.ReadValue();
            Ray ray = _mainCamera.ScreenPointToRay(mousePos);

            CardEntity hitCard = null;
            bool hitBell = false;
            bool hitRules = false;
            int hitPowderIndex = -1;

            if (Physics.Raycast(ray, out RaycastHit hit, 10f))
            {
                if (_phase == GamePhase.PlayerDrugPenalty)
                {
                    PowderLineTarget powderTarget = hit.collider.GetComponentInParent<PowderLineTarget>();
                    if (powderTarget != null && !powderTarget.IsDealer && _powderLines != null && _powderLines.IsLineAvailable(false, powderTarget.Index))
                    {
                        hitPowderIndex = powderTarget.Index;
                    }
                    else if (_rulesSheet != null && hit.collider.GetComponentInParent<RulesSheet>() == _rulesSheet)
                    {
                        hitRules = true;
                    }
                }
                else
                {
                    hitCard = hit.collider.GetComponentInParent<CardEntity>();
                    if (hitCard != null)
                    {
                        // Always target the topmost card when hovering/clicking anywhere on the Deck or Discard stack
                        if (hitCard.Owner == CardOwner.Deck)
                            hitCard = GetTopDeck();
                        else if (hitCard.Owner == CardOwner.Discard)
                            hitCard = GetTopDiscard();
                    }

                    if (hitCard == null && _dutchBell != null && hit.collider.GetComponentInParent<DutchBell>() == _dutchBell)
                        hitBell = true;
                    else if (hitCard == null && _rulesSheet != null && hit.collider.GetComponentInParent<RulesSheet>() == _rulesSheet)
                        hitRules = true;
                }
            }

            // Update hover visuals & hint text
            UpdateHoverState(hitCard, hitBell, hitRules, hitPowderIndex);

            if (!leftClick) return;

            // Player drug penalty phase: clicking a highlighted powder line snorts it!
            if (_phase == GamePhase.PlayerDrugPenalty)
            {
                if (hitRules)
                {
                    ToggleRulesSheet();
                    return;
                }
                if (hitPowderIndex >= 0)
                {
                    _clickedPlayerPowderIndex = hitPowderIndex;
                }
                return;
            }

            // Click on physical Rules Sheet on the table -> pick it up to read!
            if (hitRules)
            {
                ToggleRulesSheet();
                return;
            }

            // Clicking anywhere on the table while viewing Queen's peeked card closes the peek
            if (_phase == GamePhase.PlayerAbilityQueenViewing && !_isResolvingAction)
            {
                HandleConfirmPeekOrCloseQueen();
                return;
            }

            // Click on Brass Dutch Bell
            if (hitBell)
            {
                if (CanPlayerCallDutch())
                    HandlePlayerCallDutch();
                else if (!_isResolvingAction && _phase != GamePhase.Dealing && _phase != GamePhase.RoundOver)
                    TriggerDialogue(DealerDialogueTrigger.LockedBellClicked);
                return;
            }

            if (hitCard == null) return;

            HandleCardLeftClick(hitCard);
        }

        private void ClearHover()
        {
            if (_hoveredCard != null)
            {
                _hoveredCard.SetHover(false);
                _hoveredCard = null;
            }
            if (_hoveredBell && _dutchBell != null)
            {
                _dutchBell.SetHover(false);
                _hoveredBell = false;
            }
            if (_hoveredRulesSheet && _rulesSheet != null)
            {
                _rulesSheet.SetHover(false);
                _hoveredRulesSheet = false;
            }
            if (_hoveredPowderLineIndex >= 0)
            {
                _hoveredPowderLineIndex = -1;
                _powderLines?.SetHoveredPlayerLine(-1);
            }
            _hud?.SetHoverHint("");
        }

        private void UpdateHoverState(CardEntity hitCard, bool hitBell, bool hitRules, int hitPowderIndex)
        {
            if (_hoveredCard != null && _hoveredCard != hitCard)
                _hoveredCard.SetHover(false);

            _hoveredCard = hitCard;

            if (_hoveredPowderLineIndex != hitPowderIndex)
            {
                _hoveredPowderLineIndex = hitPowderIndex;
                _powderLines?.SetHoveredPlayerLine(hitPowderIndex);
            }

            if (_dutchBell != null)
            {
                _hoveredBell = hitBell;
                bool tutorialBellCue = _isTutorialActive && _phase == GamePhase.PlayerTurnChoose && _turnCount >= 4 && CanPlayerCallDutch();
                _dutchBell.SetHover((hitBell && CanPlayerCallDutch()) || tutorialBellCue);
            }

            if (_rulesSheet != null)
            {
                _hoveredRulesSheet = hitRules;
                _rulesSheet.SetHover(hitRules);
            }

            if (hitPowderIndex >= 0)
            {
                _hud?.SetHoverHint("Kreska — Kliknij LPM, aby wciągnąć");
                return;
            }

            if (hitRules)
            {
                _hud?.SetHoverHint("Kartka z zasadami — Kliknij LPM (lub [H]), aby podnieść i przeczytać");
                return;
            }

            if (hitBell)
            {
                _hud?.SetHoverHint(CanPlayerCallDutch()
                    ? "Dzwonek DUTCH — Kliknij (lub [D]), aby pominąć turę i ogłosić DUTCH!"
                    : "Dzwonek DUTCH — Dostępny na początku Twojej tury");
                return;
            }

            if (hitCard == null)
            {
                _hud?.SetHoverHint("");
                return;
            }

            Color hoverColor = GoldHighlight;
            string hint = "";

            switch (_phase)
            {
                    case GamePhase.InitialPeek:
                        if (hitCard.Owner == CardOwner.PlayerHand && !_initialPeekedCards.Contains(hitCard) && _initialPeekedCards.Count < 2)
                        {
                            hoverColor = CyanHighlight;
                            hint = $"Kliknij, aby podejrzeć tę kartę ({_initialPeekedCards.Count}/2)";
                        }
                        break;

                    case GamePhase.PlayerTurnChoose:
                        if (hitCard.Owner == CardOwner.Deck)
                            hint = $"Zakryta Talia ({_deck.Count} kart) — Kliknij, aby dobrać kartę";
                        else if (hitCard.Owner == CardOwner.Discard && hitCard == GetTopDiscard())
                            hint = $"Odkryty Stos ({hitCard.Data.GetPolishName()}) — Kliknij, aby wziąć i wymienić";
                        else if (hitCard.Owner == CardOwner.PlayerHand && CanPlayerAttemptMatchThrow())
                        {
                            hoverColor = OrangeHighlight;
                            hint = $"Twoja karta #{hitCard.HandIndex + 1} — [LPM] Rzuć na stos, jeśli pasuje do {GetTopDiscardCode()}";
                        }
                        break;

                    case GamePhase.PlayerHoldingDrawnCard:
                        if (hitCard.Owner == CardOwner.PlayerHand)
                        {
                            hoverColor = CyanHighlight;
                            hint = $"Kliknij, aby WŁOŻYĆ dobraną kartę tutaj, a starą wyrzucić na stos";
                        }
                        else if (hitCard.Owner == CardOwner.Discard)
                        {
                            hoverColor = OrangeHighlight;
                            hint = "Kliknij Odkryty Stos, aby ODRZUCIĆ dobraną kartę";
                        }
                        break;

                    case GamePhase.PlayerHoldingDiscardCard:
                        if (hitCard.Owner == CardOwner.PlayerHand)
                        {
                            hoverColor = CyanHighlight;
                            hint = "Kliknij, aby wymienić tę kartę na kartę wziętą ze stosu";
                        }
                        break;

                    case GamePhase.PlayerAbilityJackSelectOwn:
                        if (hitCard.Owner == CardOwner.PlayerHand)
                        {
                            hoverColor = CyanHighlight;
                            hint = "WALET: Kliknij SWOJĄ kartę do zamiany z Dealerem (bez patrzenia)";
                        }
                        break;

                    case GamePhase.PlayerAbilityJackSelectDealer:
                        if (hitCard.Owner == CardOwner.DealerHand)
                        {
                            hoverColor = OrangeHighlight;
                            hint = "WALET: Kliknij kartę DEALERA, z którą chcesz się zamienić";
                        }
                        break;

                    case GamePhase.PlayerAbilityQueenSelectAny:
                        if (hitCard.Owner == CardOwner.PlayerHand || hitCard.Owner == CardOwner.DealerHand)
                        {
                            hoverColor = CyanHighlight;
                            string whose = hitCard.Owner == CardOwner.PlayerHand ? "SWOJĄ kartę" : "kartę DEALERA";
                            hint = $"DAMA: Kliknij, aby podejrzeć {whose}";
                        }
                        break;

                    case GamePhase.PlayerTurnEnd:
                        if (hitCard.Owner == CardOwner.PlayerHand && CanPlayerAttemptMatchThrow())
                        {
                            hoverColor = OrangeHighlight;
                            hint = $"Twoja karta #{hitCard.HandIndex + 1} — [LPM] Rzuć na stos, jeśli pasuje do {GetTopDiscardCode()}";
                        }
                        break;

                    case GamePhase.DealerTurn:
                        break;
            }

            bool highlightable = !string.IsNullOrEmpty(hint);
            hitCard.SetHover(highlightable, hoverColor);
            _hud?.SetHoverHint(hint);
        }

        private void HandleCardLeftClick(CardEntity card)
        {
            if (_isResolvingAction) return;

            switch (_phase)
            {
                case GamePhase.InitialPeek:
                    if (card.Owner == CardOwner.PlayerHand && !_initialPeekedCards.Contains(card) && _initialPeekedCards.Count < 2)
                    {
                        _initialPeekedCards.Add(card);
                        LiftCardForPeek(card);
                        _audio?.PlayCardFlip();
                        if (_isTutorialActive && _initialPeekedCards.Count == 2)
                        {
                            TriggerTutorialDialogue(DealerDialogueTrigger.TutorialPeekConfirm);
                        }
                        else if (!_initialPeekFirstTriggered)
                        {
                            _initialPeekFirstTriggered = true;
                            TriggerDialogue(DealerDialogueTrigger.InitialPeekFirstCard);
                        }
                        RefreshUI();
                    }
                    else if (card.Owner == CardOwner.DealerHand)
                    {
                        TriggerDialogue(DealerDialogueTrigger.TouchDealerCardsForbidden);
                    }
                    break;

                case GamePhase.PlayerTurnChoose:
                    if (card.Owner == CardOwner.Deck)
                    {
                        StartCoroutine(PlayerDrawFromDeckRoutine());
                    }
                    else if (card.Owner == CardOwner.Discard && card == GetTopDiscard())
                    {
                        StartCoroutine(PlayerTakeFromDiscardRoutine());
                    }
                    else if (card.Owner == CardOwner.PlayerHand && CanPlayerAttemptMatchThrow())
                    {
                        StartCoroutine(ResolvePlayerMatchAttempt(card));
                    }
                    else if (card.Owner == CardOwner.DealerHand)
                    {
                        TriggerDialogue(DealerDialogueTrigger.TouchDealerCardsForbidden);
                    }
                    break;

                case GamePhase.PlayerHoldingDrawnCard:
                    if (card.Owner == CardOwner.PlayerHand)
                    {
                        StartCoroutine(PlayerSwapHeldWithHandRoutine(card));
                    }
                    else if (card.Owner == CardOwner.Discard)
                    {
                        HandleDiscardHeldCard();
                    }
                    break;

                case GamePhase.PlayerHoldingDiscardCard:
                    if (card.Owner == CardOwner.PlayerHand)
                    {
                        StartCoroutine(PlayerSwapHeldWithHandRoutine(card));
                    }
                    break;

                case GamePhase.PlayerAbilityJackSelectOwn:
                    if (card.Owner == CardOwner.PlayerHand)
                    {
                        _jackSelectedOwnCard = card;
                        _jackSelectedOwnCard.SetSelected(true, CyanHighlight);
                        _audio?.PlayCardPlace();
                        _phase = GamePhase.PlayerAbilityJackSelectDealer;
                        RefreshUI();
                    }
                    break;

                case GamePhase.PlayerAbilityJackSelectDealer:
                    if (card.Owner == CardOwner.DealerHand && _jackSelectedOwnCard != null)
                    {
                        StartCoroutine(ExecuteJackSwapRoutine(_jackSelectedOwnCard, card, isPlayerInitiated: true));
                    }
                    break;

                case GamePhase.PlayerAbilityQueenSelectAny:
                    if (card.Owner == CardOwner.PlayerHand || card.Owner == CardOwner.DealerHand)
                    {
                        StartCoroutine(PlayerQueenPeekRoutine(card));
                    }
                    break;

                case GamePhase.PlayerAbilityQueenViewing:
                    HandleConfirmPeekOrCloseQueen();
                    break;

                case GamePhase.PlayerTurnEnd:
                    if (card.Owner == CardOwner.PlayerHand && CanPlayerAttemptMatchThrow())
                    {
                        StartCoroutine(ResolvePlayerMatchAttempt(card));
                    }
                    else if (card.Owner == CardOwner.DealerHand)
                    {
                        TriggerDialogue(DealerDialogueTrigger.TouchDealerCardsForbidden);
                    }
                    break;
            }
        }

        // ==================== INITIAL PEEK ====================

        private void LiftCardForPeek(CardEntity card)
        {
            card.IsFaceUp = true;
            card.SetHover(false);
            card.SetSelected(true, CyanHighlight);
            card.SetLevitating(true);

            Vector3 slotPos = GetHandSlotPosition(_playerHand, card.HandIndex, isPlayer: true);
            Vector3 peekPos = slotPos + Vector3.up * 0.14f;
            Quaternion peekRot = Quaternion.Euler(-48f, 0f, 0f);
            card.MoveTo(peekPos, peekRot, 0.28f, 0.03f);
        }

        private void HandleConfirmPeekOrCloseQueen()
        {
            if (_isResolvingAction) return;

            if (_phase == GamePhase.InitialPeek && _initialPeekedCards.Count == 2)
            {
                StartCoroutine(FinishInitialPeekRoutine());
            }
            else if (_phase == GamePhase.PlayerAbilityQueenViewing && _queenPeekedCard != null)
            {
                StartCoroutine(FinishQueenPeekRoutine());
            }
        }

        private IEnumerator FinishInitialPeekRoutine()
        {
            _isResolvingAction = true;
            foreach (var c in _initialPeekedCards)
            {
                c.IsFaceUp = false;
                c.SetSelected(false);
                c.SetLevitating(false);
            }
            _initialPeekedCards.Clear();

            foreach (var dc in _dealerInitialPeekCards)
            {
                dc.IsFaceUp = false;
                dc.SetLevitating(false);
                dc.FlashHighlight(Color.clear, false);
            }
            _dealerInitialPeekCards.Clear();

            RepositionHand(_playerHand, true, 0.28f);
            RepositionHand(_dealerHand, false, 0.28f);
            _audio?.PlayCardFlip();
            yield return new WaitForSeconds(0.38f);

            // Round begins by flipping the top deck card face-up onto the Discard Pile!
            CardEntity starter = PopFromDeck();
            if (starter != null)
            {
                PushToDiscard(starter, 0.30f);
                _audio?.PlayCardFlip();
                yield return new WaitForSeconds(0.35f);
            }

            _isResolvingAction = false;

            if (_playerStartsThisRound)
            {
                if (IsDealerCheatModeActive)
                    _hud?.ShowToast("Dealer ma ostatnie życie... Nie będzie grał czysto!", new Color(0.55f, 0.10f, 0.14f, 0.96f), 3.2f);
                else
                    _hud?.ShowToast($"Runda {_roundNumber} — Zaczynasz TY!", new Color(0.16f, 0.36f, 0.24f, 0.94f), 2.2f);
                BeginPlayerTurn();
            }
            else
            {
                if (IsDealerCheatModeActive)
                    _hud?.ShowToast($"Runda {_roundNumber} (Zaczyna Dealer) — Ostatnie życie Dealera... Uważaj!", new Color(0.55f, 0.10f, 0.14f, 0.96f), 3.4f);
                else
                    _hud?.ShowToast($"Runda {_roundNumber} — Zaczyna DEALER!", new Color(0.42f, 0.22f, 0.14f, 0.94f), 2.4f);
                _turnCount++;
                StartCoroutine(DealerTurnRoutine());
            }
        }

        // ==================== PLAYER TURN ====================

        private void BeginPlayerTurn()
        {
            _turnCount++;
            _matchThrowLockedThisTurn = false;
            _phase = GamePhase.PlayerTurnChoose;
            RefreshUI();

            if (_isTutorialActive && !_dutchCalled)
            {
                if (_turnCount == 1)
                {
                    CardEntity top = GetTopDiscard();
                    TriggerTutorialDialogue(DealerDialogueTrigger.TutorialMatchThrow, cardName: top != null ? top.Data.GetPolishName() : "7 Karo");
                }
                else if (_turnCount == 2)
                {
                    TriggerTutorialDialogue(DealerDialogueTrigger.TutorialDrawQueen);
                }
                else if (_turnCount == 3)
                {
                    TriggerTutorialDialogue(DealerDialogueTrigger.TutorialDrawJack);
                }
                else if (_turnCount == 4)
                {
                    TriggerTutorialDialogue(DealerDialogueTrigger.TutorialCallDutch);
                }
            }
        }

        private IEnumerator PlayerDrawFromDeckRoutine()
        {
            _isResolvingAction = true;

            EnsureDeckHasCards();
            CardEntity drawn;
            if (_isTutorialActive)
            {
                _tutorialPlayerDrawCount++;
                if (_tutorialPlayerDrawCount == 1)
                    drawn = PopTutorialSpecificCard(CardRank.Two, CardSuit.Clubs);
                else if (_tutorialPlayerDrawCount == 2)
                    drawn = PopTutorialSpecificCard(CardRank.Queen, CardSuit.Hearts);
                else if (_tutorialPlayerDrawCount == 3)
                    drawn = PopTutorialSpecificCard(CardRank.Jack, CardSuit.Diamonds);
                else
                    drawn = PopFromDeck();
            }
            else
            {
                drawn = PopFromDeck();
            }

            if (drawn == null)
            {
                _isResolvingAction = false;
                yield break;
            }

            _heldCard = drawn;
            _heldFromDiscard = false;
            _heldCard.Owner = CardOwner.HeldByPlayer;
            _heldCard.IsFaceUp = true;
            _heldCard.SetLevitating(true);

            Vector3 holdPos = _deckOrigin + Vector3.up * 0.22f;
            Quaternion holdRot = Quaternion.Euler(-50f, 0f, 0f);
            _heldCard.MoveTo(holdPos, holdRot, 0.26f, 0.05f);
            _audio?.PlayCardPickup();

            yield return new WaitForSeconds(0.26f);

            _isResolvingAction = false;
            _phase = GamePhase.PlayerHoldingDrawnCard;
            RefreshUI();

            if (_isTutorialActive)
            {
                if (_heldCard.Data.Rank == CardRank.Queen)
                    TriggerTutorialDialogue(DealerDialogueTrigger.TutorialQueenHolding, cardName: _heldCard.Data.GetPolishName());
                else if (_heldCard.Data.Rank == CardRank.Jack)
                    TriggerTutorialDialogue(DealerDialogueTrigger.TutorialJackHolding, cardName: _heldCard.Data.GetPolishName());
                else if (_tutorialPlayerDrawCount == 1)
                    TriggerTutorialDialogue(DealerDialogueTrigger.TutorialSwapLowCard, cardName: _heldCard.Data.GetPolishName());
            }
        }

        private IEnumerator PlayerTakeFromDiscardRoutine()
        {
            if (_playerHand.Count == 0 || _discardPile.Count == 0) yield break;

            _isResolvingAction = true;

            CardEntity top = PopFromDiscard();
            _heldCard = top;
            _heldFromDiscard = true;
            _heldCard.Owner = CardOwner.HeldByPlayer;
            _heldCard.IsFaceUp = true;
            _heldCard.SetLevitating(true);

            Vector3 holdPos = _discardOrigin + Vector3.up * 0.22f;
            Quaternion holdRot = Quaternion.Euler(-50f, 0f, 0f);
            _heldCard.MoveTo(holdPos, holdRot, 0.26f, 0.05f);
            _audio?.PlayCardPickup();

            yield return new WaitForSeconds(0.26f);

            _isResolvingAction = false;
            _phase = GamePhase.PlayerHoldingDiscardCard;
            RefreshUI();

            if (_isTutorialActive)
            {
                TriggerTutorialDialogue(DealerDialogueTrigger.TutorialTakeFromDiscard,
                    cardName: top.Data.GetPolishName());
                yield break;
            }

            int takenVal = top.Data.GetDutchValue();
            TriggerDialogue(
                takenVal <= 2 ? DealerDialogueTrigger.PlayerTakeLowFromDiscard : DealerDialogueTrigger.PlayerTakeFromDiscard,
                cardName: top.Data.GetPolishName()
            );
        }

        private void HandleDiscardHeldCard()
        {
            if (_isResolvingAction || _heldCard == null) return;
            if (_phase != GamePhase.PlayerHoldingDrawnCard) return;

            StartCoroutine(PlayerDiscardHeldRoutine());
        }

        private IEnumerator PlayerDiscardHeldRoutine()
        {
            _isResolvingAction = true;
            CardEntity discarded = _heldCard;
            _heldCard = null;

            PushToDiscard(discarded, 0.26f);
            _audio?.PlayCardPlace();
            yield return new WaitForSeconds(0.32f);

            _isResolvingAction = false;

            // Check special privileges (Jack, Queen, Ace)
            if (TryStartPlayerSpecialAbility(discarded, fromMatchThrow: false))
                yield break;

            int val = discarded.Data.GetDutchValue();
            if (val <= 2)
                TriggerDialogue(DealerDialogueTrigger.PlayerDiscardDrawnLow, cardName: discarded.Data.GetPolishName());
            else if (val >= 10)
                TriggerDialogue(DealerDialogueTrigger.PlayerDiscardDrawnHigh, cardName: discarded.Data.GetPolishName());
            else
                TriggerDialogue(DealerDialogueTrigger.PlayerDiscardDrawnCard, cardName: discarded.Data.GetPolishName());

            EnterPlayerTurnEnd();
        }

        private IEnumerator PlayerSwapHeldWithHandRoutine(CardEntity targetHandCard)
        {
            _isResolvingAction = true;

            int idx = _playerHand.IndexOf(targetHandCard);
            if (idx < 0 || _heldCard == null)
            {
                _isResolvingAction = false;
                yield break;
            }

            CardEntity incoming = _heldCard;
            _heldCard = null;

            // Replace card in hand (incoming goes face-down into hand; old card flips face-up to discard!)
            _playerHand[idx] = incoming;
            incoming.Owner = CardOwner.PlayerHand;
            incoming.IsFaceUp = false;
            if (_heldFromDiscard)
                _dealerAI.NotePlayerPublicCard(incoming);
            else
                _dealerAI.NotePlayerSwappedIn(incoming);
            _dealerAI.ForgetCard(targetHandCard);

            RepositionHand(_playerHand, true, 0.28f);
            PushToDiscard(targetHandCard, 0.28f);
            _audio?.PlayCardPlace();

            yield return new WaitForSeconds(0.36f);

            _isResolvingAction = false;

            // Check if the discarded old card triggers a special ability!
            if (TryStartPlayerSpecialAbility(targetHandCard, fromMatchThrow: false))
                yield break;

            int oldVal = targetHandCard.Data.GetDutchValue();
            if (oldVal <= 1)
                TriggerDialogue(DealerDialogueTrigger.PlayerSwapDiscardGoodCard, cardName: targetHandCard.Data.GetPolishName());
            else if (oldVal >= 11)
                TriggerDialogue(DealerDialogueTrigger.PlayerSwapDiscardHighCard, cardName: targetHandCard.Data.GetPolishName());

            EnterPlayerTurnEnd();
        }

        private void EnterPlayerTurnEnd()
        {
            _phase = GamePhase.PlayerTurnEnd;
            RefreshUI();

            if (_isTutorialActive && _turnCount == 1)
                TriggerTutorialDialogue(DealerDialogueTrigger.TutorialEndFirstTurn);
        }

        private void HandlePlayerEndTurn()
        {
            if (_isResolvingAction || _phase != GamePhase.PlayerTurnEnd) return;
            _phase = GamePhase.Animating;
            RefreshUI();
            StartCoroutine(CommitPlayerTurnEndRoutine());
        }

        private IEnumerator CommitPlayerTurnEndRoutine()
        {
            if (_dutchCalled && !_dutchCalledByPlayer && _finalTurnPending)
            {
                StartCoroutine(ResolveRoundOverRoutine());
                yield break;
            }

            yield return StartCoroutine(CheckDealerOpportunisticMatch());
            EndPlayerTurn();
        }

        private void EndPlayerTurn()
        {
            if (_dutchCalled && !_dutchCalledByPlayer && _finalTurnPending)
            {
                // Player just finished their 1 final turn after Dealer called Dutch!
                StartCoroutine(ResolveRoundOverRoutine());
                return;
            }

            StartCoroutine(DealerTurnRoutine());
        }

        // ==================== MATCHING DISCARD & PENALTY ====================

        private bool CanPlayerAttemptMatchThrow()
        {
            if (_isResolvingAction || _matchThrowLockedThisTurn) return false;
            if (_discardPile.Count == 0 || _playerHand.Count == 0) return false;
            // Matching discard is allowed ONLY during the Player's turn: before drawing and/or before ending turn
            return _phase == GamePhase.PlayerTurnChoose || _phase == GamePhase.PlayerTurnEnd;
        }

        private IEnumerator ResolvePlayerMatchAttempt(CardEntity card)
        {
            if (_isResolvingAction || _discardPile.Count == 0 || !_playerHand.Contains(card))
                yield break;

            _isResolvingAction = true;
            GamePhase previousPhase = _phase;
            CardEntity topDiscard = GetTopDiscard();

            // Lift card over discard pile face-up so both player & table see it
            card.SetHover(false);
            card.IsFaceUp = true;
            Vector3 revealPos = GetDiscardSlotPosition(_discardPile.Count) + Vector3.up * 0.14f;
            card.MoveTo(revealPos, CardEntity.GetFlatRotation(true, 0f), 0.22f, 0.08f);
            _audio?.PlayCardFlip();

            yield return new WaitForSeconds(0.32f);

            if (topDiscard != null && card.Data.Rank == topDiscard.Data.Rank)
            {
                // MATCH SUCCESS!
                _playerHand.Remove(card);
                _dealerAI.ForgetCard(card);
                PushToDiscard(card, 0.18f);
                RepositionHand(_playerHand, true, 0.25f);
                _audio?.PlayAbility();
                _hud?.ShowToast($"TRAFIONE! Odrzucono pasującą kartę ({card.Data.GetPolishName()})!", new Color(0.14f, 0.45f, 0.24f, 0.95f), 2.8f);

                yield return new WaitForSeconds(0.28f);
                _isResolvingAction = false;

                // Trigger special privilege if J, Q, or A!
                if (TryStartPlayerSpecialAbility(card, fromMatchThrow: true, resumePhase: previousPhase))
                    yield break;

                if (_isTutorialActive && !_tutorialMatchDone)
                {
                    _tutorialMatchDone = true;
                    TriggerTutorialDialogue(DealerDialogueTrigger.TutorialMatchSuccess, cardName: card.Data.GetPolishName());
                }
                else if (_playerHand.Count <= 1)
                    TriggerDialogue(DealerDialogueTrigger.PlayerMatchDownToLowCards, cardName: card.Data.GetPolishName());
                else
                    TriggerDialogue(DealerDialogueTrigger.PlayerMatchSuccess, cardName: card.Data.GetPolishName());

                RefreshUI();
            }
            else
            {
                // WRONG MEMORY -> PENALTY! Return card face-down + add top card from Draw Deck (up to MaxHandSize = 7)
                bool alreadyAtLimit = _playerHand.Count >= MaxHandSize;
                bool willReachLimit = (_playerHand.Count + 1) >= MaxHandSize;

                card.FlashHighlight(RedHighlight, true);
                _audio?.PlayPenalty();
                _fpCamera?.TriggerShake(0.022f);

                TriggerDialogue(
                    (alreadyAtLimit || willReachLimit)
                        ? DealerDialogueTrigger.PlayerMatchFailHandLimit
                        : DealerDialogueTrigger.PlayerMatchFail,
                    cardName: card.Data.GetPolishName()
                );

                string penaltyMsg;
                if (alreadyAtLimit)
                    penaltyMsg = $"PUDŁO! To było {card.Data.GetPolishName()} — masz już limit {MaxHandSize} kart! Koniec rzucania w tej turze.";
                else if (willReachLimit)
                    penaltyMsg = $"PUDŁO! To było {card.Data.GetPolishName()} — dostajesz {MaxHandSize}. kartę (limit!) i nie możesz już odrzucać w tej turze.";
                else
                    penaltyMsg = $"PUDŁO! To było {card.Data.GetPolishName()} — KARA +1 karta ze stosu!";

                _hud?.ShowToast(penaltyMsg, new Color(0.68f, 0.12f, 0.14f, 0.96f), 3.6f);

                yield return new WaitForSeconds(0.75f);

                card.FlashHighlight(Color.clear, false);
                card.IsFaceUp = false;
                _audio?.PlayCardFlip();
                // Since this card was publicly revealed during the failed match, attentive AI remembers it
                _dealerAI.NotePlayerPublicCard(card);

                // Add penalty card from Deck only if strictly under MaxHandSize (7)
                if (!alreadyAtLimit)
                {
                    EnsureDeckHasCards();
                    CardEntity penaltyCard = PopFromDeck();
                    if (penaltyCard != null)
                    {
                        penaltyCard.Owner = CardOwner.PlayerHand;
                        penaltyCard.IsFaceUp = false;
                        _playerHand.Add(penaltyCard);
                        _audio?.PlayCardPlace();
                    }
                }

                // If the player just drew their 7th card via a wrong discard (or was already at 7), lock further match throws this turn!
                if (_playerHand.Count >= MaxHandSize)
                {
                    _matchThrowLockedThisTurn = true;
                }

                RepositionHand(_playerHand, true, 0.30f);
                yield return new WaitForSeconds(0.32f);

                _isResolvingAction = false;
                RefreshUI();
            }
        }

        // ==================== SPECIAL PRIVILEGES (JACK, QUEEN, ACE) ====================

        private bool TryStartPlayerSpecialAbility(CardEntity discardedCard, bool fromMatchThrow, GamePhase resumePhase = GamePhase.DealerTurn)
        {
            if (discardedCard == null || !discardedCard.Data.HasSpecialAbility)
                return false;

            _pendingAbilityFromMatch = fromMatchThrow;
            _phaseBeforeMatchAbility = resumePhase;

            switch (discardedCard.Data.Rank)
            {
                case CardRank.Jack:
                    if (_playerHand.Count == 0 || _dealerHand.Count == 0)
                        return false;
                    _audio?.PlayAbility();
                    _jackSelectedOwnCard = null;
                    _phase = GamePhase.PlayerAbilityJackSelectOwn;
                    _hud?.ShowToast("PRZYWILEJ WALETA! Zamień swoją kartę z kartą Dealera bez patrzenia.", new Color(0.18f, 0.32f, 0.56f, 0.95f), 3.4f);
                    if (_isTutorialActive)
                        TriggerTutorialDialogue(DealerDialogueTrigger.TutorialJackSelect);
                    else
                        TriggerDialogue(DealerDialogueTrigger.PlayerAbilityJackStart);
                    RefreshUI();
                    return true;

                case CardRank.Queen:
                    if (_playerHand.Count == 0 && _dealerHand.Count == 0)
                        return false;
                    _audio?.PlayAbility();
                    _phase = GamePhase.PlayerAbilityQueenSelectAny;
                    _hud?.ShowToast("PRZYWILEJ DAMY! Kliknij dowolną kartę na stole, aby ją podejrzeć.", new Color(0.48f, 0.18f, 0.44f, 0.95f), 3.4f);
                    if (_isTutorialActive)
                        TriggerTutorialDialogue(DealerDialogueTrigger.TutorialQueenSelect);
                    RefreshUI();
                    return true;
            }

            return false;
        }

        private void HandleSkipAbility()
        {
            if (_isResolvingAction) return;

            if (_jackSelectedOwnCard != null)
            {
                _jackSelectedOwnCard.SetSelected(false);
                _jackSelectedOwnCard = null;
            }

            TriggerDialogue(DealerDialogueTrigger.PlayerAbilitySkipped);
            FinishPlayerAbility();
        }

        private void FinishPlayerAbility()
        {
            if (_pendingAbilityFromMatch)
            {
                _pendingAbilityFromMatch = false;
                _phase = _phaseBeforeMatchAbility;
                RefreshUI();
            }
            else
            {
                // Return to PlayerTurnEnd so player can still drop matching cards and explicitly confirm end of turn
                EnterPlayerTurnEnd();
            }
        }

        private IEnumerator ExecuteJackSwapRoutine(CardEntity playerCard, CardEntity dealerCard, bool isPlayerInitiated)
        {
            _isResolvingAction = true;

            playerCard.SetSelected(false);
            playerCard.FlashHighlight(CyanHighlight, true);
            dealerCard.FlashHighlight(OrangeHighlight, true);
            _jackSelectedOwnCard = null;

            int pIdx = _playerHand.IndexOf(playerCard);
            int dIdx = _dealerHand.IndexOf(dealerCard);

            if (pIdx >= 0 && dIdx >= 0)
            {
                bool dealerKnewStolenLow = !isPlayerInitiated &&
                                           _dealerAI.KnowsCard(playerCard) &&
                                           playerCard.Data.GetDutchValue() <= 3;

                // Swap ownership WITHOUT flipping them!
                _playerHand[pIdx] = dealerCard;
                _dealerHand[dIdx] = playerCard;

                dealerCard.Owner = CardOwner.PlayerHand;
                playerCard.Owner = CardOwner.DealerHand;
                dealerCard.IsFaceUp = false;
                playerCard.IsFaceUp = false;

                // Update Dealer memory: if Player initiated, Dealer doesn't know what it received unless it already knew that player card!
                if (isPlayerInitiated)
                {
                    _dealerAI.ForgetCard(dealerCard);

                    int gaveVal = playerCard.Data.GetDutchValue();
                    int gotVal = dealerCard.Data.GetDutchValue();
                    if (gaveVal <= 2 && gotVal >= 9)
                        TriggerDialogue(DealerDialogueTrigger.PlayerAbilityJackBadTrade);
                    else if (gotVal <= 2)
                        TriggerDialogue(DealerDialogueTrigger.PlayerAbilityJackStoleGood);
                    else
                        TriggerDialogue(DealerDialogueTrigger.PlayerAbilityJackAfterSwap);
                }
                else
                {
                    TriggerDialogue(dealerKnewStolenLow
                        ? DealerDialogueTrigger.DealerAbilityJackStealKnown
                        : DealerDialogueTrigger.DealerAbilityJack);
                }

                _audio?.PlayCardSlide();
                if (!isPlayerInitiated)
                    _dealerVisual?.PlayCheatGrabCards(playerCard.transform.position, dealerCard.transform.position, 0.42f);
                RepositionHand(_playerHand, true, 0.44f);
                RepositionHand(_dealerHand, false, 0.44f);

                _hud?.ShowToast(
                    isPlayerInitiated
                        ? "WALET! Zamieniono karty z Dealerem (bez patrzenia)!"
                        : "DEALER UŻYWA WALETA! Zamienił swoją kartę z Twoją!",
                    new Color(0.18f, 0.32f, 0.56f, 0.95f),
                    3.0f
                );

                yield return new WaitForSeconds(0.60f);
            }

            playerCard.FlashHighlight(Color.clear, false);
            dealerCard.FlashHighlight(Color.clear, false);
            _isResolvingAction = false;

            if (isPlayerInitiated)
                FinishPlayerAbility();
        }

        private IEnumerator PlayerQueenPeekRoutine(CardEntity targetCard)
        {
            _isResolvingAction = true;
            _queenPeekedCard = targetCard;
            _queenSavedPos = targetCard.transform.position;
            _queenSavedRot = targetCard.transform.rotation;

            bool isPlayerCard = targetCard.Owner == CardOwner.PlayerHand;
            List<CardEntity> ownerHand = isPlayerCard ? _playerHand : _dealerHand;
            int idx = ownerHand.IndexOf(targetCard);
            Vector3 slotPos = idx >= 0
                ? GetHandSlotPosition(ownerHand, idx, isPlayerCard)
                : targetCard.transform.position;

            targetCard.SetHover(false);
            targetCard.SetSelected(true, CyanHighlight);
            targetCard.SetLevitating(true);
            targetCard.IsFaceUp = true;

            // Levitate directly above the card's own slot on the table, tilted toward the player
            Vector3 peekPos = slotPos + Vector3.up * (isPlayerCard ? 0.14f : 0.17f);
            Quaternion peekRot = Quaternion.Euler(isPlayerCard ? -48f : -56f, 0f, 0f);
            targetCard.MoveTo(peekPos, peekRot, 0.28f, 0.03f);
            _audio?.PlayCardFlip();

            yield return new WaitForSeconds(0.28f);
            _isResolvingAction = false;
            _phase = GamePhase.PlayerAbilityQueenViewing;
            RefreshUI();

            TriggerDialogue(isPlayerCard
                ? DealerDialogueTrigger.PlayerAbilityQueenPeekOwn
                : DealerDialogueTrigger.PlayerAbilityQueenPeekDealer);
        }

        private IEnumerator FinishQueenPeekRoutine()
        {
            _isResolvingAction = true;
            if (_queenPeekedCard != null)
            {
                _queenPeekedCard.IsFaceUp = false;
                _queenPeekedCard.SetSelected(false);
                _queenPeekedCard.SetLevitating(false);
                _queenPeekedCard = null;
            }

            RepositionHand(_playerHand, true, 0.28f);
            RepositionHand(_dealerHand, false, 0.28f);
            _audio?.PlayCardFlip();

            yield return new WaitForSeconds(0.32f);
            _isResolvingAction = false;
            FinishPlayerAbility();
        }

        // ==================== CALLING "DUTCH!" ====================

        private bool CanPlayerCallDutch()
        {
            return !_isResolvingAction && !_dutchCalled && _phase == GamePhase.PlayerTurnChoose;
        }

        private void HandlePlayerCallDutch()
        {
            if (!CanPlayerCallDutch()) return;

            _dutchCalled = true;
            _dutchCalledByPlayer = true;
            _finalTurnPending = true;

            _dutchBell?.Ring();
            _audio?.PlayDutchBell();
            _fpCamera?.TriggerShake(0.014f);

            _hud?.SetDutchBanner(true, "OGŁOSIŁEŚ DUTCH!  Dealer ma ostatnią turę...");
            _hud?.ShowToast("DUTCH! Pomijasz turę — Dealer ma jeszcze jedną ostatnią turę!", new Color(0.72f, 0.16f, 0.20f, 0.96f), 3.6f);

            if (_isTutorialActive)
            {
                TriggerTutorialDialogue(DealerDialogueTrigger.TutorialDutchCalled);
            }
            else
            {
                TriggerDialogue(
                    _turnCount <= 2 ? DealerDialogueTrigger.PlayerCallDutchEarly : DealerDialogueTrigger.PlayerCallDutch,
                    force: true
                );
            }

            StartCoroutine(DealerTurnRoutine());
        }

        // ==================== DEALER AI TURN ====================

        private bool IsPlayerInAbilityPhase()
        {
            return _phase == GamePhase.PlayerAbilityJackSelectOwn ||
                   _phase == GamePhase.PlayerAbilityJackSelectDealer ||
                   _phase == GamePhase.PlayerAbilityQueenSelectAny ||
                   _phase == GamePhase.PlayerAbilityQueenViewing;
        }

        private IEnumerator CheckDealerOpportunisticMatch(bool isAfterOwnTurn = false)
        {
            if (_discardPile.Count == 0 || _dealerHand.Count == 0) yield break;

            int maxMatches = _dealerAI.GetMaxMatchesPerWindow();
            int done = 0;

            while (done < maxMatches && _discardPile.Count > 0 && _dealerHand.Count > 0)
            {
                // Brief natural reaction pause before dropping a match
                yield return new WaitForSeconds(done == 0 ? 0.35f : 0.45f);
                while (_isResolvingAction || IsPlayerInAbilityPhase())
                {
                    yield return null;
                }

                if (_discardPile.Count == 0 || _dealerHand.Count == 0) yield break;

                CardEntity top = GetTopDiscard();
                CardEntity match = _dealerAI.FindKnownMatchingCard(_dealerHand, top.Data.Rank, isAfterOwnTurn);
                if (match == null)
                    yield break;

                done++;
                _isResolvingAction = true;
                Vector3 matchStartPos = match.transform.position;
                Vector3 matchDiscardPos = GetDiscardSlotPosition(_discardPile.Count);
                _dealerVisual?.PlayGrabCardAndDiscard(matchStartPos, matchDiscardPos, match.transform, grabDuration: 0.16f, carryDuration: 0.28f);
                yield return new WaitForSeconds(0.15f);

                _dealerHand.Remove(match);
                _dealerAI.ForgetCard(match);
                PushToDiscard(match, 0.28f);
                RepositionHand(_dealerHand, false, 0.25f);
                _audio?.PlayCardPlace();
                _hud?.ShowToast($"DEALER RZUCIŁ PASUJĄCĄ KARTĘ ({match.Data.GetPolishName()})!", new Color(0.55f, 0.28f, 0.12f, 0.95f), 2.8f);

                if (done >= 2)
                    TriggerDialogue(DealerDialogueTrigger.DealerMatchChain, cardName: match.Data.GetPolishName());
                else if (_dealerHand.Count <= 1)
                    TriggerDialogue(DealerDialogueTrigger.DealerLowCardCount, cardName: match.Data.GetPolishName());
                else if (!match.Data.HasSpecialAbility)
                    TriggerDialogue(DealerDialogueTrigger.DealerOpportunisticMatch, cardName: match.Data.GetPolishName());

                yield return new WaitForSeconds(0.55f);
                _isResolvingAction = false;

                yield return StartCoroutine(ResolveDealerSpecialAbilityRoutine(match));
            }
        }

        private IEnumerator DealerTurnRoutine()
        {
            _phase = GamePhase.DealerTurn;
            RefreshUI();

            if (_isTutorialActive && !_tutorialDealerTurnExplained && !_dutchCalled)
            {
                _tutorialDealerTurnExplained = true;
                TriggerTutorialDialogue(DealerDialogueTrigger.TutorialDealerTurn);
            }

            _dealerAI.OnDealerTurnStart(_dealerHand);

            yield return new WaitForSeconds(0.70f);

            // Wait if player is mid-match throw or resolving a match-triggered ability!
            while (_isResolvingAction || IsPlayerInAbilityPhase()) yield return null;

            // 0. DESPERATE DEALER CHEAT (once per round when Dealer has 1 life and Player has >1 life; NEVER during Dutch or Tutorial!)
            if (IsDealerCheatModeActive && !_dutchCalled && !_dealerCheatedThisRound && _turnCount >= 2)
            {
                if (_turnCount >= 3 || Random.value < 0.72f)
                {
                    yield return StartCoroutine(ExecuteDealerBrazenCheatRoutine());
                }
            }

            // 1. Check if Dealer wants to call "Dutch!" (disabled during Tutorial so the player learns to call Dutch!)
            if (!_isTutorialActive && !_dutchCalled && _dealerAI.ShouldCallDutch(_dealerHand, _playerHand, _turnCount))
            {
                _dutchCalled = true;
                _dutchCalledByPlayer = false;
                _finalTurnPending = true;

                Vector3 bellPos = _dutchBell != null ? _dutchBell.transform.position : new Vector3(-0.66f, 0.78f, -0.18f);
                _dealerVisual?.PlayRingBellAt(bellPos);
                yield return new WaitForSeconds(0.22f);
                _dutchBell?.Ring();
                _audio?.PlayDutchBell();
                _fpCamera?.TriggerShake(0.016f);

                _hud?.SetDutchBanner(true, "DEALER OGŁOSIŁ DUTCH!  Masz ostatnią turę!");
                _hud?.ShowToast("DEALER OGŁASZA DUTCH! Masz jedną ostatnią turę!", new Color(0.72f, 0.16f, 0.20f, 0.96f), 3.8f);
                TriggerDialogue(DealerDialogueTrigger.DealerCallDutch, force: true);

                yield return new WaitForSeconds(1.1f);
                BeginPlayerTurn();
                yield break;
            }

            // 2. Decide: take top Discard card OR draw from Draw Deck
            bool takeDiscard = _discardPile.Count > 0 && _dealerHand.Count > 0 &&
                               _dealerAI.ShouldTakeDiscard(_dealerHand, GetTopDiscard().Data);

            CardEntity dealerHeld;
            if (takeDiscard)
            {
                dealerHeld = PopFromDiscard();
                Vector3 takeFromPos = dealerHeld.transform.position;
                Vector3 holdPos = new Vector3(0f, _tableTopY + 0.18f, 0.42f);
                _dealerVisual?.PlayDrawCardFromTable(takeFromPos, holdPos, dealerHeld.transform, reachDuration: 0.20f, liftDuration: 0.28f, holdDuration: 0.90f);
                yield return new WaitForSeconds(0.18f);

                dealerHeld.Owner = CardOwner.HeldByDealer;
                dealerHeld.IsFaceUp = true;
                dealerHeld.MoveTo(holdPos, Quaternion.Euler(-38f, 0f, 0f), 0.28f, 0.06f);
                _audio?.PlayCardPickup();
                _hud?.ShowToast($"Dealer pobiera ze stosu: {dealerHeld.Data.GetPolishName()}", null, 2.4f);
                TriggerDialogue(DealerDialogueTrigger.DealerTakeFromDiscard, cardName: dealerHeld.Data.GetPolishName());
            }
            else
            {
                EnsureDeckHasCards();
                dealerHeld = PopFromDeck();
                if (dealerHeld == null)
                {
                    FinishDealerTurn();
                    yield break;
                }
                Vector3 deckFromPos = dealerHeld.transform.position;
                Vector3 holdPos = new Vector3(0f, _tableTopY + 0.18f, 0.56f);
                _dealerVisual?.PlayDrawCardFromTable(deckFromPos, holdPos, dealerHeld.transform, reachDuration: 0.20f, liftDuration: 0.28f, holdDuration: 0.90f);
                yield return new WaitForSeconds(0.18f);

                dealerHeld.Owner = CardOwner.HeldByDealer;
                dealerHeld.IsFaceUp = false;
                // Dealer peeks at drawn card: front faces Dealer (+Z), back faces Player (-Z)
                dealerHeld.MoveTo(holdPos, Quaternion.Euler(52f, 0f, 0f), 0.28f, 0.06f);
                _audio?.PlayCardPickup();
            }

            yield return new WaitForSeconds(0.75f);
            while (_isResolvingAction || IsPlayerInAbilityPhase()) yield return null;

            // 3. Decide: swap into Dealer's hand OR discard directly
            int swapSlot = _dealerAI.ChooseSwapSlot(_dealerHand, dealerHeld.Data, mustSwap: takeDiscard);

            CardEntity discardedByDealer;
            if (swapSlot >= 0 && swapSlot < _dealerHand.Count)
            {
                CardEntity oldCard = _dealerHand[swapSlot];
                Vector3 oldSlotPos = oldCard.transform.position;
                Vector3 discardDestPos = GetDiscardSlotPosition(_discardPile.Count);

                _dealerHand[swapSlot] = dealerHeld;
                dealerHeld.Owner = CardOwner.DealerHand;
                dealerHeld.IsFaceUp = false;

                _dealerAI.ForgetCard(oldCard);
                _dealerAI.MemorizeCard(dealerHeld);

                // Beat 1: Hand carries held card directly onto the chosen Dealer hand slot
                Vector3 newSlotPos = GetHandSlotPosition(_dealerHand, swapSlot, false);
                _dealerVisual?.PlayPlaceCardAt(newSlotPos, dealerHeld.transform, moveDuration: 0.26f, settleDuration: 0.04f, useLastDrawnHand: true);
                RepositionHand(_dealerHand, false, 0.26f);
                _audio?.PlayCardSlide();
                yield return new WaitForSeconds(0.24f);

                // Beat 2: Hand grabs oldCard from that exact slot and sweeps it straight onto the Discard Pile!
                _dealerVisual?.PlayGrabCardAndDiscard(oldSlotPos, discardDestPos, oldCard.transform, grabDuration: 0.12f, carryDuration: 0.28f);
                yield return new WaitForSeconds(0.10f);
                PushToDiscard(oldCard, 0.28f);
                _audio?.PlayCardPlace();
                discardedByDealer = oldCard;
                _hud?.ShowToast($"Dealer wymienił kartę i odrzucił: {oldCard.Data.GetPolishName()}", null, 2.5f);
            }
            else
            {
                Vector3 discardDestPos = GetDiscardSlotPosition(_discardPile.Count);
                _dealerVisual?.PlayPlaceCardAt(discardDestPos, dealerHeld.transform, moveDuration: 0.28f, settleDuration: 0.10f, useLastDrawnHand: true);
                PushToDiscard(dealerHeld, 0.28f);
                _audio?.PlayCardPlace();
                discardedByDealer = dealerHeld;
                _hud?.ShowToast($"Dealer odrzucił dobraną kartę: {dealerHeld.Data.GetPolishName()}", null, 2.5f);
            }

            yield return new WaitForSeconds(0.65f);
            while (_isResolvingAction || IsPlayerInAbilityPhase()) yield return null;

            // 4. Resolve Dealer special privilege if J or Q was discarded!
            yield return StartCoroutine(ResolveDealerSpecialAbilityRoutine(discardedByDealer));

            // 5. Chain matching discard(s) onto Dealer's own discard if difficulty supports it!
            if (_dealerAI.CanChainMatchesAfterOwnTurn())
                yield return StartCoroutine(CheckDealerOpportunisticMatch(isAfterOwnTurn: true));

            yield return new WaitForSeconds(0.40f);
            while (_isResolvingAction || IsPlayerInAbilityPhase()) yield return null;

            FinishDealerTurn();
        }

        private IEnumerator ResolveDealerSpecialAbilityRoutine(CardEntity discardedCard)
        {
            if (discardedCard == null || !discardedCard.Data.HasSpecialAbility)
                yield break;

            switch (discardedCard.Data.Rank)
            {
                case CardRank.Jack:
                    if (_dealerAI.ChooseJackSwap(_dealerHand, _playerHand, out CardEntity dCard, out CardEntity pCard))
                    {
                        yield return StartCoroutine(ExecuteJackSwapRoutine(pCard, dCard, isPlayerInitiated: false));
                    }
                    break;

                case CardRank.Queen:
                    CardEntity target = _dealerAI.ChooseQueenPeekTarget(_dealerHand, _playerHand);
                    if (target != null)
                    {
                        _isResolvingAction = true;
                        _audio?.PlayAbility();
                        _dealerAI.MemorizeCard(target);
                        target.FlashHighlight(OrangeHighlight, true);
                        Vector3 liftPos = target.transform.position + Vector3.up * 0.12f;
                        Quaternion tiltToDealer = Quaternion.Euler(50f, 0f, 0f);
                        _dealerVisual?.PlayTouchTablePoint(target.transform.position, reachDuration: 0.20f, holdDuration: 0.85f, trackedCard: target.transform);
                        target.MoveTo(liftPos, tiltToDealer, 0.28f, 0.04f);
                        _audio?.PlayCardPickup();

                        string whose = target.Owner == CardOwner.DealerHand ? "swoją kartę" : "TWOJĄ kartę";
                        _hud?.ShowToast($"DEALER UŻYWA DAMY! Podgląda {whose}...", new Color(0.48f, 0.18f, 0.44f, 0.95f), 2.8f);
                        TriggerDialogue(target.Owner == CardOwner.DealerHand
                            ? DealerDialogueTrigger.DealerAbilityQueenOwn
                            : DealerDialogueTrigger.DealerAbilityQueenPlayer);

                        yield return new WaitForSeconds(0.95f);

                        target.FlashHighlight(Color.clear, false);
                        RepositionHand(_playerHand, true, 0.25f);
                        RepositionHand(_dealerHand, false, 0.25f);
                        _audio?.PlayCardFlip();
                        yield return new WaitForSeconds(0.32f);
                        _isResolvingAction = false;
                    }
                    break;
            }
        }

        private void RestoreLampLighting()
        {
            if (_tableSpotLight != null)
            {
                _tableSpotLight.color = _spotNormalColor;
                _tableSpotLight.intensity = _spotNormalIntensity;
            }
        }

        private IEnumerator WaitForDialogueTypingToFinish(float postTypePause = 0.2f)
        {
            // Wait a frame so any just-triggered dialogue starts its typewriter coroutine
            yield return null;

            // A multi-page dialogue may take longer than ten seconds. Its internal reading
            // pauses still count as unfinished, so gameplay cannot overtake later pages.
            while (_dialogue != null && _dialogue.IsTypingOrQueued)
            {
                yield return null;
            }

            if (postTypePause > 0f)
                yield return new WaitForSeconds(postTypePause);
        }

        private IEnumerator FlickerLampCrimsonRoutine()
        {
            if (_tableSpotLight == null) yield break;
            Color crimsonLight = new Color(1.0f, 0.22f, 0.18f, 1f);

            _tableSpotLight.intensity = 0.25f;
            yield return new WaitForSeconds(0.08f);
            _tableSpotLight.color = crimsonLight;
            _tableSpotLight.intensity = _spotNormalIntensity * 1.45f;
            yield return new WaitForSeconds(0.11f);
            _tableSpotLight.intensity = 0.15f;
            yield return new WaitForSeconds(0.08f);
            _tableSpotLight.color = crimsonLight;
            _tableSpotLight.intensity = _spotNormalIntensity * 1.25f;
        }

        /// <summary>
        /// Shameless, open once-per-round cheat when Dealer is on its last life (1) while Player has >1 life.
        /// Never runs during Dutch! Always respects MaxHandSize = 5.
        /// Reveals the cheat through Dealer's dialogue FIRST, then executes the physical card manipulation after the dialogue finishes typing:
        ///   1) Brazen Swap: steals Player's actual lowest card and shoves Dealer's worst card onto Player (no Jack!).
        ///   2) Sleeve Dig: shoves Dealer's worst card into the bottom of the Deck and pulls the lowest card in the Deck!
        ///   3) Illegal Dump + Hand Scramble: brazenly tosses Dealer's worst card onto Discard without matching and scrambles 2 Player cards!
        /// </summary>
        private IEnumerator ExecuteDealerBrazenCheatRoutine()
        {
            if (_dealerHand.Count == 0) yield break;

            _dealerCheatedThisRound = true;
            _dealerCheatedEverInMatch = true;
            _isResolvingAction = true;

            // Find Dealer's actual worst card & Player's actual best (lowest) card (Dealer is brazenly cheating!)
            CardEntity dealerWorst = null;
            int dealerWorstVal = -1;
            for (int i = 0; i < _dealerHand.Count; i++)
            {
                int v = _dealerHand[i].Data.GetDutchValue();
                if (v > dealerWorstVal)
                {
                    dealerWorstVal = v;
                    dealerWorst = _dealerHand[i];
                }
            }

            CardEntity playerBest = null;
            int playerBestVal = 99;
            for (int i = 0; i < _playerHand.Count; i++)
            {
                int v = _playerHand[i].Data.GetDutchValue();
                if (v < playerBestVal)
                {
                    playerBestVal = v;
                    playerBest = _playerHand[i];
                }
            }

            // Dramatic lamp flicker + ominous sound + camera jolt
            _audio?.PlayDealerCheat();
            _fpCamera?.TriggerShake(0.026f);
            StartCoroutine(FlickerLampCrimsonRoutine());

            // CHEAT 1: BRAZEN STEAL & SWAP (no Jack needed!)
            if (dealerWorst != null && playerBest != null && playerBestVal <= 4 && dealerWorstVal >= playerBestVal + 4)
            {
                int pIdx = _playerHand.IndexOf(playerBest);
                int dIdx = _dealerHand.IndexOf(dealerWorst);

                // 1) Reveal the cheat via dialogue + red highlights BEFORE moving any cards
                dealerWorst.FlashHighlight(RedHighlight, true);
                playerBest.FlashHighlight(RedHighlight, true);
                _hud?.SetPrompt("DEALER OSZUKUJE!", "Dealer bezczelnie zamienia swoją kartę na Twoją...");
                TriggerDialogue(DealerDialogueTrigger.DealerCheatBrazenSwap, force: true);
                yield return StartCoroutine(WaitForDialogueTypingToFinish(postTypePause: 0.45f));

                _hud?.ShowToast(
                    "DEALER OSZUKUJE! Bezczelnie zabiera Twoją najlepszą kartę i wciska Ci swój śmieć!",
                    new Color(0.66f, 0.08f, 0.12f, 0.98f),
                    4.0f
                );

                // 2) Lift both cards shamelessly in front of the player, then swap them across the table
                _dealerVisual?.PlayCheatGrabCards(dealerWorst.transform.position, playerBest.transform.position, 0.65f);
                dealerWorst.MoveTo(dealerWorst.transform.position + Vector3.up * 0.16f, CardEntity.GetFlatRotation(false, 180f), 0.30f, 0.04f);
                playerBest.MoveTo(playerBest.transform.position + Vector3.up * 0.16f, CardEntity.GetFlatRotation(false, 0f), 0.30f, 0.04f);
                _audio?.PlayCardSlide();
                yield return new WaitForSeconds(0.55f);

                _playerHand[pIdx] = dealerWorst;
                _dealerHand[dIdx] = playerBest;
                dealerWorst.Owner = CardOwner.PlayerHand;
                playerBest.Owner = CardOwner.DealerHand;
                dealerWorst.IsFaceUp = false;
                playerBest.IsFaceUp = false;

                _dealerAI.MemorizeCard(playerBest);
                _dealerAI.NotePlayerPublicCard(dealerWorst);

                RepositionHand(_playerHand, true, 0.48f);
                RepositionHand(_dealerHand, false, 0.48f);
                _audio?.PlayCardPlace();
                yield return new WaitForSeconds(0.75f);

                dealerWorst.FlashHighlight(Color.clear, false);
                playerBest.FlashHighlight(Color.clear, false);
            }
            // CHEAT 2: SLEEVE DIG (pulls the single lowest card straight out of the Deck!)
            else if (dealerWorst != null && _deck.Count >= 3 && dealerWorstVal >= 6)
            {
                int bestDeckIdx = 0;
                int lowestDeckVal = 99;
                for (int i = 0; i < _deck.Count; i++)
                {
                    int v = _deck[i].Data.GetDutchValue();
                    if (v < lowestDeckVal)
                    {
                        lowestDeckVal = v;
                        bestDeckIdx = i;
                    }
                }

                CardEntity sleeveCard = _deck[bestDeckIdx];
                int dIdx = _dealerHand.IndexOf(dealerWorst);

                // 1) Reveal the cheat via dialogue + red highlights BEFORE manipulating the deck
                dealerWorst.FlashHighlight(RedHighlight, true);
                sleeveCard.FlashHighlight(RedHighlight, true);
                _hud?.SetPrompt("DEALER OSZUKUJE!", "Dealer chowa wysoką kartę pod talię i wyciąga niską z rękawa...");
                TriggerDialogue(DealerDialogueTrigger.DealerCheatSleeveDig, force: true);
                yield return StartCoroutine(WaitForDialogueTypingToFinish(postTypePause: 0.45f));

                _hud?.ShowToast(
                    "DEALER OSZUKUJE! Wyciąga kartę z rękawa, a swoją wysoką wpycha pod talię!",
                    new Color(0.66f, 0.08f, 0.12f, 0.98f),
                    4.0f
                );

                // 2) Shove Dealer's worst card to the bottom of the deck and pull the lowest card into Dealer's hand
                _dealerVisual?.PlayCheatGrabCards(dealerWorst.transform.position, _deckOrigin, 0.70f);
                _deck.RemoveAt(bestDeckIdx);
                dealerWorst.Owner = CardOwner.Deck;
                dealerWorst.IsFaceUp = false;
                _dealerAI.ForgetCard(dealerWorst);
                _deck.Insert(0, dealerWorst);
                dealerWorst.MoveTo(GetDeckSlotPosition(0), CardEntity.GetFlatRotation(false, 0f), 0.40f, 0.07f);

                _dealerHand[dIdx] = sleeveCard;
                sleeveCard.Owner = CardOwner.DealerHand;
                sleeveCard.IsFaceUp = false;
                _dealerAI.MemorizeCard(sleeveCard);

                _audio?.PlayCardSlide();
                RepositionHand(_dealerHand, false, 0.48f);
                yield return new WaitForSeconds(0.85f);

                // Tidy deck stack heights
                for (int i = 0; i < _deck.Count; i++)
                    _deck[i].MoveTo(GetDeckSlotPosition(i), CardEntity.GetFlatRotation(false, Random.Range(-1.2f, 1.2f)), 0.2f, 0f);

                dealerWorst.FlashHighlight(Color.clear, false);
                sleeveCard.FlashHighlight(Color.clear, false);
            }
            // CHEAT 3: ILLEGAL DUMP + PLAYER HAND SCRAMBLE
            else if (dealerWorst != null && _dealerHand.Count >= 2)
            {
                // 1) Reveal the cheat via dialogue + red highlight BEFORE dumping & scrambling
                dealerWorst.FlashHighlight(RedHighlight, true);
                _hud?.SetPrompt("DEALER OSZUKUJE!", "Dealer nielegalnie wyrzuca kartę i miesza Twoje karty...");
                TriggerDialogue(DealerDialogueTrigger.DealerCheatIllegalDumpScramble, cardName: dealerWorst.Data.GetPolishName(), force: true);
                yield return StartCoroutine(WaitForDialogueTypingToFinish(postTypePause: 0.45f));

                _hud?.ShowToast(
                    $"DEALER OSZUKUJE! Bezczelnie wyrzuca {dealerWorst.Data.GetPolishName()} na stos i miesza Twoje karty!",
                    new Color(0.66f, 0.08f, 0.12f, 0.98f),
                    4.0f
                );

                // 2) Dump Dealer's worst card illegally onto discard
                Vector3 illegalStart = dealerWorst.transform.position;
                Vector3 illegalDiscard = GetDiscardSlotPosition(_discardPile.Count);
                _dealerVisual?.PlayGrabCardAndDiscard(illegalStart, illegalDiscard, dealerWorst.transform, grabDuration: 0.16f, carryDuration: 0.34f);
                yield return new WaitForSeconds(0.14f);
                _dealerHand.Remove(dealerWorst);
                _dealerAI.ForgetCard(dealerWorst);
                PushToDiscard(dealerWorst, 0.36f);
                RepositionHand(_dealerHand, false, 0.32f);
                _audio?.PlayCardPlace();
                yield return new WaitForSeconds(0.55f);
                dealerWorst.FlashHighlight(Color.clear, false);

                // 3) Shamelessly scramble 2 of the Player's cards to ruin their memory!
                if (_playerHand.Count >= 2)
                {
                    int a = Random.Range(0, _playerHand.Count);
                    int b = (a + Random.Range(1, _playerHand.Count)) % _playerHand.Count;
                    CardEntity ca = _playerHand[a];
                    CardEntity cb = _playerHand[b];
                    ca.FlashHighlight(RedHighlight, true);
                    cb.FlashHighlight(RedHighlight, true);

                    (_playerHand[a], _playerHand[b]) = (_playerHand[b], _playerHand[a]);
                    _audio?.PlayCardSlide();
                    RepositionHand(_playerHand, true, 0.44f);
                    yield return new WaitForSeconds(0.65f);

                    ca.FlashHighlight(Color.clear, false);
                    cb.FlashHighlight(Color.clear, false);
                }
            }

            RestoreLampLighting();
            RefreshUI();
            yield return new WaitForSeconds(0.30f);
            _isResolvingAction = false;
        }

        private void FinishDealerTurn()
        {
            if (_dutchCalled && _dutchCalledByPlayer && _finalTurnPending)
            {
                // Dealer just finished its 1 final turn after Player called Dutch!
                StartCoroutine(ResolveRoundOverRoutine());
                return;
            }

            BeginPlayerTurn();
        }

        // ==================== DEBUG INSPECTOR BUTTONS ====================

        [Button("DEBUG: Instant Wygrana Rundy", EButtonEnableMode.Playmode)]
        private void DebugInstantWinRound()
        {
            DebugForceRoundResult(playerWins: true);
        }

        [Button("DEBUG: Instant Przegrana Rundy", EButtonEnableMode.Playmode)]
        private void DebugInstantLoseRound()
        {
            DebugForceRoundResult(playerWins: false);
        }

        private void DebugForceRoundResult(bool playerWins)
        {
            if (!Application.isPlaying) return;
            if (_phase == GamePhase.IntroSequence || _phase == GamePhase.StartupPrompt || _phase == GamePhase.RoundOver || _phase == GamePhase.PlayerDrugPenalty)
                return;

            StopAllCoroutines();
            ClearHover();
            ClearTutorialCueHighlights();
            RestoreLampLighting();
            _powderLines?.SetPlayerLinesSelectable(false);

            // Safely return any held card back to the deck so nothing is left floating
            if (_heldCard != null)
            {
                _heldCard.Owner = CardOwner.Deck;
                _heldCard.IsFaceUp = false;
                _heldCard.SetLevitating(false);
                _deck.Add(_heldCard);
                _heldCard.SnapTo(GetDeckSlotPosition(_deck.Count - 1), CardEntity.GetFlatRotation(false));
                _heldCard = null;
            }

            _jackSelectedOwnCard = null;
            _queenPeekedCard = null;
            _dutchCalled = true;
            _dutchCalledByPlayer = playerWins;
            _finalTurnPending = false;

            StartCoroutine(ResolveRoundOverRoutine(debugForcePlayerWin: playerWins));
        }

        // ==================== ROUND END & SCORING ====================

        private IEnumerator ResolveRoundOverRoutine(bool? debugForcePlayerWin = null)
        {
            _phase = GamePhase.RoundOver;
            _isResolvingAction = true;
            RefreshUI();

            _hud?.SetPrompt("ODKRYWANIE KART", "Sprawdzamy wynik rundy...");
            yield return new WaitForSeconds(0.35f);

            // Flip all Player cards face-up
            for (int i = 0; i < _playerHand.Count; i++)
            {
                _playerHand[i].IsFaceUp = true;
                _playerHand[i].SetSelected(false);
                _playerHand[i].SetHover(false);
            }
            RepositionHand(_playerHand, true, 0.35f);
            _audio?.PlayCardFlip();
            yield return new WaitForSeconds(0.40f);

            // Flip all Dealer cards face-up
            for (int i = 0; i < _dealerHand.Count; i++)
            {
                _dealerHand[i].IsFaceUp = true;
                _dealerHand[i].SetSelected(false);
                _dealerHand[i].SetHover(false);
            }
            RepositionHand(_dealerHand, false, 0.35f);
            _audio?.PlayCardFlip();
            yield return new WaitForSeconds(1.15f);

            int playerRaw = SumHand(_playerHand);
            int dealerRaw = SumHand(_dealerHand);
            int playerRoundPts = playerRaw;
            int dealerRoundPts = dealerRaw;

            bool playerWonRound;
            bool failedDutch = false;

            // Rule #1: Failed Dutch Penalty (+10 pts & caller loses round on tie or worse!)
            if (debugForcePlayerWin.HasValue)
            {
                playerWonRound = debugForcePlayerWin.Value;
                failedDutch = false;
            }
            else if (_dutchCalledByPlayer)
            {
                if (playerRaw < dealerRaw)
                {
                    playerWonRound = true;
                }
                else
                {
                    playerWonRound = false;
                    failedDutch = true;
                    playerRoundPts += FailedDutchPenalty;
                }
            }
            else
            {
                if (dealerRaw < playerRaw)
                {
                    playerWonRound = false;
                }
                else
                {
                    playerWonRound = true;
                    failedDutch = true;
                    dealerRoundPts += FailedDutchPenalty;
                }
            }

            // Tutorial is completely free — zero lives lost, zero match score recorded!
            if (_isTutorialActive)
            {
                MarkTutorialCompleted();
                ClearTutorialCueHighlights();
                _hud?.SetTutorialUI(false);

                // Toss the physical Rules Sheet onto the table as the player's cheat sheet!
                if (_rulesSheet != null)
                {
                    _rulesSheet.TossOntoTable();
                    _audio?.PlayRulesPlace(delay: 0.62f);
                }

                string tutTitle = playerWonRound
                    ? "TUTORIAL UKOŃCZONY — WYGRAŁEŚ! (BEZ UTRATY ŻYĆ)"
                    : "TUTORIAL UKOŃCZONY (BEZ UTRATY ŻYĆ)";

                string tutCallerStr = _dutchCalledByPlayer ? "Gracz" : "Dealer";
                string tutPDisp = (failedDutch && _dutchCalledByPlayer) ? $"{playerRaw}+{FailedDutchPenalty}={playerRoundPts}" : $"{playerRoundPts}";
                string tutDDisp = (failedDutch && !_dutchCalledByPlayer) ? $"{dealerRaw}+{FailedDutchPenalty}={dealerRoundPts}" : $"{dealerRoundPts}";
                string tutSubtitle = $"Trening: Gracz {tutPDisp} pkt   vs   Dealer {tutDDisp} pkt   (Dutch: {tutCallerStr})";

                StringBuilder tutSb = new StringBuilder();
                tutSb.Append("Twoje karty: ");
                AppendCardList(tutSb, _playerHand);
                tutSb.Append("\nKarty Dealera: ");
                AppendCardList(tutSb, _dealerHand);
                tutSb.Append($"\nŻycia pozostały nietknięte ({_playerLives}/{MaxLives}). Gotowy na prawdziwą rozgrywkę?");

                yield return CollectRoundCardsRoutine();
                _isResolvingAction = false;
                RefreshUI();
                _hud?.SetHoverHint("Kliknij dowolne miejsce na ekranie, aby zacząć prawdziwą grę");

                TriggerTutorialDialogue(playerWonRound
                    ? DealerDialogueTrigger.TutorialFinishWin
                    : DealerDialogueTrigger.TutorialFinishLose);
                yield break;
            }

            _playerTotalScore += playerRoundPts;
            _dealerTotalScore += dealerRoundPts;

            if (playerWonRound)
            {
                _playerWins++;
                _dealerLives = Mathf.Max(0, _dealerLives - 1);
            }
            else
            {
                _dealerWins++;
                _playerLives = Mathf.Max(0, _playerLives - 1);
            }

            _matchOver = (_playerLives <= 0 || _dealerLives <= 0);

            // Losing side must snort one of their 3 powder lines from the table!
            if (playerWonRound)
            {
                // Dealer speaks her post-loss line, then IMMEDIATELY leans down to snort as soon as she finishes speaking!
                TriggerDialogue(DealerDialogueTrigger.DealerTakesDrugPenalty, playerScore: playerRaw, dealerScore: dealerRaw, force: true);
                yield return StartCoroutine(WaitForDialogueTypingToFinish(postTypePause: 0.12f));

                _dealerVisual?.SetLives(_dealerLives, snapToIdle: false);
                Vector3 linePos = _powderLines != null
                    ? _powderLines.ConsumeNextLine(isDealer: true, delayBeforeSnort: 0.18f, snortDuration: 1.35f)
                    : Vector3.zero;

                if (_dealerLives <= 0)
                {
                    // Final line! Dealer snorts it, staggers back in overdose, and collapses under the table!
                    _dealerVisual?.PlayTakeDrugPenalty(snortDuration: 1.85f, recoverDuration: 0.5f, targetLineX: linePos.x);
                    yield return new WaitForSeconds(0.18f);
                    _audio?.PlayDrugSnort();
                    yield return new WaitForSeconds(1.75f);

                    _dealerVisual?.PlayCollapseUnderTable();
                    yield return new WaitForSeconds(2.48f);
                    _fpCamera?.TriggerShake(0.032f);
                    _audio?.PlayTableHit();
                    yield return new WaitForSeconds(0.45f);
                }
                else
                {
                    _dealerVisual?.PlayTakeDrugPenalty(snortDuration: 2.2f, recoverDuration: 1.7f, targetLineX: linePos.x);
                    yield return new WaitForSeconds(0.18f);
                    _audio?.PlayDrugSnort();
                    yield return new WaitForSeconds(2.25f);
                }
            }
            else
            {
                _dealerVisual?.SetLives(_dealerLives, snapToIdle: false);
                TriggerDialogue(DealerDialogueTrigger.PlayerTakesDrugPenalty, playerScore: playerRaw, dealerScore: dealerRaw, force: true);
                yield return new WaitForSeconds(0.45f);

                // Player must click one of their highlighted powder lines on the table to snort it!
                int chosenLineIndex = -1;
                if (_powderLines != null && _powderLines.HasAnyAvailableLine(isDealer: false))
                {
                    _clickedPlayerPowderIndex = -1;
                    _phase = GamePhase.PlayerDrugPenalty;
                    _isResolvingAction = false;
                    _powderLines.SetPlayerLinesSelectable(true);
                    RefreshUI();

                    while (_clickedPlayerPowderIndex < 0)
                        yield return null;

                    chosenLineIndex = _clickedPlayerPowderIndex;
                    _isResolvingAction = true;
                    _phase = GamePhase.RoundOver;
                    _powderLines.SetPlayerLinesSelectable(false);
                    ClearHover();
                }

                Vector3 linePos = _powderLines != null
                    ? _powderLines.ConsumeLine(isDealer: false, index: chosenLineIndex, delayBeforeSnort: 0.35f, snortDuration: 1.25f)
                    : Vector3.zero;
                _fpCamera?.PlayPlayerDrugPenaltyAnimation(linePos.x, duration: 1.95f);
                yield return new WaitForSeconds(0.28f);
                _audio?.PlayDrugSnort();
                yield return new WaitForSeconds(1.25f - DutchAudio.SubstanceRushLeadIn);
                int newPlayerStage = MaxLives - _playerLives;
                _audio?.PlaySubstanceRush(newPlayerStage);
                yield return new WaitForSeconds(DutchAudio.SubstanceRushLeadIn);

                // Align visual intoxication with the generated cue's bass impact and end of inhale.
                _playerIntoxFX?.TriggerSnortRush(newPlayerStage);
                _fpCamera?.TriggerSnortRush(newPlayerStage);

                if (_playerLives <= 0)
                {
                    // Final line! Let the player clearly SEE themselves collapse onto the table BEFORE blacking out!
                    yield return new WaitForSeconds(0.55f);
                    _fpCamera?.TriggerPassOut();
                    yield return new WaitForSeconds(1.30f);
                    _fpCamera?.TriggerShake(0.028f);
                    _audio?.PlayTableHit();
                    _playerIntoxFX?.TriggerPassOut();
                    yield return new WaitForSeconds(1.45f);
                }
                else
                {
                    yield return new WaitForSeconds(0.80f);
                }
            }

            string title;
            if (_matchOver)
            {
                if (_dealerLives <= 0)
                {
                    title = "ZWYCIĘSTWO W MECZU!";
                }
                else
                {
                    title = "PORAŻKA W MECZU!";
                }
            }
            else if (playerWonRound)
            {
                title = failedDutch
                    ? "WYGRAŁEŚ! NIEUDANY DUTCH DEALERA (+10 KARY)"
                    : "WYGRAŁEŚ RUNDĘ! (DEALER TRACI ŻYCIE)";
            }
            else
            {
                title = failedDutch
                    ? "NIEUDANY DUTCH! (+10 PKT KARY I -1 ŻYCIE)"
                    : "DEALER WYGRAŁ RUNDĘ! (TRACISZ ŻYCIE)";
                if (failedDutch)
                {
                    _audio?.PlayPenalty();
                    _fpCamera?.TriggerShake(0.025f);
                }
            }

            if (_matchOver) _audio?.FadeOutMatchAudio();

            string callerStr = _dutchCalledByPlayer ? "Gracz" : "Dealer";
            string pScoreDisp = (failedDutch && _dutchCalledByPlayer) ? $"{playerRaw}+{FailedDutchPenalty}={playerRoundPts}" : $"{playerRoundPts}";
            string dScoreDisp = (failedDutch && !_dutchCalledByPlayer) ? $"{dealerRaw}+{FailedDutchPenalty}={dealerRoundPts}" : $"{dealerRoundPts}";
            string subtitle = $"Gracz: {pScoreDisp} pkt   vs   Dealer: {dScoreDisp} pkt   (Dutch: {callerStr})";

            StringBuilder sb = new StringBuilder();
            sb.Append("Twoje karty: ");
            AppendCardList(sb, _playerHand);
            sb.Append("\nKarty Dealera: ");
            AppendCardList(sb, _dealerHand);
            if (_matchOver)
            {
                sb.Append($"\nKONIEC MECZU — Pozostałe życia: Gracz {_playerLives}/{MaxLives}  |  Dealer {_dealerLives}/{MaxLives}  |  Suma pkt: {_playerTotalScore} vs {_dealerTotalScore}");
            }
            else
            {
                sb.Append($"\nŻycia: Gracz {_playerLives}/{MaxLives}  |  Dealer {_dealerLives}/{MaxLives}  |  Suma pkt: {_playerTotalScore} vs {_dealerTotalScore}");
            }

            yield return CollectRoundCardsRoutine();
            _isResolvingAction = false;
            RefreshUI();
            _hud?.SetHoverHint(_matchOver
                ? "Kliknij dowolne miejsce na ekranie, aby rozpocząć nowy mecz"
                : "Kliknij dowolne miejsce na ekranie, aby przejść do następnej rundy");

            _dialogue?.SetElevatedForRoundOver(true);
            TriggerRoundOrMatchOverDialogue(playerWonRound, failedDutch, playerRaw, dealerRaw);
        }

        private IEnumerator CollectRoundCardsRoutine()
        {
            // Keep the scored hands intact until the next round; only their visuals move.
            _hud?.SetPrompt("ZBIERANIE KART", "Karty wracają na stos...");
            ClearHover();
            float duration = Mathf.Max(1f, _audio != null ? _audio.ShuffleDuration : 0f);
            float flightDuration = Mathf.Min(0.65f, duration * 0.35f);
            float stagger = (duration - flightDuration) / Mathf.Max(1, _allCards.Count - 1);
            int nextCard = 0;
            _audio?.PlayShuffle();

            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                while (nextCard < _allCards.Count && elapsed >= nextCard * stagger)
                {
                    CardEntity card = _allCards[nextCard];
                    card.IsFaceUp = false;
                    card.SetHover(false);
                    card.SetSelected(false);
                    card.SetLevitating(false);
                    card.FlashHighlight(Color.clear, false);
                    card.MoveTo(GetDeckSlotPosition(nextCard), CardEntity.GetFlatRotation(false, 0f),
                        flightDuration / CardEntity.AnimationDurationScale, 0.14f);
                    nextCard++;
                }
                yield return null;
            }

            // Finish on exact stack positions, including any last frame's interpolation.
            for (int i = 0; i < _allCards.Count; i++)
            {
                _allCards[i].IsFaceUp = false;
                _allCards[i].SetLevitating(false);
                _allCards[i].SnapTo(GetDeckSlotPosition(i), CardEntity.GetFlatRotation(false, 0f));
            }
        }

        private void TriggerRoundOrMatchOverDialogue(bool playerWonRound, bool failedDutch, int playerRaw, int dealerRaw)
        {
            if (_matchOver)
            {
                _hasCompletedAnyMatch = true;
                _lastMatchPlayerWon = (_dealerLives <= 0);

                if (_dealerLives <= 0)
                {
                    // Dealer collapsed under the table — stays completely silent!
                    _dialogue?.HideImmediately();
                }
                else
                {
                    TriggerDialogue(
                        DealerDialogueTrigger.MatchOverDealerWin,
                        playerScore: playerRaw,
                        dealerScore: dealerRaw,
                        force: true
                    );
                }
                return;
            }

            DealerDialogueTrigger trigger;
            if (playerWonRound && playerRaw == 0)
                trigger = DealerDialogueTrigger.RoundOverZeroPointsPlayer;
            else if (!playerWonRound && dealerRaw == 0)
                trigger = DealerDialogueTrigger.RoundOverZeroPointsDealer;
            else if (failedDutch && _dutchCalledByPlayer && playerRaw == dealerRaw)
                trigger = DealerDialogueTrigger.RoundOverPlayerFailedDutchTie;
            else if (!playerWonRound && playerRaw >= 25)
                trigger = DealerDialogueTrigger.RoundOverPlayerDisaster;
            else if (Mathf.Abs(playerRaw - dealerRaw) == 1)
                trigger = DealerDialogueTrigger.RoundOverCloseCall;
            else if (playerWonRound && failedDutch)
                trigger = DealerDialogueTrigger.RoundOverDealerFailedDutch;
            else if (playerWonRound)
                trigger = DealerDialogueTrigger.RoundOverPlayerWin;
            else if (failedDutch)
                trigger = DealerDialogueTrigger.RoundOverPlayerFailedDutch;
            else
                trigger = DealerDialogueTrigger.RoundOverDealerWin;

            TriggerDialogue(trigger, playerScore: playerRaw, dealerScore: dealerRaw, force: true);
        }

        private int SumHand(List<CardEntity> hand)
        {
            int sum = 0;
            for (int i = 0; i < hand.Count; i++)
                sum += hand[i].Data.GetDutchValue();
            return sum;
        }

        private void AppendCardList(StringBuilder sb, List<CardEntity> hand)
        {
            if (hand.Count == 0)
            {
                sb.Append("(brak kart — 0 pkt)");
                return;
            }
            for (int i = 0; i < hand.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                CardData d = hand[i].Data;
                sb.Append($"{d.GetShortCode()} ({d.GetDutchValue()})");
            }
        }

        // ==================== DECK / PILE / LAYOUT HELPERS ====================

        private CardEntity PopFromDeck()
        {
            EnsureDeckHasCards();
            if (_deck.Count == 0) return null;
            int last = _deck.Count - 1;
            CardEntity top = _deck[last];
            _deck.RemoveAt(last);
            top.SetHover(false);
            if (_hoveredCard == top) _hoveredCard = null;
            return top;
        }

        private CardEntity GetTopDeck()
        {
            return _deck.Count > 0 ? _deck[_deck.Count - 1] : null;
        }

        private void EnsureDeckHasCards()
        {
            if (_deck.Count > 0 || _discardPile.Count <= 1) return;

            // Keep top discard card, reshuffle the rest back into the Deck!
            CardEntity topKeep = _discardPile[_discardPile.Count - 1];
            for (int i = 0; i < _discardPile.Count - 1; i++)
            {
                CardEntity c = _discardPile[i];
                c.Owner = CardOwner.Deck;
                c.IsFaceUp = false;
                _deck.Add(c);
            }
            _discardPile.Clear();
            _discardPile.Add(topKeep);

            for (int i = _deck.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (_deck[i], _deck[j]) = (_deck[j], _deck[i]);
            }

            for (int i = 0; i < _deck.Count; i++)
            {
                _deck[i].MoveTo(GetDeckSlotPosition(i), CardEntity.GetFlatRotation(false, Random.Range(-1.5f, 1.5f)), 0.3f, 0.05f);
            }
            topKeep.MoveTo(GetDiscardSlotPosition(0), CardEntity.GetFlatRotation(true, 0f), 0.2f, 0.02f);
            _hud?.ShowToast("Przetasowano stos kart odrzuconych z powrotem do talii!", null, 2.5f);
            TriggerDialogue(DealerDialogueTrigger.DeckReshuffled);
        }

        private void PushToDiscard(CardEntity card, float duration)
        {
            card.Owner = CardOwner.Discard;
            card.HandIndex = -1;
            card.IsFaceUp = true;
            card.SetHover(false);
            card.SetSelected(false);
            card.SetLevitating(false);
            _discardPile.Add(card);

            int idx = _discardPile.Count - 1;
            float yaw = Random.Range(-8f, 8f);
            card.MoveTo(GetDiscardSlotPosition(idx), CardEntity.GetFlatRotation(true, yaw), duration, 0.07f);
            RefreshScoreboardOnly();
        }

        private CardEntity PopFromDiscard()
        {
            if (_discardPile.Count == 0) return null;
            int last = _discardPile.Count - 1;
            CardEntity top = _discardPile[last];
            _discardPile.RemoveAt(last);
            top.SetHover(false);
            if (_hoveredCard == top) _hoveredCard = null;
            return top;
        }

        private CardEntity GetTopDiscard()
        {
            return _discardPile.Count > 0 ? _discardPile[_discardPile.Count - 1] : null;
        }

        private string GetTopDiscardCode()
        {
            CardEntity top = GetTopDiscard();
            return top != null ? top.Data.GetShortCode() : "—";
        }

        private Vector3 GetDeckSlotPosition(int stackIndex)
        {
            return _deckOrigin + Vector3.up * (stackIndex * 0.00078f);
        }

        private Vector3 GetDiscardSlotPosition(int stackIndex)
        {
            return _discardOrigin + Vector3.up * (stackIndex * 0.00078f);
        }

        private Vector3 GetHandSlotPosition(List<CardEntity> hand, int index, bool isPlayer)
        {
            int count = Mathf.Max(1, hand != null ? hand.Count : 1);
            int clampedIndex = Mathf.Clamp(index, 0, count - 1);

            float baseZ = isPlayer ? _playerHandZ : _dealerHandZ;
            int maxPerRow = 7;
            float spacingX = count <= 4 ? 0.165f : Mathf.Lerp(0.160f, 0.142f, Mathf.Clamp01((count - 4) / 3f));

            int row = clampedIndex / maxPerRow;
            int rowStart = row * maxPerRow;
            int rowCount = Mathf.Min(maxPerRow, count - rowStart);
            int col = clampedIndex - rowStart;

            float x = (col - (rowCount - 1) * 0.5f) * spacingX;
            float zOffset = row * (isPlayer ? -0.205f : 0.205f);
            float y = _tableTopY + 0.004f + row * 0.001f;

            return new Vector3(x, y, baseZ + zOffset);
        }

        private void RepositionHand(List<CardEntity> hand, bool isPlayer, float duration)
        {
            int count = hand.Count;
            if (count == 0) return;

            for (int i = 0; i < count; i++)
            {
                CardEntity card = hand[i];
                card.HandIndex = i;
                card.SetLevitating(false);

                Vector3 pos = GetHandSlotPosition(hand, i, isPlayer);
                float yaw = (isPlayer || card.IsFaceUp) ? 0f : 180f;
                Quaternion rot = CardEntity.GetFlatRotation(card.IsFaceUp, yaw);

                // Cards already resting in this hand slide smoothly along the table (0 arc);
                // only cards arriving from the deck, peek/hold, or cross-table swap use a small arc.
                bool alreadyInHandPlane =
                    Mathf.Abs(card.transform.position.y - pos.y) < 0.045f &&
                    Mathf.Abs(card.transform.position.z - pos.z) < 0.18f;
                float arc = alreadyInHandPlane ? 0f : 0.045f;

                card.MoveTo(pos, rot, duration, arc);
            }

            RefreshScoreboardOnly();
        }

        // ==================== UI SYNCHRONIZATION ====================

        private void RefreshScoreboardOnly()
        {
            _hud?.UpdateScoreboard(
                _roundNumber,
                _playerStartsThisRound,
                _playerLives,
                _dealerLives,
                MaxLives,
                _playerWins,
                _playerTotalScore,
                _dealerWins,
                _dealerTotalScore,
                _playerHand.Count,
                _dealerHand.Count,
                _deck.Count,
                isTutorial: _isTutorialActive
            );
        }

        private void RefreshUI()
        {
            RefreshScoreboardOnly();
            _dutchBell?.SetInteractable(CanPlayerCallDutch());
            RefreshTutorialGuidance();

            if (_hud == null) return;

            bool showDiscardHeld = _phase == GamePhase.PlayerHoldingDrawnCard;
            bool showConfirm = (_phase == GamePhase.InitialPeek && _initialPeekedCards.Count == 2) ||
                               _phase == GamePhase.PlayerAbilityQueenViewing;
            string confirmText = _phase == GamePhase.InitialPeek
                ? "ZAKRYJ KARTY I GRAJ [SPACJA]"
                : "SCHOWAJ KARTĘ [SPACJA]";
            bool showEndTurn = _phase == GamePhase.PlayerTurnEnd;
            bool showSkip = _phase == GamePhase.PlayerAbilityJackSelectOwn ||
                            _phase == GamePhase.PlayerAbilityJackSelectDealer ||
                            _phase == GamePhase.PlayerAbilityQueenSelectAny;

            _hud.SetActionButtons(showDiscardHeld, showConfirm, confirmText, showEndTurn, showSkip);

            switch (_phase)
            {
                case GamePhase.InitialPeek:
                    if (_initialPeekedCards.Count < 2)
                        _hud.SetPrompt(
                            $"PODGLĄD POCZĄTKOWY ({_initialPeekedCards.Count}/2)",
                            $"Wybierz 2 ze swoich {_playerHand.Count} kart, aby je podejrzeć i zapamiętać. To jedyny darmowy podgląd!"
                        );
                    else
                        _hud.SetPrompt(
                            "ZAPAMIĘTAJ SWOJE KARTY (2/2)",
                            "Zapamiętaj karty i ich pozycje, a następnie kliknij 'ZAKRYJ KARTY I GRAJ' [Spacja]."
                        );
                    break;

                case GamePhase.PlayerTurnChoose:
                    _hud.SetPrompt(
                        _dutchCalled ? "TWOJA OSTATNIA TURA!" : "TWOJA TURA",
                        "Pobierz kartę z Zakrytej Talii lub Odkrytego Stosu • [LPM] na swoją kartę = rzuć pasującą • [D] / Dzwonek = DUTCH!"
                    );
                    break;

                case GamePhase.PlayerHoldingDrawnCard:
                    string cardLabel = _heldCard != null ? _heldCard.Data.GetPolishName() : "";
                    _hud.SetPrompt(
                        $"DOBRANA KARTA: {cardLabel}",
                        "Kliknij jedną ze SWOICH kart, aby ją podmienić — lub kliknij Odkryty Stos / [Spacja], aby odrzucić."
                    );
                    break;

                case GamePhase.PlayerHoldingDiscardCard:
                    string discLabel = _heldCard != null ? _heldCard.Data.GetPolishName() : "";
                    _hud.SetPrompt(
                        $"KARTA ZE STOSU: {discLabel}",
                        "Kliknij jedną ze SWOICH kart na stole, aby wymienić ją na tę kartę."
                    );
                    break;

                case GamePhase.PlayerAbilityJackSelectOwn:
                    _hud.SetPrompt(
                        "PRZYWILEJ WALETA (1/2)",
                        "Kliknij SWOJĄ kartę, którą chcesz zamienić z Dealerem bez patrzenia."
                    );
                    break;

                case GamePhase.PlayerAbilityJackSelectDealer:
                    _hud.SetPrompt(
                        "PRZYWILEJ WALETA (2/2)",
                        "Teraz kliknij dowolną kartę DEALERA po przeciwnej stronie stołu."
                    );
                    break;

                case GamePhase.PlayerAbilityQueenSelectAny:
                    _hud.SetPrompt(
                        "PRZYWILEJ DAMY",
                        "Kliknij dowolną zakrytą kartę (swoją lub Dealera), aby ją podejrzeć!"
                    );
                    break;

                case GamePhase.PlayerAbilityQueenViewing:
                    string peekName = _queenPeekedCard != null ? _queenPeekedCard.Data.GetPolishName() : "";
                    _hud.SetPrompt(
                        $"PODGLĄD DAMY: {peekName}",
                        "Zapamiętaj kartę i kliknij 'SCHOWAJ KARTĘ' [Spacja] lub kliknij ponownie."
                    );
                    break;

                case GamePhase.PlayerTurnEnd:
                    _hud.SetPrompt(
                        "KONIEC TWOJEJ TURY",
                        _matchThrowLockedThisTurn
                            ? "Kliknij ZAKOŃCZ TURĘ [Spacja], aby oddać ruch Dealerowi."
                            : $"Możesz rzucić pasującą kartę na {GetTopDiscardCode()} ([LPM]) albo kliknąć ZAKOŃCZ TURĘ [Spacja]."
                    );
                    break;

                case GamePhase.DealerTurn:
                    _hud.SetPrompt(
                        "TURA DEALERA",
                        "Dealer wykonuje swój ruch..."
                    );
                    break;

                case GamePhase.PlayerDrugPenalty:
                    _hud.SetPrompt(
                        "PRZEGRAŁEŚ RUNDĘ — TWOJA KARA",
                        "Kliknij podświetloną kreskę na stole ([LPM]), aby ją wciągnąć."
                    );
                    break;
            }
        }

        private void RefreshTutorialGuidance()
        {
            ClearTutorialCueHighlights();

            if (!_isTutorialActive || _phase == GamePhase.RoundOver || _phase == GamePhase.IntroSequence || _phase == GamePhase.StartupPrompt)
            {
                _hud?.SetTutorialUI(false);
                return;
            }

            string stepHint = "";

            switch (_phase)
            {
                case GamePhase.Dealing:
                    stepHint = "TUTORIAL: Rozdawanie 4 zakrytych kart (trening bez utraty żyć)...";
                    break;

                case GamePhase.InitialPeek:
                    if (_initialPeekedCards.Count < 2)
                    {
                        stepHint = $"TUTORIAL (1/7): Kliknij 2 swoje karty, aby je podejrzeć ({_initialPeekedCards.Count}/2). Polecamy podświetlone!";
                        if (_playerHand.Count > 0 && !_initialPeekedCards.Contains(_playerHand[0]))
                            AddTutorialCueCard(_playerHand[0], CyanHighlight);
                        if (_playerHand.Count > 1 && !_initialPeekedCards.Contains(_playerHand[1]))
                            AddTutorialCueCard(_playerHand[1], CyanHighlight);
                    }
                    else
                    {
                        stepHint = "TUTORIAL (1/7): Zapamiętaj swoje karty, a potem kliknij ZAKRYJ KARTY [Spacja].";
                    }
                    break;

                case GamePhase.PlayerTurnChoose:
                    if (_dutchCalled)
                    {
                        stepHint = "TUTORIAL: Ostatnia tura przed odkryciem kart!";
                    }
                    else if (_turnCount == 1 && !_tutorialMatchDone)
                    {
                        CardEntity top = GetTopDiscard();
                        CardEntity matchCard = null;
                        if (top != null)
                        {
                            for (int i = 0; i < _playerHand.Count; i++)
                            {
                                if (_playerHand[i].Data.Rank == top.Data.Rank)
                                {
                                    matchCard = _playerHand[i];
                                    break;
                                }
                            }
                        }

                        if (matchCard != null)
                        {
                            stepHint = $"TUTORIAL (2/7): Kliknij LPM podświetloną kartę ({matchCard.Data.GetShortCode()}), aby zrzucić ją na pasujący stos!";
                            AddTutorialCueCard(matchCard, OrangeHighlight);
                        }
                        else
                        {
                            stepHint = "TUTORIAL (3/7): Kliknij podświetloną Zakrytą Talię, aby dobrać kartę.";
                            AddTutorialCueCard(GetTopDeck(), GoldHighlight);
                        }
                    }
                    else if (_turnCount == 1)
                    {
                        stepHint = "TUTORIAL (3/7): Świetnie! Teraz kliknij podświetloną Zakrytą Talię, aby dobrać kartę.";
                        AddTutorialCueCard(GetTopDeck(), GoldHighlight);
                    }
                    else if (_turnCount == 2)
                    {
                        stepHint = "TUTORIAL (5/7): Kliknij Zakrytą Talię, aby poznać przywilej DAMY.";
                        AddTutorialCueCard(GetTopDeck(), GoldHighlight);
                    }
                    else if (_turnCount == 3)
                    {
                        stepHint = "TUTORIAL (6/7): Kliknij Zakrytą Talię, aby poznać przywilej WALETA.";
                        AddTutorialCueCard(GetTopDeck(), GoldHighlight);
                    }
                    else
                    {
                        stepHint = "TUTORIAL (7/7): Kliknij mosiężny Dzwonek po prawej (lub naciśnij [D]), aby ogłosić DUTCH!";
                        _dutchBell?.SetHover(true);
                    }
                    break;

                case GamePhase.PlayerHoldingDrawnCard:
                    if (_heldCard != null && _heldCard.Data.Rank == CardRank.Queen)
                    {
                        stepHint = "TUTORIAL (5/7): Kliknij ODRZUĆ NA STOS [Spacja], aby aktywować podgląd DAMY!";
                        AddTutorialCueCard(GetTopDiscard(), OrangeHighlight);
                    }
                    else if (_heldCard != null && _heldCard.Data.Rank == CardRank.Jack)
                    {
                        stepHint = "TUTORIAL (6/7): Kliknij ODRZUĆ NA STOS [Spacja], aby aktywować zamianę WALETA!";
                        AddTutorialCueCard(GetTopDiscard(), OrangeHighlight);
                    }
                    else
                    {
                        stepHint = "TUTORIAL (3/7): Niska karta! Kliknij jedną ze swoich podświetlonych kart, aby ją podmienić.";
                        // Suggest swapping out the Black King (or last unknown card)
                        CardEntity suggested = null;
                        for (int i = 0; i < _playerHand.Count; i++)
                        {
                            if (_playerHand[i].Data.GetDutchValue() >= 10)
                            {
                                suggested = _playerHand[i];
                                break;
                            }
                        }
                        if (suggested == null && _playerHand.Count > 0)
                            suggested = _playerHand[_playerHand.Count - 1];
                        AddTutorialCueCard(suggested, CyanHighlight);
                    }
                    break;

                case GamePhase.PlayerHoldingDiscardCard:
                    stepHint = "TUTORIAL: Kartę z odkrytego stosu musisz wymienić na swoją. Kliknij jedną ze swoich kart — tej dobranej nie możesz odrzucić z powrotem.";
                    break;

                case GamePhase.PlayerAbilityQueenSelectAny:
                    stepHint = "TUTORIAL (5/7): Przywilej DAMY — kliknij dowolną zakrytą kartę (swoją lub Dealera), aby ją podejrzeć!";
                    if (_dealerHand.Count > 0)
                        AddTutorialCueCard(_dealerHand[0], CyanHighlight);
                    break;

                case GamePhase.PlayerAbilityQueenViewing:
                    stepHint = "TUTORIAL (5/7): Zapamiętaj kartę i kliknij SCHOWAJ KARTĘ [Spacja].";
                    break;

                case GamePhase.PlayerAbilityJackSelectOwn:
                    stepHint = "TUTORIAL (6/7): Przywilej WALETA (1/2) — kliknij SWOJĄ kartę do zamiany (lub Pomiń).";
                    if (_playerHand.Count > 0)
                        AddTutorialCueCard(_playerHand[_playerHand.Count - 1], CyanHighlight);
                    break;

                case GamePhase.PlayerAbilityJackSelectDealer:
                    stepHint = "TUTORIAL (6/7): Przywilej WALETA (2/2) — kliknij kartę DEALERA, z którą chcesz się zamienić.";
                    if (_dealerHand.Count > 0)
                        AddTutorialCueCard(_dealerHand[0], OrangeHighlight);
                    break;

                case GamePhase.PlayerTurnEnd:
                    stepHint = "TUTORIAL: Kliknij ZAKOŃCZ TURĘ [Spacja], aby przekazać ruch Dealerowi.";
                    break;

                case GamePhase.DealerTurn:
                    stepHint = _dutchCalled
                        ? "TUTORIAL (7/7): Dealer wykonuje ostatnią turę — zaraz odkryjemy wszystkie karty!"
                        : "TUTORIAL (4/7): Tura Dealera — obserwuj, jaką kartę bierze i jaką wyrzuca.";
                    break;
            }

            _hud?.SetTutorialUI(true, stepHint);
        }
    }
}
