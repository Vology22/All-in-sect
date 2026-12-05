using UnityEngine;

namespace AllInSect
{
    /// <summary>Данные, которые главное меню передаёт игровой сцене (хранятся в PlayerPrefs).</summary>
    public static class GameSession
    {
        public const string MenuScene = "MainMenu";
        public const string TableScene = "SampleScene";
        public const string DefaultAddress = "http://127.0.0.1:5077";

        private const string AddressKey = "allinsect.address";
        private const string NicknameKey = "allinsect.nickname";
        private const string VolumeKey = "allinsect.volume";
        private const string FullscreenKey = "allinsect.fullscreen";

        private static bool autoJoin;

        public static string Address
        {
            get => PlayerPrefs.GetString(AddressKey, DefaultAddress);
            set => PlayerPrefs.SetString(AddressKey, value);
        }

        public static string Nickname
        {
            get => PlayerPrefs.GetString(NicknameKey, "");
            set => PlayerPrefs.SetString(NicknameKey, value);
        }

        public static float Volume
        {
            get => PlayerPrefs.GetFloat(VolumeKey, 0.8f);
            set => PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value));
        }

        public static bool Fullscreen
        {
            get => PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) == 1;
            set => PlayerPrefs.SetInt(FullscreenKey, value ? 1 : 0);
        }

        /// <summary>Меню нажало PLAY: игровая сцена должна сразу сесть за стол.</summary>
        public static void RequestAutoJoin() => autoJoin = true;

        public static bool ConsumeAutoJoin()
        {
            var value = autoJoin;
            autoJoin = false;
            return value;
        }

        public static void ApplySettings()
        {
            AudioListener.volume = Volume;
            Screen.fullScreen = Fullscreen;
        }
    }
}
