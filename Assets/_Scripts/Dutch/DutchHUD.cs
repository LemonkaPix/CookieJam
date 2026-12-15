using System;
using UnityEngine;
using UnityEngine.UI;

namespace DutchGame
{
    /// <summary>
    /// Minimalist, atmospheric First-Person HUD for Dutch:
    /// - Persistent Scoreboard (Round, Lives, Points, Card Counts)
    /// - Phase Banner & Contextual Polish Prompts
    /// - Toast Event Notifications
    /// - Contextual Action Buttons (Zakończ turę, Odrzuć, Zakryj, Pomiń)
    /// - Round Over / Match Over Breakdown Modal
    /// (Dutch call = [D] / physical Brass Bell; Match throw = LPM; Rules = physical paper sheet on the table.)
    /// </summary>
    public class DutchHUD : MonoBehaviour
    {
        public event Action OnDiscardHeldClicked;
        public event Action OnConfirmPeekClicked;
        public event Action OnEndTurnClicked;
        public event Action OnSkipAbilityClicked;
        public event Action OnNextRoundClicked;
        public event Action OnResetMatchClicked;
        public event Action OnStartTutorialClicked;
        public event Action OnSkipTutorialClicked;
        public event Action OnAbortTutorialClicked;
        public event Action OnSkipStoryClicked;

        private Font _uiFont;
        private Canvas _canvas;
        private CanvasGroup _interactionGroup;

        // Scoreboard
        private Text _roundTitleText;
        private Text _playerScoreText;
        private Text _dealerScoreText;
        private Text _dutchStatusText;
        private Image _dutchStatusBg;

        // Top Prompt & Toast
        private Text _phaseTitleText;
        private Text _instructionText;
        private Text _toastText;
        private Image _toastBg;
        private float _toastTimer;

        // Hover Tooltip
        private Text _hoverText;
        private Image _hoverBg;

        // Bottom Action Buttons
        private Button _btnDiscardHeld;
        private Button _btnConfirmPeek;
        private Text _btnConfirmPeekLabel;
        private Button _btnEndTurn;
        private Button _btnSkipAbility;

        // Round Over Panel
        private GameObject _roundOverPanel;
        private Text _roundOverTitle;
        private Text _roundOverSubtitle;
        private Text _roundOverBreakdown;
        private Button _btnNextRound;
        private Text _btnNextRoundLabel;
        private Button _btnResetMatch;

        // Startup Tutorial Prompt & Active Tutorial UI
        private GameObject _startupTutorialOverlay;
        private Button _btnAbortTutorial;
        private Button _btnSkipStory;

        private static readonly Color PanelBg = new Color(0.06f, 0.065f, 0.08f, 0.86f);
        private static readonly Color GoldAccent = new Color(0.86f, 0.69f, 0.30f, 1f);
        private static readonly Color EmeraldAccent = new Color(0.18f, 0.56f, 0.36f, 1f);
        private static readonly Color TextLight = new Color(0.95f, 0.93f, 0.88f, 1f);
        private static readonly Color TextMuted = new Color(0.72f, 0.70f, 0.65f, 1f);

        private void Awake()
        {
            _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_uiFont == null)
                _uiFont = Font.CreateDynamicFontFromOSFont(new[] { "Liberation Sans", "DejaVu Sans", "Arial" }, 18);

            BuildUI();
        }

        public void SetPaused(bool paused)
        {
            _interactionGroup.interactable = !paused;
            _interactionGroup.blocksRaycasts = !paused;
        }

