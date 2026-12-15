using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DutchGame
{
    public sealed class StartMenuController : MonoBehaviour
    {
        private Button _startButton;

        private void Awake()
        {
            var canvas = StartupScreenUI.CreateCanvas(transform);
            var title = StartupScreenUI.CreateText(canvas, "Title", "DUTCH", 96,
                new Vector2(0f, 120f), new Vector2(700f, 140f));
            title.fontStyle = FontStyle.Bold;

            var buttonRect = StartupScreenUI.CreateRect(canvas, "Start", new Vector2(0f, -70f),
                new Vector2(320f, 72f));
            var image = buttonRect.gameObject.AddComponent<Image>();
            image.color = StartupScreenUI.Gold;
            _startButton = buttonRect.gameObject.AddComponent<Button>();
            _startButton.targetGraphic = image;
            _startButton.onClick.AddListener(StartGame);

            var label = StartupScreenUI.CreateText(buttonRect, "Label", "START", 30,
                Vector2.zero, buttonRect.sizeDelta);
            label.fontStyle = FontStyle.Bold;
            label.color = new Color(0.06f, 0.065f, 0.08f);

            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventSystem.transform.SetParent(transform, false);
        }

        private void Start()
        {
            EventSystem.current.SetSelectedGameObject(_startButton.gameObject);
        }

        private void StartGame()
        {
            if (!_startButton.interactable) return;
            _startButton.interactable = false;
            SceneManager.LoadSceneAsync("Assets/_Scenes/IntroCutscene.unity", LoadSceneMode.Single);
        }
    }
}
