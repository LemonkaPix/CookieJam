using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DutchGame
{
    [DefaultExecutionOrder(-1000)]
    public sealed class DutchPauseMenu : MonoBehaviour
    {
        public static bool IsPaused { get; private set; }
        public static bool BlocksGameplayInput => IsPaused || _inputBlockedFrame == Time.frameCount;

        private static int _inputBlockedFrame = -1;
        private GameObject _overlay;
        private Button _resumeButton;
        private DutchHUD _hud;
        private float _previousTimeScale;
        private bool _previousAudioPause;
        private bool _previousCursorVisible;
        private CursorLockMode _previousCursorLock;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            IsPaused = false;
            _inputBlockedFrame = -1;
        }

        private void Awake()
        {
            _hud = GetComponent<DutchHUD>();
            BuildUI();
            if (EventSystem.current == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
            }
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                SetPaused(!IsPaused);
        }

        private void SetPaused(bool paused)
        {
            if (paused == IsPaused) return;
            _inputBlockedFrame = Time.frameCount;
            if (paused)
            {
                _previousTimeScale = Time.timeScale;
                _previousAudioPause = AudioListener.pause;
                _previousCursorVisible = Cursor.visible;
                _previousCursorLock = Cursor.lockState;
                Time.timeScale = 0f;
                AudioListener.pause = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                Time.timeScale = _previousTimeScale;
                AudioListener.pause = _previousAudioPause;
                Cursor.lockState = _previousCursorLock;
                Cursor.visible = _previousCursorVisible;
                GameAudioSettings.Save();
            }

            IsPaused = paused;
            if (_hud != null) _hud.SetPaused(paused);
            if (_overlay != null) _overlay.SetActive(paused);
            EventSystem.current?.SetSelectedGameObject(paused ? _resumeButton.gameObject : null);
        }

        private void RestartGame()
        {
            SetPaused(false);
            SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().path, LoadSceneMode.Single);
        }

        private void QuitGame()
        {
            SetPaused(false);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void OnDisable()
        {
            if (IsPaused) SetPaused(false);
        }

        private void BuildUI()
        {
            _overlay = new GameObject("PauseMenu", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(Image));
            _overlay.transform.SetParent(transform, false);
            var canvas = _overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = _overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _overlay.GetComponent<Image>().color = new Color(0.015f, 0.02f, 0.03f, 0.92f);

            var panel = StartupScreenUI.CreateRect(_overlay.transform, "Panel", Vector2.zero, new Vector2(640f, 660f));
            var title = StartupScreenUI.CreateText(panel, "Title", "PAUZA", 46,
                new Vector2(0f, 260f), new Vector2(500f, 60f));
            title.fontStyle = FontStyle.Bold;
            CreateVolumeSlider(panel, "MUZYKA", 148f, GameAudioSettings.MusicVolume, GameAudioSettings.SetMusicVolume);
            CreateVolumeSlider(panel, "CAŁA GRA", 52f, GameAudioSettings.MasterVolume, GameAudioSettings.SetMasterVolume);
            _resumeButton = CreateButton(panel, "WZNÓW", -24f, () => SetPaused(false));
            CreateButton(panel, "RESTART GRY", -96f, RestartGame);
            CreateButton(panel, "WYJDŹ Z GRY", -168f, QuitGame);
            StartupScreenUI.CreateText(panel, "Hint", "ESC — WZNÓW GRĘ", 18,
                new Vector2(0f, -236f), new Vector2(500f, 32f));
            _overlay.SetActive(false);
        }

        private static Button CreateButton(Transform parent, string label, float y, UnityAction onClick)
        {
            var rect = StartupScreenUI.CreateRect(parent, label, new Vector2(0f, y), new Vector2(440f, 56f));
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.16f, 0.17f, 0.20f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);
            var text = StartupScreenUI.CreateText(rect, "Label", label, 23, Vector2.zero, rect.sizeDelta);
            text.fontStyle = FontStyle.Bold;
            return button;
        }

        private static void CreateVolumeSlider(Transform parent, string label, float y, float initialValue,
            UnityAction<float> onChange)
        {
            var text = StartupScreenUI.CreateText(parent, label, $"{label}  {Mathf.RoundToInt(initialValue * 100f)}%", 23,
                new Vector2(0f, y + 40f), new Vector2(500f, 32f));
            var rect = StartupScreenUI.CreateRect(parent, label + " Slider", new Vector2(0f, y), new Vector2(440f, 28f));
            rect.gameObject.AddComponent<Image>().color = new Color(0.16f, 0.17f, 0.20f);
            var slider = rect.gameObject.AddComponent<Slider>();

            var fill = StartupScreenUI.CreateRect(rect, "Fill", Vector2.zero, Vector2.zero);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            var fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.color = StartupScreenUI.Gold;
            fillImage.raycastTarget = false;
            slider.fillRect = fill;

            var handle = StartupScreenUI.CreateRect(rect, "Handle", Vector2.zero, new Vector2(24f, 8f));
            var handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = new Color(0.96f, 0.93f, 0.85f);
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.SetValueWithoutNotify(initialValue);
            slider.onValueChanged.AddListener(value =>
            {
                onChange(value);
                text.text = $"{label}  {Mathf.RoundToInt(value * 100f)}%";
            });
        }
    }
}
