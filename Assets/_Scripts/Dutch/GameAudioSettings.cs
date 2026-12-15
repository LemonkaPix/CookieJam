using UnityEngine;

namespace DutchGame
{
    public static class GameAudioSettings
    {
        private const string MasterKey = "Dutch_MasterVolume_v1";
        private const string MusicKey = "Dutch_MusicVolume_v1";

        public static float MasterVolume => AudioListener.volume;
        public static float MusicVolume { get; private set; } = 0.35f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            SetMasterVolume(PlayerPrefs.GetFloat(MasterKey, 1f));
            SetMusicVolume(PlayerPrefs.GetFloat(MusicKey, 0.35f));
        }

        public static void SetMasterVolume(float value)
        {
            AudioListener.volume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(MasterKey, AudioListener.volume);
        }

        public static void SetMusicVolume(float value)
        {
            MusicVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(MusicKey, MusicVolume);
        }

        public static void Save() => PlayerPrefs.Save();
    }
}
