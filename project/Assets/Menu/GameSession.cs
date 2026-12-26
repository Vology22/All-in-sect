using System.Net;
using System.Net.Sockets;
using System.Globalization;
using UnityEngine;

namespace AllInSect
{
    public static class GameSession
    {
        public const string MenuScene = "MainMenu";
        public const string TableScene = "SampleScene";
        public const string OnlineAddress = "https://194.226.54.176";
        public const int LanPort = 7777;

        private const string AccountTokenKey = "allinsect.accountToken";
        private const string AccountServerKey = "allinsect.accountServer";
        private const string VolumeKey = "allinsect.volume";
        private const string VoiceVolumeKey = "allinsect.voiceVolume";
        private const string FullscreenKey = "allinsect.fullscreen";
        private const string DisplayDefaultsKey = "allinsect.displayDefaultsV2";
        private const string LanNameKey = "allinsect.lanName";

        private static bool autoJoin, returnToLobby;
        private static string lanAddress, lanToken, onlineRoute;
        private static string connectionNotice;

        public static bool IsLan { get; private set; }
        public static string Address => (IsLan ? lanAddress : onlineRoute) ?? "";
        public static string SessionToken => IsLan ? lanToken ?? "" : OnlineSessionToken;
        internal static string OnlineSessionToken
        {
            get
            {
                string token = AccountTokenStore.Read();
                if (!string.IsNullOrEmpty(token) || PlayerPrefs.GetString(AccountServerKey) != OnlineAddress)
                    return token;
                token = PlayerPrefs.GetString(AccountTokenKey, "");
                if (string.IsNullOrEmpty(token)) return "";
                SaveAccount(token);
                return AccountTokenStore.Read();
            }
        }
        public static string LanHostIp { get; private set; }
        public static string LanHostAddress { get; private set; }
        public static string LanName => PlayerPrefs.GetString(LanNameKey, "");
        public static string RoomId { get; set; }
        public static string CharacterId { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetTransientState()
        {
            IsLan = false;
            autoJoin = returnToLobby = false;
            CharacterId = null;
            onlineRoute = null;
            connectionNotice = null;
            ClearLanSession();
        }

        public static void SelectLan(bool useLan)
        {
            if (IsLan != useLan) RoomId = null;
            IsLan = useLan;
        }

        internal static void SetOnlineRoute(string address) => onlineRoute = address;

        public static bool TryLanIp(string value, out string address)
        {
            address = "";
            if (!IPAddress.TryParse(value?.Trim(), out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                return false;
            var bytes = ip.GetAddressBytes();
            if (!(bytes[0] == 10 || bytes[0] == 127
                || bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31
                || bytes[0] == 192 && bytes[1] == 168
                || bytes[0] == 169 && bytes[1] == 254))
                return false;

            address = ip.ToString();
            return true;
        }

        public static bool TryLanEndpoint(string value, out string address, out int port)
        {
            address = "";
            port = LanPort;
            var input = value?.Trim() ?? "";
            int separator = input.IndexOf(':');
            if (separator < 0) return TryLanIp(input, out address);
            return int.TryParse(input.Substring(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out port)
                && port is > 0 and <= 65535 && TryLanIp(input.Substring(0, separator), out address);
        }

        public static string LanUrl(string ip, int port = LanPort) => $"http://{ip}:{port}";

        public static void SaveAccount(string token)
        {
            AccountTokenStore.Save(token);
            PlayerPrefs.DeleteKey(AccountServerKey);
            PlayerPrefs.DeleteKey(AccountTokenKey);
            PlayerPrefs.Save();
        }

        public static void SaveLanSession(string address, string token, string ip, int port, string name)
        {
            IsLan = true;
            lanAddress = address;
            lanToken = token;
            LanHostIp = ip;
            LanHostAddress = port == LanPort ? ip : $"{ip}:{port}";
            PlayerPrefs.SetString(LanNameKey, name);
            PlayerPrefs.Save();
        }

        public static void ClearSession()
        {
            if (IsLan) ClearLanSession();
            else
            {
                ClearOnlineAccount();
                RoomId = null;
            }
        }

        internal static void ClearOnlineAccount()
        {
            AccountTokenStore.Delete();
            PlayerPrefs.DeleteKey(AccountServerKey);
            PlayerPrefs.DeleteKey(AccountTokenKey);
            PlayerPrefs.Save();
        }

        private static void ClearLanSession()
        {
            lanAddress = lanToken = LanHostIp = LanHostAddress = null;
            RoomId = null;
        }

        public static float Volume
        {
            get => PlayerPrefs.GetFloat(VolumeKey, 0.8f);
            set => PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value));
        }

        public static float VoiceVolume
        {
            get => PlayerPrefs.GetFloat(VoiceVolumeKey, 1.5f);
            set => PlayerPrefs.SetFloat(VoiceVolumeKey, Mathf.Clamp(value, 0, 2));
        }

        public static bool Fullscreen
        {
            get => PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) == 1;
            set => PlayerPrefs.SetInt(FullscreenKey, value ? 1 : 0);
        }

        public static void RequestAutoJoin() => autoJoin = true;

        public static bool ConsumeAutoJoin()
        {
            var value = autoJoin;
            autoJoin = false;
            return value;
        }

        public static void RequestLobby() => returnToLobby = true;

        public static bool ConsumeLobby()
        {
            var value = returnToLobby;
            returnToLobby = false;
            return value;
        }

        internal static void RecordConnectionLoss(string notice)
        {
            if (IsLan)
            {
                ClearLanSession();
                IsLan = false;
            }
            else onlineRoute = null;
            RoomId = CharacterId = null;
            autoJoin = returnToLobby = false;
            connectionNotice = notice;
        }

        internal static string ConsumeConnectionNotice()
        {
            var notice = connectionNotice;
            connectionNotice = null;
            return notice;
        }

        public static void ApplySettings()
        {
            AudioListener.volume = Volume;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (!PlayerPrefs.HasKey(DisplayDefaultsKey))
            {
                var display = Screen.currentResolution;
                bool fullscreen = Fullscreen;
                float windowScale = Mathf.Min(1, display.width / 1920f, display.height / 1080f);
                int width = fullscreen ? display.width : Mathf.RoundToInt(1920 * windowScale);
                int height = fullscreen ? display.height : Mathf.RoundToInt(1080 * windowScale);
                Screen.SetResolution(width, height, fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
                PlayerPrefs.SetInt(DisplayDefaultsKey, 1);
                PlayerPrefs.Save();
                return;
            }
#endif
            Screen.fullScreen = Fullscreen;
        }
    }
}
