using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace DutchGame
{
    public sealed class IntroCutsceneController : MonoBehaviour
    {
        [Tooltip("Zaimportowany film intro. Bez filmu przejście do gry nastąpi po załadowaniu sceny.")]
        [SerializeField] private VideoClip _introVideo;
        [SerializeField] private AudioClip _introVoiceover;

        private const double VoiceoverStartSeconds = 18d;

        private VideoPlayer _videoPlayer;
        private bool _videoFinished;

        private IEnumerator Start()
        {
            var canvas = StartupScreenUI.CreateCanvas(transform);

            // Hold activation so gameplay Awake/Start and audio cannot interrupt the video.
            var gameLoad = SceneManager.LoadSceneAsync("Assets/_Scenes/DutchGame.unity", LoadSceneMode.Single);
            gameLoad.allowSceneActivation = false;

            if (_introVideo != null)
                yield return PlayIntro(canvas);

            // Activate as soon as the intro ends and the background load is ready.
            gameLoad.allowSceneActivation = true;
        }

        private IEnumerator PlayIntro(RectTransform canvas)
        {
            var audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;

            var voiceoverSource = gameObject.AddComponent<AudioSource>();
            voiceoverSource.playOnAwake = false;
            voiceoverSource.spatialBlend = 0f;
            voiceoverSource.clip = _introVoiceover;

            _videoPlayer = gameObject.AddComponent<VideoPlayer>();
            _videoPlayer.playOnAwake = false;
            _videoPlayer.isLooping = false;
            _videoPlayer.source = VideoSource.VideoClip;
            _videoPlayer.clip = _introVideo;
            _videoPlayer.renderMode = VideoRenderMode.APIOnly;
            _videoPlayer.aspectRatio = VideoAspectRatio.FitInside;
            _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            // The intro uses the first audio track, when present.
            if (_introVideo.audioTrackCount > 0)
            {
                _videoPlayer.controlledAudioTrackCount = 1;
                _videoPlayer.EnableAudioTrack(0, true);
                _videoPlayer.SetTargetAudioSource(0, audioSource);
            }
            _videoPlayer.loopPointReached += OnVideoFinished;
            _videoPlayer.errorReceived += OnVideoError;
            _videoPlayer.Prepare();

            float prepareDeadline = Time.realtimeSinceStartup + 15f;
            while (!_videoPlayer.isPrepared && !_videoFinished && Time.realtimeSinceStartup < prepareDeadline)
                yield return null;

            if (!_videoPlayer.isPrepared || _videoFinished)
            {
                if (!_videoFinished)
                    Debug.LogWarning("Nie udało się przygotować cutscenki w ciągu 15 sekund. Przechodzę do gry.", this);
                _videoPlayer.Stop();
                yield break;
            }

            var videoRect = StartupScreenUI.CreateRect(canvas, "Video", Vector2.zero, Vector2.zero);
            videoRect.anchorMin = Vector2.zero;
            videoRect.anchorMax = Vector2.one;
            videoRect.offsetMin = videoRect.offsetMax = Vector2.zero;
            var image = videoRect.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            image.enabled = false;
            var aspect = videoRect.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            aspect.aspectRatio = (float)_videoPlayer.width / Mathf.Max(1f, _videoPlayer.height);

            bool voiceoverPlayed = false;
            _videoPlayer.Play();
            while (!_videoFinished)
            {
                image.texture = _videoPlayer.texture;
                image.enabled = image.texture != null;
                if (!voiceoverPlayed && _introVoiceover != null && _videoPlayer.isPlaying
                    && _videoPlayer.time >= VoiceoverStartSeconds)
                {
                    voiceoverPlayed = true;
                    voiceoverSource.Play();
                }
                yield return null;
            }

            // Keep the last frame visible until the game scene replaces the intro.
            _videoPlayer.Pause();
        }

        private void OnVideoFinished(VideoPlayer player)
        {
            _videoFinished = true;
        }

        private void OnVideoError(VideoPlayer player, string message)
        {
            Debug.LogWarning($"Nie można odtworzyć cutscenki: {message}. Przechodzę do gry.", this);
            _videoFinished = true;
        }

        private void OnDestroy()
        {
            if (_videoPlayer == null) return;
            _videoPlayer.loopPointReached -= OnVideoFinished;
            _videoPlayer.errorReceived -= OnVideoError;
        }
    }
}