        private void Update()
        {
            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.deltaTime;
                if (_toastTimer <= 0f && _toastBg != null)
                    _toastBg.gameObject.SetActive(false);
            }
        }

        public void UpdateScoreboard(
            int roundNum,
            bool playerStartsRound,
            int playerLives,
            int dealerLives,
            int maxLives,
            int playerWins,
            int playerTotalPts,
            int dealerWins,
            int dealerTotalPts,
            int playerCardCount,
            int dealerCardCount,
            int deckCount,
            bool isTutorial = false)
        {
            string starterStr = playerStartsRound ? "Gracz" : "Dealer";
            if (_roundTitleText != null)
            {
                _roundTitleText.text = isTutorial
                    ? $"TUTORIAL  •  BEZ UTRATY ŻYĆ  (Talia: {deckCount})"
                    : $"DUTCH  •  RUNDA {roundNum}  (Start: {starterStr} | Talia: {deckCount})";
            }

            string pHearts = FormatLives(playerLives, maxLives);
            string dHearts = FormatLives(dealerLives, maxLives);

            if (_playerScoreText != null)
                _playerScoreText.text = $"GRACZ  {pHearts}   |   {playerTotalPts} pkt   |   Kart: {playerCardCount}   (Wygr: {playerWins})";

            if (_dealerScoreText != null)
                _dealerScoreText.text = $"DEALER {dHearts}   |   {dealerTotalPts} pkt   |   Kart: {dealerCardCount}   (Wygr: {dealerWins})";
        }

        private string FormatLives(int lives, int maxLives)
        {
            string s = "";
            for (int i = 0; i < maxLives; i++)
                s += i < lives ? "♥" : "♡";
            return s;
        }

        public void SetDutchBanner(bool active, string message = "")
        {
            if (_dutchStatusBg == null) return;
            _dutchStatusBg.gameObject.SetActive(active);
            if (_dutchStatusText != null)
                _dutchStatusText.text = message;
        }

        public void SetPrompt(string title, string instruction)
        {
            if (_phaseTitleText != null)
                _phaseTitleText.text = title;
            if (_instructionText != null)
                _instructionText.text = instruction;
        }

        public void ShowToast(string message, Color? bgColor = null, float duration = 3.0f)
        {
            if (_toastBg == null || _toastText == null) return;
            _toastText.text = message;
            _toastBg.color = bgColor ?? new Color(0.14f, 0.12f, 0.08f, 0.94f);
            _toastBg.gameObject.SetActive(true);
            _toastTimer = duration;
        }

        public void SetHoverHint(string hint)
        {
            if (_hoverBg == null || _hoverText == null) return;
            bool show = !string.IsNullOrEmpty(hint);
            _hoverBg.gameObject.SetActive(show);
            if (show)
                _hoverText.text = hint;
        }

        public void SetActionButtons(
            bool showDiscardHeld,
            bool showConfirmPeek,
            string confirmPeekLabel,
            bool showEndTurn,
            bool showSkipAbility)
        {
            if (_btnDiscardHeld != null) _btnDiscardHeld.gameObject.SetActive(showDiscardHeld);
            if (_btnConfirmPeek != null)
            {
                _btnConfirmPeek.gameObject.SetActive(showConfirmPeek);
                if (_btnConfirmPeekLabel != null && !string.IsNullOrEmpty(confirmPeekLabel))
                    _btnConfirmPeekLabel.text = confirmPeekLabel;
            }
            if (_btnEndTurn != null) _btnEndTurn.gameObject.SetActive(showEndTurn);
            if (_btnSkipAbility != null) _btnSkipAbility.gameObject.SetActive(showSkipAbility);
        }

        public void ShowRoundOver(
            string title,
            string subtitle,
            string breakdown,
            bool isMatchOver = false,
            string primaryButtonLabel = null,
            bool hideResetButton = false)
        {
            if (_roundOverPanel == null) return;
            _roundOverTitle.text = title;
            _roundOverSubtitle.text = subtitle;
            _roundOverBreakdown.text = breakdown;

            if (_btnNextRoundLabel != null)
                _btnNextRoundLabel.text = !string.IsNullOrEmpty(primaryButtonLabel)
                    ? primaryButtonLabel
                    : (isMatchOver ? "NOWY MECZ" : "NASTĘPNA RUNDA");

            if (_btnResetMatch != null)
                _btnResetMatch.gameObject.SetActive(!hideResetButton);

            if (_btnNextRound != null)
            {
                RectTransform rt = _btnNextRound.GetComponent<RectTransform>();
                rt.anchoredPosition = hideResetButton ? new Vector2(0f, 18f) : new Vector2(-120f, 18f);
                rt.sizeDelta = hideResetButton ? new Vector2(300f, 48f) : new Vector2(220f, 48f);
            }

            _roundOverPanel.SetActive(true);
        }

        public void HideRoundOver()
        {
            if (_roundOverPanel != null)
                _roundOverPanel.SetActive(false);
        }

        public void ShowStartupTutorialPrompt()
        {
            if (_startupTutorialOverlay != null)
                _startupTutorialOverlay.SetActive(true);
        }

        public void HideStartupTutorialPrompt()
        {
            if (_startupTutorialOverlay != null)
                _startupTutorialOverlay.SetActive(false);
        }

        public void SetStorySkipVisible(bool visible)
        {
            if (_btnSkipStory != null)
                _btnSkipStory.gameObject.SetActive(visible);
        }

        public void SetTutorialUI(bool active, string stepInstruction = "")
        {
            if (_btnAbortTutorial != null)
                _btnAbortTutorial.gameObject.SetActive(active);
        }

        private void BuildUI()
        {
            GameObject canvasGo = new GameObject("DutchHUD_Canvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 10;
            _interactionGroup = canvasGo.AddComponent<CanvasGroup>();

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            RectTransform root = canvasGo.GetComponent<RectTransform>();

            // 1. TOP-LEFT SCOREBOARD removed per user request; keep Dutch status pill cleanly at top-left
            GameObject dutchPill = CreatePanel(root, "DutchStatusPill", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -24f), new Vector2(360f, 44f), new Color(0.68f, 0.14f, 0.18f, 0.94f));
            _dutchStatusBg = dutchPill.GetComponent<Image>();
            _dutchStatusText = CreateText(dutchPill.transform, "DutchStatusText", "OGŁOSZONO DUTCH!", 19, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(340f, 40f), stretch: true);
            dutchPill.SetActive(false);

            // Top-center info panels (PhaseBanner & Toast) intentionally omitted:
            // that space is now reserved for the borderless Dealer Dialogue overlay.

            // 3. HOVER TOOLTIP (ABOVE BOTTOM BUTTONS)
            GameObject hoverGo = CreatePanel(root, "HoverTooltip", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 102f), new Vector2(680f, 38f), new Color(0.05f, 0.055f, 0.07f, 0.84f));
            _hoverBg = hoverGo.GetComponent<Image>();
            _hoverText = CreateText(hoverGo.transform, "HoverText", "", 17, FontStyle.Normal, GoldAccent, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, stretch: true);
            hoverGo.SetActive(false);

            // 4. BOTTOM ACTION BAR
            GameObject bar = new GameObject("BottomActionBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            bar.transform.SetParent(root, false);
            RectTransform barRt = bar.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0.5f, 0f);
            barRt.anchorMax = new Vector2(0.5f, 0f);
            barRt.pivot = new Vector2(0.5f, 0f);
            barRt.anchoredPosition = new Vector2(0f, 24f);
            barRt.sizeDelta = new Vector2(960f, 62f);

            HorizontalLayoutGroup hlg = bar.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 18f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            _btnConfirmPeek = CreateLayoutButton(bar.transform, "BtnConfirmPeek", "ZAKRYJ KARTY [SPACJA]", new Vector2(310f, 56f), EmeraldAccent, Color.white, () => OnConfirmPeekClicked?.Invoke(), out _btnConfirmPeekLabel);
            _btnDiscardHeld = CreateLayoutButton(bar.transform, "BtnDiscardHeld", "ODRZUĆ NA STOS [SPACJA]", new Vector2(280f, 56f), new Color(0.62f, 0.22f, 0.22f, 0.95f), Color.white, () => OnDiscardHeldClicked?.Invoke(), out _);
            _btnEndTurn = CreateLayoutButton(bar.transform, "BtnEndTurn", "ZAKOŃCZ TURĘ [SPACJA]", new Vector2(290f, 56f), EmeraldAccent, Color.white, () => OnEndTurnClicked?.Invoke(), out _);
            _btnSkipAbility = CreateLayoutButton(bar.transform, "BtnSkip", "POMIŃ PRZYWILEJ", new Vector2(220f, 56f), new Color(0.24f, 0.24f, 0.28f, 0.92f), TextLight, () => OnSkipAbilityClicked?.Invoke(), out _);

            SetActionButtons(false, false, "", false, false);

            // 5. ROUND OVER MODAL
            _roundOverPanel = CreatePanel(root, "RoundOverModal", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(780f, 250f), new Color(0.05f, 0.055f, 0.075f, 0.95f));
            AddOutline(_roundOverPanel, GoldAccent);

            _roundOverTitle = CreateText(_roundOverPanel.transform, "ROTitle", "KONIEC RUNDY!", 30, FontStyle.Bold, GoldAccent, TextAnchor.MiddleCenter, new Vector2(0f, -12f), new Vector2(740f, 42f), anchorTopCenter: true);
            _roundOverSubtitle = CreateText(_roundOverPanel.transform, "ROSubtitle", "Gracz: 8 pkt   vs   Dealer: 15 pkt", 22, FontStyle.Bold, TextLight, TextAnchor.MiddleCenter, new Vector2(0f, -56f), new Vector2(740f, 34f), anchorTopCenter: true);
            _roundOverBreakdown = CreateText(_roundOverPanel.transform, "ROBreakdown", "", 16, FontStyle.Normal, TextMuted, TextAnchor.UpperCenter, new Vector2(0f, -94f), new Vector2(740f, 80f), anchorTopCenter: true);

            _btnNextRound = CreateButton(_roundOverPanel.transform, "BtnNextRound", "NASTĘPNA RUNDA", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-120f, 18f), new Vector2(220f, 48f), EmeraldAccent, Color.white, () => OnNextRoundClicked?.Invoke());
            _btnNextRoundLabel = _btnNextRound.GetComponentInChildren<Text>();
            _btnResetMatch = CreateButton(_roundOverPanel.transform, "BtnReset", "NOWY MECZ", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(120f, 18f), new Vector2(210f, 48f), new Color(0.24f, 0.24f, 0.28f, 0.95f), TextLight, () => OnResetMatchClicked?.Invoke());

            _roundOverPanel.SetActive(false);

            // 6. TOP-RIGHT SKIP TUTORIAL BUTTON
            _btnAbortTutorial = CreateButton(root, "BtnAbortTutorial", "POMIŃ TUTORIAL", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(210f, 44f), new Color(0.20f, 0.16f, 0.16f, 0.92f), TextLight, () => OnAbortTutorialClicked?.Invoke());
            AddOutline(_btnAbortTutorial.gameObject, new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.45f));
            _btnAbortTutorial.gameObject.SetActive(false);

            _btnSkipStory = CreateButton(root, "BtnSkipStory", "POMIŃ FABUŁĘ", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(210f, 44f), new Color(0.20f, 0.16f, 0.16f, 0.92f), TextLight, () => OnSkipStoryClicked?.Invoke());
            AddOutline(_btnSkipStory.gameObject, new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.45f));
            _btnSkipStory.gameObject.SetActive(false);

            // 7. STARTUP TUTORIAL CHOICE MODAL
            _startupTutorialOverlay = new GameObject("StartupTutorialOverlay", typeof(RectTransform), typeof(Image));
            _startupTutorialOverlay.transform.SetParent(root, false);
            RectTransform ovRt = _startupTutorialOverlay.GetComponent<RectTransform>();
            ovRt.anchorMin = Vector2.zero;
            ovRt.anchorMax = Vector2.one;
            ovRt.offsetMin = Vector2.zero;
            ovRt.offsetMax = Vector2.zero;
            _startupTutorialOverlay.GetComponent<Image>().color = new Color(0.02f, 0.02f, 0.03f, 0.72f);

            GameObject modal = CreatePanel(_startupTutorialOverlay.transform, "StartupTutorialModal", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(740f, 310f), new Color(0.055f, 0.055f, 0.07f, 0.97f));
            modal.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);
            AddOutline(modal, GoldAccent);

            CreateText(modal.transform, "TutTitle", "PIERWSZY RAZ PRZY STOLE?", 30, FontStyle.Bold, GoldAccent, TextAnchor.MiddleCenter, new Vector2(0f, -26f), new Vector2(680f, 44f), anchorTopCenter: true);
            CreateText(
                modal.transform,
                "TutDesc",
                "Czy chcesz rozegrać krótki, interaktywny Tutorial z Dealerem?\nPoznasz wszystkie zasady w jednej rundzie treningowej —\ncałkowicie za darmo, bez utraty żyć.",
                19,
                FontStyle.Normal,
                TextLight,
                TextAnchor.MiddleCenter,
                new Vector2(0f, -84f),
                new Vector2(660f, 110f),
                anchorTopCenter: true
            );

            Button btnYes = CreateButton(modal.transform, "BtnYesTutorial", "TAK — ZAGRAJ TUTORIAL", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-148f, 34f), new Vector2(280f, 54f), EmeraldAccent, Color.white, () => OnStartTutorialClicked?.Invoke());
            AddOutline(btnYes.gameObject, new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.55f));
            Button btnNo = CreateButton(modal.transform, "BtnNoTutorial", "NIE — ZACZNIJ GRĘ", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(158f, 34f), new Vector2(250f, 54f), new Color(0.22f, 0.22f, 0.26f, 0.96f), TextLight, () => OnSkipTutorialClicked?.Invoke());
            AddOutline(btnNo.gameObject, new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.35f));

            _startupTutorialOverlay.SetActive(false);
        }

        private GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = anchorMax;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = color;
            return go;
        }

        private void AddOutline(GameObject go, Color color)
        {
            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(1.5f, -1.5f);
        }

        private Text CreateText(Transform parent, string name, string content, int fontSize, FontStyle style, Color color, TextAnchor alignment, Vector2 pos, Vector2 size, bool stretch = false, bool anchorTopCenter = false)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();

            if (stretch)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(10f, 4f);
                rt.offsetMax = new Vector2(-10f, -4f);
            }
            else if (anchorTopCenter)
            {
                rt.anchorMin = new Vector2(0.5f, 1f);
                rt.anchorMax = new Vector2(0.5f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.anchoredPosition = pos;
                rt.sizeDelta = size;
            }
            else
            {
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = pos;
                rt.sizeDelta = size;
            }

            Text txt = go.GetComponent<Text>();
            txt.font = _uiFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = alignment;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        private Button CreateButton(Transform parent, string name, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Color bgColor, Color txtColor, Action onClick)
        {
            GameObject go = CreatePanel(parent, name, anchorMin, anchorMax, pos, size, bgColor);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            ColorBlock cb = btn.colors;
            cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            btn.colors = cb;
            btn.onClick.AddListener(() => onClick?.Invoke());

            CreateText(go.transform, "Label", label, 18, FontStyle.Bold, txtColor, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, stretch: true);
            return btn;
        }

        private Button CreateLayoutButton(Transform parent, string name, string label, Vector2 size, Color bgColor, Color txtColor, Action onClick, out Text labelText)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = bgColor;
            AddOutline(go, new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.55f));

            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            labelText = CreateText(go.transform, "Label", label, 18, FontStyle.Bold, txtColor, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, stretch: true);
            return btn;
        }
    }
}
