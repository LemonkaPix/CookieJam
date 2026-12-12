using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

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

        private Light _tableSpotLight;
        private Color _spotNormalColor = new Color(1.0f, 0.92f, 0.78f, 1f);
        private float _spotNormalIntensity = 3.2f;

        private bool IsDealerCheatModeActive => _dealerLives == 1 && _playerLives > 1;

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

        private static readonly Color GoldHighlight = new Color(1f, 0.80f, 0.25f, 1f);
        private static readonly Color CyanHighlight = new Color(0.28f, 0.85f, 1f, 1f);
        private static readonly Color OrangeHighlight = new Color(1f, 0.45f, 0.14f, 1f);
        private static readonly Color RedHighlight = new Color(0.95f, 0.18f, 0.20f, 1f);

        private void Start()
        {
            if (_mainCamera == null) _mainCamera = Camera.main;
            if (_fpCamera == null && _mainCamera != null) _fpCamera = _mainCamera.GetComponent<FirstPersonTableCamera>();
            if (_audio == null) _audio = GetComponent<DutchAudio>() ?? gameObject.AddComponent<DutchAudio>();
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
            }

            SpawnDeckObjects();
            StartNextRound();
        }

        private void OnDestroy()
        {
            _faceGenerator?.Dispose();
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

        private void ToggleRulesSheet()
        {
            if (_rulesSheet == null) return;
            bool nextState = !_rulesSheet.IsReading;
            _rulesSheet.SetReading(nextState, _mainCamera);
            if (nextState)
            {
                ClearHover();
                _audio?.PlayCardSlide();
            }
            else
            {
                _audio?.PlayCardPlace();
            }
        }

        private void HandleNextRoundButton()
        {
            if (_matchOver)
                ResetEntireMatch();
            else
                StartNextRound();
        }

        private void ResetEntireMatch()
        {
            _roundNumber = 0;
            _playerWins = 0;
            _dealerWins = 0;
            _playerTotalScore = 0;
            _dealerTotalScore = 0;
            _playerLives = MaxLives;
            _dealerLives = MaxLives;
            _matchOver = false;
            StartNextRound();
        }

        private void StartNextRound()
        {
            StopAllCoroutines();
            _hud?.HideRoundOver();
            _hud?.SetDutchBanner(false);

            _roundNumber++;
            _playerStartsThisRound = (_roundNumber % 2 == 1);
            _dealerCheatedThisRound = false;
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
            _initialPeekedCards.Clear();
            _dealerInitialPeekCards.Clear();
            _dealerAI.ResetForRound();

            _deck.Clear();
            _discardPile.Clear();
            _playerHand.Clear();
            _dealerHand.Clear();

            // Shuffle all 52 cards
            _deck.AddRange(_allCards);
            for (int i = _deck.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (_deck[i], _deck[j]) = (_deck[j], _deck[i]);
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

            for (int i = 0; i < 4; i++)
            {
                CardEntity pCard = PopFromDeck();
                pCard.Owner = CardOwner.PlayerHand;
                pCard.IsFaceUp = false;
                _playerHand.Add(pCard);
                RepositionHand(_playerHand, true, 0.24f);
                _audio?.PlayCardSlide();
                yield return new WaitForSeconds(0.15f);

                CardEntity dCard = PopFromDeck();
                dCard.Owner = CardOwner.DealerHand;
                dCard.IsFaceUp = false;
                _dealerHand.Add(dCard);
                RepositionHand(_dealerHand, false, 0.24f);
                _audio?.PlayCardSlide();
                yield return new WaitForSeconds(0.15f);
            }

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
                _audio?.PlayCardSlide();

            // Enter Initial Peek phase (player chooses 2 cards to inspect once!)
            _phase = GamePhase.InitialPeek;
            RefreshUI();
        }

        private void Update()
        {
            HandleKeyboardShortcuts();
            HandleMouseHoverAndClick();
        }

        private void HandleKeyboardShortcuts()
        {
            if (Keyboard.current == null) return;

            if (Keyboard.current.hKey.wasPressedThisFrame)
            {
                ToggleRulesSheet();
                return;
            }

            if (_rulesSheet != null && _rulesSheet.IsReading)
            {
                if (Keyboard.current.escapeKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame)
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
            if (Mouse.current == null || _mainCamera == null) return;

            bool leftClick = Mouse.current.leftButton.wasPressedThisFrame;
            bool rightClick = Mouse.current.rightButton.wasPressedThisFrame;

            // If currently holding up the physical Rules Sheet, any click puts it back down onto the table
            if (_rulesSheet != null && _rulesSheet.IsReading)
            {
                if (leftClick || rightClick)
                    ToggleRulesSheet();
                return;
            }

            bool pointerOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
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

            if (Physics.Raycast(ray, out RaycastHit hit, 10f))
            {
                hitCard = hit.collider.GetComponentInParent<CardEntity>();
                if (hitCard == null && _dutchBell != null && hit.collider.GetComponentInParent<DutchBell>() == _dutchBell)
                    hitBell = true;
                else if (hitCard == null && _rulesSheet != null && hit.collider.GetComponentInParent<RulesSheet>() == _rulesSheet)
                    hitRules = true;
            }

            // Update hover visuals & hint text
            UpdateHoverState(hitCard, hitBell, hitRules);

            if (!leftClick && !rightClick) return;

            // Right-click on Player's own card = Attempt Matching Discard during Player's turn!
            if (rightClick && hitCard != null && hitCard.Owner == CardOwner.PlayerHand)
            {
                if (CanPlayerAttemptMatchThrow())
                {
                    StartCoroutine(ResolvePlayerMatchAttempt(hitCard));
                }
                return;
            }

            if (!leftClick) return;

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
            if (hitBell && CanPlayerCallDutch())
            {
                HandlePlayerCallDutch();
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
            _hud?.SetHoverHint("");
        }

        private void UpdateHoverState(CardEntity hitCard, bool hitBell, bool hitRules)
        {
            if (_hoveredCard != null && _hoveredCard != hitCard)
                _hoveredCard.SetHover(false);

            _hoveredCard = hitCard;

            if (_dutchBell != null)
            {
                _hoveredBell = hitBell;
                _dutchBell.SetHover(hitBell && CanPlayerCallDutch());
            }

            if (_rulesSheet != null)
            {
                _hoveredRulesSheet = hitRules;
                _rulesSheet.SetHover(hitRules);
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
                            hint = $"Twoja karta #{hitCard.HandIndex + 1} — [PPM] Rzuć na stos, jeśli pasuje do {GetTopDiscardCode()}";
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
                            hint = $"Twoja karta #{hitCard.HandIndex + 1} — [PPM] Rzuć na stos, jeśli pasuje do {GetTopDiscardCode()}";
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
                        _audio?.PlayCardSlide();
                        RefreshUI();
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
            _audio?.PlayCardPlace();
            yield return new WaitForSeconds(0.38f);

            // Round begins by flipping the top deck card face-up onto the Discard Pile!
            CardEntity starter = PopFromDeck();
            if (starter != null)
            {
                PushToDiscard(starter, 0.30f);
                _audio?.PlayCardSlide();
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
        }

        private IEnumerator PlayerDrawFromDeckRoutine()
        {
            _isResolvingAction = true;

            EnsureDeckHasCards();
            CardEntity drawn = PopFromDeck();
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
            _audio?.PlayCardSlide();

            yield return new WaitForSeconds(0.26f);

            _isResolvingAction = false;
            _phase = GamePhase.PlayerHoldingDrawnCard;
            RefreshUI();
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
            _audio?.PlayCardSlide();

            yield return new WaitForSeconds(0.26f);

            _isResolvingAction = false;
            _phase = GamePhase.PlayerHoldingDiscardCard;
            RefreshUI();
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

            EnterPlayerTurnEnd();
        }

        private void EnterPlayerTurnEnd()
        {
            _phase = GamePhase.PlayerTurnEnd;
            RefreshUI();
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
            _audio?.PlayCardSlide();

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
                    RefreshUI();
                    return true;

                case CardRank.Queen:
                    if (_playerHand.Count == 0 && _dealerHand.Count == 0)
                        return false;
                    _audio?.PlayAbility();
                    _phase = GamePhase.PlayerAbilityQueenSelectAny;
                    _hud?.ShowToast("PRZYWILEJ DAMY! Kliknij dowolną kartę na stole, aby ją podejrzeć.", new Color(0.48f, 0.18f, 0.44f, 0.95f), 3.4f);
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
                }

                _audio?.PlayCardSlide();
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
            _audio?.PlayCardSlide();

            yield return new WaitForSeconds(0.28f);
            _isResolvingAction = false;
            _phase = GamePhase.PlayerAbilityQueenViewing;
            RefreshUI();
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
            _audio?.PlayCardPlace();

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
                _dealerHand.Remove(match);
                _dealerAI.ForgetCard(match);
                PushToDiscard(match, 0.28f);
                RepositionHand(_dealerHand, false, 0.25f);
                _audio?.PlayCardPlace();
                _hud?.ShowToast($"DEALER RZUCIŁ PASUJĄCĄ KARTĘ ({match.Data.GetPolishName()})!", new Color(0.55f, 0.28f, 0.12f, 0.95f), 2.8f);
                yield return new WaitForSeconds(0.55f);
                _isResolvingAction = false;

                yield return StartCoroutine(ResolveDealerSpecialAbilityRoutine(match));
            }
        }

        private IEnumerator DealerTurnRoutine()
        {
            _phase = GamePhase.DealerTurn;
            RefreshUI();

            _dealerAI.OnDealerTurnStart(_dealerHand);

            yield return new WaitForSeconds(0.70f);

            // Wait if player is mid-match throw or resolving a match-triggered ability!
            while (_isResolvingAction || IsPlayerInAbilityPhase()) yield return null;

            // 0. DESPERATE DEALER CHEAT (once per round when Dealer has 1 life and Player has >1 life; NEVER during Dutch!)
            if (IsDealerCheatModeActive && !_dutchCalled && !_dealerCheatedThisRound && _turnCount >= 2)
            {
                if (_turnCount >= 3 || Random.value < 0.72f)
                {
                    yield return StartCoroutine(ExecuteDealerBrazenCheatRoutine());
                }
            }

            // 1. Check if Dealer wants to call "Dutch!"
            if (!_dutchCalled && _dealerAI.ShouldCallDutch(_dealerHand, _playerHand, _turnCount))
            {
                _dutchCalled = true;
                _dutchCalledByPlayer = false;
                _finalTurnPending = true;

                _dutchBell?.Ring();
                _audio?.PlayDutchBell();
                _fpCamera?.TriggerShake(0.016f);

                _hud?.SetDutchBanner(true, "DEALER OGŁOSIŁ DUTCH!  Masz ostatnią turę!");
                _hud?.ShowToast("DEALER OGŁASZA DUTCH! Masz jedną ostatnią turę!", new Color(0.72f, 0.16f, 0.20f, 0.96f), 3.8f);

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
                dealerHeld.Owner = CardOwner.HeldByDealer;
                dealerHeld.IsFaceUp = true;
                dealerHeld.MoveTo(new Vector3(0f, _tableTopY + 0.18f, 0.42f), Quaternion.Euler(-38f, 0f, 0f), 0.28f, 0.06f);
                _audio?.PlayCardSlide();
                _hud?.ShowToast($"Dealer pobiera ze stosu: {dealerHeld.Data.GetPolishName()}", null, 2.4f);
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
                dealerHeld.Owner = CardOwner.HeldByDealer;
                dealerHeld.IsFaceUp = false;
                // Dealer peeks at drawn card: front faces Dealer (+Z), back faces Player (-Z)
                dealerHeld.MoveTo(new Vector3(0f, _tableTopY + 0.18f, 0.56f), Quaternion.Euler(52f, 0f, 0f), 0.28f, 0.06f);
                _audio?.PlayCardSlide();
            }

            yield return new WaitForSeconds(0.75f);
            while (_isResolvingAction || IsPlayerInAbilityPhase()) yield return null;

            // 3. Decide: swap into Dealer's hand OR discard directly
            int swapSlot = _dealerAI.ChooseSwapSlot(_dealerHand, dealerHeld.Data, mustSwap: takeDiscard);

            CardEntity discardedByDealer;
            if (swapSlot >= 0 && swapSlot < _dealerHand.Count)
            {
                CardEntity oldCard = _dealerHand[swapSlot];
                _dealerHand[swapSlot] = dealerHeld;
                dealerHeld.Owner = CardOwner.DealerHand;
                dealerHeld.IsFaceUp = false;

                _dealerAI.ForgetCard(oldCard);
                _dealerAI.MemorizeCard(dealerHeld);

                RepositionHand(_dealerHand, false, 0.30f);
                PushToDiscard(oldCard, 0.30f);
                _audio?.PlayCardPlace();
                discardedByDealer = oldCard;
                _hud?.ShowToast($"Dealer wymienił kartę i odrzucił: {oldCard.Data.GetPolishName()}", null, 2.5f);
            }
            else
            {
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
                        target.MoveTo(liftPos, tiltToDealer, 0.28f, 0.04f);

                        string whose = target.Owner == CardOwner.DealerHand ? "swoją kartę" : "TWOJĄ kartę";
                        _hud?.ShowToast($"DEALER UŻYWA DAMY! Podgląda {whose}...", new Color(0.48f, 0.18f, 0.44f, 0.95f), 2.8f);

                        yield return new WaitForSeconds(0.95f);

                        target.FlashHighlight(Color.clear, false);
                        RepositionHand(_playerHand, true, 0.25f);
                        RepositionHand(_dealerHand, false, 0.25f);
                        _audio?.PlayCardPlace();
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
            yield return new WaitForSeconds(0.35f);
            RestoreLampLighting();
        }

        /// <summary>
        /// Shameless, open once-per-round cheat when Dealer is on its last life (1) while Player has >1 life.
        /// Never runs during Dutch! Always respects MaxHandSize = 5.
        /// Picks the most devastating brazen move:
        ///   1) Brazen Swap: steals Player's actual lowest card and shoves Dealer's worst card onto Player (no Jack!).
        ///   2) Sleeve Dig: shoves Dealer's worst card into the bottom of the Deck and pulls the lowest card in the Deck!
        ///   3) Illegal Dump + Hand Scramble: brazenly tosses Dealer's worst card onto Discard without matching and scrambles 2 Player cards!
        /// </summary>
        private IEnumerator ExecuteDealerBrazenCheatRoutine()
        {
            if (_dealerHand.Count == 0) yield break;

            _dealerCheatedThisRound = true;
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

                dealerWorst.FlashHighlight(RedHighlight, true);
                playerBest.FlashHighlight(RedHighlight, true);
                _hud?.ShowToast(
                    $"DEALER OSZUKUJE! Bezczelnie zabiera Twoją najlepszą kartę i wciska Ci swój śmieć!",
                    new Color(0.66f, 0.08f, 0.12f, 0.98f),
                    4.0f
                );

                // Briefly lift both cards shamelessly in front of the player
                dealerWorst.MoveTo(dealerWorst.transform.position + Vector3.up * 0.16f, CardEntity.GetFlatRotation(false, 180f), 0.25f, 0.04f);
                playerBest.MoveTo(playerBest.transform.position + Vector3.up * 0.16f, CardEntity.GetFlatRotation(false, 0f), 0.25f, 0.04f);
                _audio?.PlayCardSlide();
                yield return new WaitForSeconds(0.45f);

                // Swap them straight across the table
                _playerHand[pIdx] = dealerWorst;
                _dealerHand[dIdx] = playerBest;
                dealerWorst.Owner = CardOwner.PlayerHand;
                playerBest.Owner = CardOwner.DealerHand;
                dealerWorst.IsFaceUp = false;
                playerBest.IsFaceUp = false;

                _dealerAI.MemorizeCard(playerBest);
                _dealerAI.NotePlayerPublicCard(dealerWorst);

                RepositionHand(_playerHand, true, 0.42f);
                RepositionHand(_dealerHand, false, 0.42f);
                _audio?.PlayCardPlace();
                yield return new WaitForSeconds(0.65f);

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
                _deck.RemoveAt(bestDeckIdx);

                int dIdx = _dealerHand.IndexOf(dealerWorst);
                dealerWorst.FlashHighlight(RedHighlight, true);
                sleeveCard.FlashHighlight(RedHighlight, true);

                _hud?.ShowToast(
                    "DEALER OSZUKUJE! Wyciąga kartę z rękawa, a swoją wysoką wpycha pod talię!",
                    new Color(0.66f, 0.08f, 0.12f, 0.98f),
                    4.0f
                );

                // Shove Dealer's worst card to the bottom of the deck
                dealerWorst.Owner = CardOwner.Deck;
                dealerWorst.IsFaceUp = false;
                _dealerAI.ForgetCard(dealerWorst);
                _deck.Insert(0, dealerWorst);
                dealerWorst.MoveTo(GetDeckSlotPosition(0), CardEntity.GetFlatRotation(false, 0f), 0.34f, 0.07f);

                // Pull the lowest deck card shamelessly into Dealer's hand
                _dealerHand[dIdx] = sleeveCard;
                sleeveCard.Owner = CardOwner.DealerHand;
                sleeveCard.IsFaceUp = false;
                _dealerAI.MemorizeCard(sleeveCard);

                _audio?.PlayCardSlide();
                RepositionHand(_dealerHand, false, 0.42f);
                yield return new WaitForSeconds(0.75f);

                // Tidy deck stack heights
                for (int i = 0; i < _deck.Count; i++)
                    _deck[i].MoveTo(GetDeckSlotPosition(i), CardEntity.GetFlatRotation(false, Random.Range(-1.2f, 1.2f)), 0.2f, 0f);

                dealerWorst.FlashHighlight(Color.clear, false);
                sleeveCard.FlashHighlight(Color.clear, false);
            }
            // CHEAT 3: ILLEGAL DUMP + PLAYER HAND SCRAMBLE
            else if (dealerWorst != null && _dealerHand.Count >= 2)
            {
                dealerWorst.FlashHighlight(RedHighlight, true);
                _hud?.ShowToast(
                    $"DEALER OSZUKUJE! Bezczelnie wyrzuca {dealerWorst.Data.GetPolishName()} na stos i miesza Twoje karty!",
                    new Color(0.66f, 0.08f, 0.12f, 0.98f),
                    4.0f
                );

                _dealerHand.Remove(dealerWorst);
                _dealerAI.ForgetCard(dealerWorst);
                PushToDiscard(dealerWorst, 0.32f);
                RepositionHand(_dealerHand, false, 0.28f);
                _audio?.PlayCardPlace();
                yield return new WaitForSeconds(0.42f);
                dealerWorst.FlashHighlight(Color.clear, false);

                // Shamelessly scramble 2 of the Player's cards to ruin their memory!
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
                    RepositionHand(_playerHand, true, 0.38f);
                    yield return new WaitForSeconds(0.55f);

                    ca.FlashHighlight(Color.clear, false);
                    cb.FlashHighlight(Color.clear, false);
                }
            }

            RestoreLampLighting();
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

        // ==================== ROUND END & SCORING ====================

        private IEnumerator ResolveRoundOverRoutine()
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
            _audio?.PlayCardSlide();
            yield return new WaitForSeconds(0.40f);

            // Flip all Dealer cards face-up
            for (int i = 0; i < _dealerHand.Count; i++)
            {
                _dealerHand[i].IsFaceUp = true;
                _dealerHand[i].SetSelected(false);
                _dealerHand[i].SetHover(false);
            }
            RepositionHand(_dealerHand, false, 0.35f);
            _audio?.PlayCardSlide();
            yield return new WaitForSeconds(0.65f);

            int playerRaw = SumHand(_playerHand);
            int dealerRaw = SumHand(_dealerHand);
            int playerRoundPts = playerRaw;
            int dealerRoundPts = dealerRaw;

            bool playerWonRound;
            bool failedDutch = false;

            // Rule #1: Failed Dutch Penalty (+10 pts & caller loses round on tie or worse!)
            if (_dutchCalledByPlayer)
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

            string title;
            if (_matchOver)
            {
                if (_dealerLives <= 0)
                {
                    title = "ZWYCIĘSTWO W MECZU!";
                    _audio?.PlayWin();
                }
                else
                {
                    title = "PORAŻKA W MECZU!";
                    _audio?.PlayLose();
                }
            }
            else if (playerWonRound)
            {
                title = failedDutch
                    ? "WYGRAŁEŚ! NIEUDANY DUTCH DEALERA (+10 KARY)"
                    : "WYGRAŁEŚ RUNDĘ! (DEALER TRACI ŻYCIE)";
                _audio?.PlayWin();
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
                else
                {
                    _audio?.PlayLose();
                }
            }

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

            _isResolvingAction = false;
            RefreshUI();
            _hud?.SetPrompt(_matchOver ? "KONIEC MECZU" : "KONIEC RUNDY", "Wszystkie karty odkryte na stole.");
            _hud?.ShowRoundOver(title, subtitle, sb.ToString(), isMatchOver: _matchOver);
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
            return top;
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
                _deck.Count
            );
        }

        private void RefreshUI()
        {
            RefreshScoreboardOnly();
            _dutchBell?.SetInteractable(CanPlayerCallDutch());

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
                        "Pobierz kartę z Zakrytej Talii lub Odkrytego Stosu • [PPM] na swoją kartę = rzuć pasującą • [D] / Dzwonek = DUTCH!"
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
                            : $"Możesz rzucić pasującą kartę na {GetTopDiscardCode()} ([PPM]) albo kliknąć ZAKOŃCZ TURĘ [Spacja]."
                    );
                    break;

                case GamePhase.DealerTurn:
                    _hud.SetPrompt(
                        "TURA DEALERA",
                        "Dealer wykonuje swój ruch..."
                    );
                    break;
            }
        }
    }
}
