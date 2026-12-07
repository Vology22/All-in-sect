using System;
using System.Linq;
using TMPro;
using UnityEngine;

namespace AllInSect
{
    public sealed partial class MainMenu
    {
        [Header("Admin menu")]
        [SerializeField] private GameObject adminView;
        [SerializeField] private GameObject adminUnlockForm;
        [SerializeField] private GameObject adminSignInButton;
        [SerializeField] private GameObject adminTools;
        [SerializeField] private TMP_InputField adminKeyInput;
        [SerializeField] private TMP_InputField adminPlayerInput;
        [SerializeField] private TMP_Text adminStatus;
        [SerializeField] private TMP_Text adminOnlineCount;
        [SerializeField] private TMP_Text adminOnlinePlayers;
        [SerializeField] private TMP_Text adminClearLabel;

        private int adminPresses;
        private bool adminBusy;
        private string adminKey, adminUsername, confirmClearFor;
        private AdminChange retryAdminChange;

        private void CountAdminPress()
        {
            if (++adminPresses != 5) return;
            ClearAdminAccess();
            Show(adminView);
            adminStatus.text = string.IsNullOrEmpty(GameSession.OnlineSessionToken)
                ? "Sign in to your online account first." : "Enter the server admin key.";
        }

        public void UnlockAdmin()
        {
            if (adminBusy) return;
            string key = adminKeyInput.text.Trim();
            if (key.Length != 64)
            {
                adminStatus.text = "Enter the 64-character admin key.";
                return;
            }
            adminKeyInput.text = "";
            SendAdminRequest(key);
        }

        public void RefreshAdmin() => SendAdminRequest(adminKey);
        public void GrantAdminChips() => ChangeAdminPlayer("grant");
        public void AllowAdminBrsAccess() => ChangeAdminPlayer("allow");
        public void RecalculateAdminBrs() => ChangeAdminPlayer("recalculate");

        public void PlayAgainstBot()
        {
            string token = GameSession.OnlineSessionToken;
            if (adminBusy || string.IsNullOrEmpty(adminKey) || string.IsNullOrEmpty(token)) return;
            adminBusy = true;
            ResetClearConfirmation();
            adminStatus.text = "Starting practice…";
            StartCoroutine(AccountRequest(GameSession.OnlineAddress, "POST", "/admin/practice", null, token,
                body =>
                {
                    var room = JsonUtility.FromJson<RoomInfo>(body);
                    if (string.IsNullOrEmpty(room?.id) || string.IsNullOrEmpty(room.yourCharacter))
                    {
                        adminStatus.text = "The practice table did not return a seat.";
                        return;
                    }
                    GameSession.SelectLan(false);
                    GameSession.SetOnlineRoute(GameSession.OnlineAddress);
                    EnterTable(room.id, room.yourCharacter);
                }, (status, error) => AdminRequestFailed(token, status, error),
                () => adminBusy = false, timeout: 8, adminKey: adminKey));
        }

        public void ClearAdminBalance()
        {
            if (adminBusy || string.IsNullOrEmpty(adminKey)) return;
            var target = AdminTarget;
            if (!string.Equals(confirmClearFor, target, StringComparison.OrdinalIgnoreCase))
            {
                confirmClearFor = target;
                adminClearLabel.text = "CONFIRM ZERO";
                adminStatus.text = $"Clear {target}'s balance? Automatic credit can resume next week.";
                return;
            }
            ChangeAdminPlayer("clear");
        }

        private string AdminTarget => string.IsNullOrWhiteSpace(adminPlayerInput.text)
            ? adminUsername : adminPlayerInput.text.Trim();

        private void ChangeAdminPlayer(string action)
        {
            if (adminBusy || string.IsNullOrEmpty(adminKey)) return;
            var target = AdminTarget;
            ResetClearConfirmation();
            var change = retryAdminChange;
            if (change == null || change.action != action || !string.Equals(change.username, target, StringComparison.OrdinalIgnoreCase))
                change = new AdminChange { username = target, action = action, requestId = Guid.NewGuid().ToString("D") };
            SendAdminRequest(adminKey, change);
        }

        private void SendAdminRequest(string key, AdminChange change = null)
        {
            string token = GameSession.OnlineSessionToken;
            if (adminBusy || string.IsNullOrEmpty(key) || string.IsNullOrEmpty(token)) return;

            adminBusy = true;
            ResetClearConfirmation();
            adminStatus.text = "Working…";
            bool readOnly = change == null;
            StartCoroutine(AccountRequest(GameSession.OnlineAddress, readOnly ? "GET" : "POST", "/admin",
                readOnly ? null : JsonUtility.ToJson(change), token,
                body =>
                {
                    if (!readOnly) retryAdminChange = null;
                    adminKey = key;
                    var state = JsonUtility.FromJson<AdminState>(body);
                    adminUsername = state.username;
                    var players = state.players ?? Array.Empty<AdminPlayer>();
                    adminOnlineCount.text = $"PLAYERS ONLINE   {players.Length}";
                    adminOnlinePlayers.text = players.Length == 0 ? "No players online."
                        : string.Join("\n", players.Select(player => $"{player.username}   ·   {player.balance:N0} chips"));
                    adminStatus.text = state.target == null ? "" : DescribeAdminPlayer(state.target);
                    ShowAdminState();
                }, (status, error) =>
                {
                    if (!readOnly)
                        retryAdminChange = CanReconnect(status) ? change : null;
                    AdminRequestFailed(token, status, !readOnly && CanReconnect(status)
                        ? "Connection lost. Retry the same action to confirm it." : error);
                }, () => adminBusy = false, timeout: 8, adminKey: key));
        }

        private void AdminRequestFailed(string token, long status, string message)
        {
            if (status == 401 && token == GameSession.OnlineSessionToken) GameSession.ClearOnlineAccount();
            if (status == 401 || status == 403)
            {
                adminKey = null;
                ShowAdminState();
            }
            adminStatus.text = message;
        }

        private static string DescribeAdminPlayer(AdminPlayer player)
        {
            string brs = player.brsImported ? $"{player.weeklyChips:N0} chips/week" : "BRS not imported";
            if (player.brsAccessOverride) brs += " · room access allowed";
            return $"{player.username} · {player.balance:N0} chips\n{brs}";
        }

        private void ResetClearConfirmation()
        {
            confirmClearFor = null;
            adminClearLabel.text = "CLEAR BALANCE";
        }

        private void ShowAdminState()
        {
            bool signedIn = !string.IsNullOrEmpty(GameSession.OnlineSessionToken);
            adminUnlockForm.SetActive(signedIn && adminKey == null);
            adminSignInButton.SetActive(!signedIn);
            adminTools.SetActive(adminKey != null);
        }

        private void ClearAdminAccess()
        {
            adminKey = adminUsername = null;
            adminKeyInput.text = adminPlayerInput.text = "";
            adminOnlinePlayers.text = "";
            ResetClearConfirmation();
            ShowAdminState();
        }

        [Serializable] private sealed class AdminChange { public string action, username, requestId; }
        [Serializable] private sealed class AdminState { public string username; public AdminPlayer target; public AdminPlayer[] players; }
        [Serializable] private sealed class AdminPlayer
        {
            public string username;
            public int balance, weeklyChips;
            public bool brsImported, brsAccessOverride;
        }
    }
}
