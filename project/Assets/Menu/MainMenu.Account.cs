using System;
using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace AllInSect
{
    public sealed partial class MainMenu
    {
        [Header("Authentication and BRS")]
        [SerializeField] private TMP_InputField emailInput;
        [SerializeField] private TMP_InputField usernameInput;
        [SerializeField] private TMP_InputField passwordInput;
        [SerializeField] private TMP_InputField brsInput;
        [SerializeField] private TMP_Text authMessage;
        [SerializeField] private TMP_Text brsMessage;

        [Header("Lobby")]
        [SerializeField] private TMP_Text onlineLabel;
        [SerializeField] private TMP_Text walletLabel;
        [SerializeField] private TMP_Text roomLabel;
        [SerializeField] private TMP_Text lobbyMessage;
        [SerializeField] private Button claimButton;
        [SerializeField] private Button enterRoomButton;
        [SerializeField] private Button previousRoomButton;
        [SerializeField] private Button nextRoomButton;

        private AccountProfile profile;
        private RoomInfo[] rooms = Array.Empty<RoomInfo>();
        private string selectedRoom;
        private bool accountBusy, lobbyPending, onlineConnecting;
        private float refreshAt;

        public void Register() => SubmitAuth(true);
        public void SignIn() => SubmitAuth(false);

        public void OpenBrs()
        {
            brsMessage.text = "";
            Show(brsView);
        }

        public void OpenBrsWebsite() => Application.OpenURL("https://grade.sfedu.ru/");
        public void PreviousRoom() => SelectRoom(-1);
        public void NextRoom() => SelectRoom(1);

        public void OpenPlay()
        {
            if (GameSession.IsLan)
            {
                if (accountBusy) return;
                GameSession.SelectLan(false);
                ResetLobby();
            }
            OpenSelectedLobby();
            if (!onlineConnecting && string.IsNullOrEmpty(GameSession.Address))
                StartCoroutine(ConnectOnlineView());
        }

        private IEnumerator ConnectOnlineView()
        {
            var status = currentView == authView ? authMessage : lobbyMessage;
            status.text = "Connecting…";
            yield return ResolveOnlineRoute();
            if (GameSession.IsLan) yield break;
            status.text = string.IsNullOrEmpty(GameSession.Address) ? OnlineConnection.Unavailable : "";
        }

        private IEnumerator ResolveOnlineRoute()
        {
            if (onlineConnecting)
            {
                yield return new WaitUntil(() => !onlineConnecting);
                yield break;
            }
            if (GameSession.IsLan || !string.IsNullOrEmpty(GameSession.Address)) yield break;

            onlineConnecting = true;
            yield return OnlineConnection.Resolve(GameSession.SetOnlineRoute);
            onlineConnecting = false;
            refreshAt = 0;
            if (!GameSession.IsLan && string.IsNullOrEmpty(GameSession.Address)) onlineLabel.text = "OFFLINE";
        }

        private void OpenSelectedLobby()
        {
            if (string.IsNullOrEmpty(GameSession.SessionToken))
            {
                Show(GameSession.IsLan ? lanView : authView);
                return;
            }

            RefreshLobbyView();
            Show(playView);
            refreshAt = 0;
        }

        private void SubmitAuth(bool register)
        {
            if (accountBusy || GameSession.IsLan) return;
            var input = new LoginInput
            {
                email = emailInput.text.Trim(),
                username = usernameInput.text.Trim(),
                password = passwordInput.text
            };
            passwordInput.text = "";
            authMessage.text = "Connecting…";
            accountBusy = true;
            StartCoroutine(AuthenticateOnline(input, register));
        }

        private IEnumerator AuthenticateOnline(LoginInput input, bool register)
        {
            yield return ResolveOnlineRoute();
            if (string.IsNullOrEmpty(GameSession.Address))
            {
                authMessage.text = OnlineConnection.Unavailable;
                accountBusy = false;
                yield break;
            }
            yield return AccountRequest(GameSession.Address, "POST", register ? "/auth/register" : "/auth/login",
                JsonUtility.ToJson(input), "", body =>
                {
                    var auth = JsonUtility.FromJson<AuthResponse>(body);
                    if (string.IsNullOrEmpty(auth?.token))
                    {
                        authMessage.text = "The server did not return a session.";
                        return;
                    }
                    GameSession.SaveAccount(auth.token);
                    authMessage.text = "";
                    OpenSelectedLobby();
                }, (status, message) =>
                {
                    authMessage.text = message;
                    if (CanReconnect(status)) GameSession.SetOnlineRoute(null);
                }, () => accountBusy = false);
        }

        private void TickAccount()
        {
            if (currentView == mainView || currentView == settingsView || currentView == rulesView || accountBusy || lobbyPending
                || Time.unscaledTime < refreshAt || string.IsNullOrEmpty(GameSession.Address))
                return;
            refreshAt = Time.unscaledTime + 10;
            lobbyPending = true;
            var token = GameSession.SessionToken;
            StartCoroutine(PollLobby(token));
        }

        private IEnumerator PollLobby(string token)
        {
            var address = GameSession.Address;
            int timeout = GameSession.IsLan ? 8 : 20;
            if (string.IsNullOrEmpty(token))
            {
                yield return AccountRequest(address, "GET", "/online", null, "", body =>
                {
                    if (address == GameSession.Address && string.IsNullOrEmpty(GameSession.SessionToken))
                        onlineLabel.text = $"ONLINE  {JsonUtility.FromJson<LobbyResponse>(body).online}";
                }, (_, _) => { if (address == GameSession.Address) onlineLabel.text = "OFFLINE"; });
            }
            else
            {
                yield return AccountRequest(address, "GET", "/me", null, token,
                    body =>
                    {
                        if (token != GameSession.SessionToken || accountBusy) return;
                        profile = JsonUtility.FromJson<AccountProfile>(body);
                        RefreshLobbyView();
                    }, (status, message) => SessionFailure(token, status, message), timeout: timeout);

                if (token == GameSession.SessionToken && address == GameSession.Address)
                    yield return AccountRequest(address, "GET", "/rooms", null, token, body =>
                    {
                        if (token != GameSession.SessionToken) return;
                        var lobby = JsonUtility.FromJson<LobbyResponse>(body);
                        rooms = lobby.rooms ?? Array.Empty<RoomInfo>();
                        onlineLabel.text = $"{(GameSession.IsLan ? "LAN" : "ONLINE")}  {lobby.online}";
                        RefreshLobbyView();
                    }, (status, message) => SessionFailure(token, status, message), timeout: timeout);
            }
            lobbyPending = false;
        }

        private void SessionFailure(string token, long status, string message)
        {
            if (token != GameSession.SessionToken) return;
            if (status == 401)
            {
                var lan = GameSession.IsLan;
                GameSession.ClearSession();
                ResetLobby();
                if (lan)
                {
                    LanServerHost.Stop();
                    lanMessage.text = message;
                    if (currentView == playView || currentView == characterView) Show(lanView);
                }
                else
                {
                    authMessage.text = message;
                    if (currentView == playView || currentView == brsView || currentView == characterView) Show(authView);
                }
            }
            else
            {
                if (GameSession.IsLan && CanReconnect(status))
                {
                    LanServerHost.Stop();
                    GameSession.RecordConnectionLoss("The LAN host is no longer reachable.");
                    ResetLobby();
                    ShowHomeWithNotice();
                    return;
                }
                onlineLabel.text = "OFFLINE";
                if (currentView == playView) lobbyMessage.text = message;
                if (!GameSession.IsLan && CanReconnect(status))
                {
                    GameSession.SetOnlineRoute(null);
                    if (!onlineConnecting) StartCoroutine(ConnectOnlineView());
                }
            }
        }

        private static bool CanReconnect(long status) => status is 0 or 502 or 503 or 504;

        private void ResetLobby()
        {
            profile = null;
            rooms = Array.Empty<RoomInfo>();
            selectedRoom = null;
            onlineLabel.text = GameSession.IsLan ? "LAN  —" : "ONLINE  —";
            lobbyMessage.text = "";
            refreshAt = 0;
            RefreshLobbyView();
        }

        public void SignOut()
        {
            var token = GameSession.SessionToken;
            if (accountBusy || string.IsNullOrEmpty(token)) return;
            if (GameSession.IsLan && LanServerHost.IsRunning)
            {
                FinishSignOut();
                return;
            }
            if (string.IsNullOrEmpty(GameSession.Address))
            {
                FinishSignOut("Signed out on this device.");
                return;
            }
            accountBusy = true;
            RefreshLobbyView();
            StartCoroutine(AccountRequest(GameSession.Address, "POST", "/auth/logout", null, token,
                _ => FinishSignOut(), (_, _) => FinishSignOut("Signed out on this device."),
                () => accountBusy = false));
        }

        private void FinishSignOut(string message = "")
        {
            GameSession.ClearSession();
            ResetLobby();
            if (GameSession.IsLan)
            {
                LanServerHost.Stop();
                lanMessage.text = message;
                Show(lanView);
            }
            else
            {
                authMessage.text = message;
                Show(authView);
            }
        }

        public void ImportBrs()
        {
            if (accountBusy) return;
            var value = brsInput.text.Trim();
            brsInput.text = "";
            if (value.Length == 0)
            {
                brsMessage.text = "Enter your permanent BRS token.";
                return;
            }
            RunAccountAction("/brs/import", JsonUtility.ToJson(new TokenInput { token = value }), body =>
            {
                profile = JsonUtility.FromJson<AccountProfile>(body);
                RefreshLobbyView();
                lobbyMessage.text = "BRS results imported.";
                Show(playView);
            }, brsMessage);
        }

        public void ClaimChips()
        {
            RunAccountAction("/chips/claim", null, body =>
            {
                var claim = JsonUtility.FromJson<ClaimResponse>(body);
                profile = claim.profile;
                RefreshLobbyView();
                lobbyMessage.text = $"+{claim.chips} chips";
            }, lobbyMessage);
        }

        public void CreateRoom()
        {
            RunAccountAction("/rooms", null, body =>
            {
                var room = JsonUtility.FromJson<RoomInfo>(body);
                if (Array.FindIndex(rooms, item => item.id == room.id) < 0)
                {
                    Array.Resize(ref rooms, rooms.Length + 1);
                    rooms[^1] = room;
                }
                selectedRoom = room.id;
                RefreshLobbyView();
            }, lobbyMessage);
        }

        private void SelectRoom(int direction)
        {
            int index = Array.FindIndex(rooms, room => room.id == selectedRoom);
            int next = index + direction;
            if (next >= 0 && next < rooms.Length) selectedRoom = rooms[next].id;
            RefreshLobbyView();
        }

        private void RefreshLobbyView()
        {
            UpdateLobbyMode();
            walletLabel.text = profile == null ? (GameSession.IsLan ? "Loading player…" : "Loading account…") :
                GameSession.IsLan ? $"{profile.username}   ·   {profile.balance:N0} CHIPS\nLocal practice chips" :
                $"{profile.username}   ·   {profile.balance:N0} CHIPS\n{(profile.semesterId == 0 ? "" : $"Semester {profile.semesterId} · ")}" +
                (profile.weeklyChips > 0
                    ? $"{profile.weeklyChips:N0} per week" + (profile.canClaim ? "" : $" · next claim {profile.nextWeek}")
                    : "Import BRS results to unlock weekly chips");
            claimButton.interactable = profile != null && profile.canClaim && !accountBusy;
            int index = Array.FindIndex(rooms, room => room.id == selectedRoom);
            if (index < 0 && rooms.Length > 0)
            {
                index = 0;
                selectedRoom = rooms[0].id;
            }
            roomLabel.text = index < 0 ? "No tables open" :
                $"{rooms[index].name}   ·   {rooms[index].players}/{rooms[index].capacity}   ({index + 1}/{rooms.Length})";
            previousRoomButton.interactable = index > 0;
            nextRoomButton.interactable = index >= 0 && index < rooms.Length - 1;
            enterRoomButton.interactable = !accountBusy && index >= 0 && profile != null
                && (profile.balance > 0 || !string.IsNullOrEmpty(rooms[index].yourCharacter))
                && (rooms[index].players < rooms[index].capacity || !string.IsNullOrEmpty(rooms[index].yourCharacter));
            if (currentView == characterView) RefreshCharacterChoice();
        }

        private void RunAccountAction(string route, string body, Action<string> success, TMP_Text statusLabel)
        {
            var token = GameSession.SessionToken;
            if (accountBusy || string.IsNullOrEmpty(token)) return;
            accountBusy = true;
            statusLabel.text = "Working…";
            RefreshLobbyView();
            StartCoroutine(AccountRequest(GameSession.Address, "POST", route, body, token, response =>
            {
                statusLabel.text = "";
                success(response);
            }, (status, message) =>
            {
                statusLabel.text = message;
                SessionFailure(token, status, message);
            }, () =>
            {
                accountBusy = false;
                refreshAt = 0;
                RefreshLobbyView();
            }));
        }

        private static IEnumerator AccountRequest(string address, string method, string route, string body, string token,
            Action<string> success, Action<long, string> failure, Action done = null, int timeout = 20)
        {
            using var request = new UnityWebRequest(address + route, method) { timeout = timeout, redirectLimit = 0 };
            request.downloadHandler = new DownloadHandlerBuffer();
            if (body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            if (!string.IsNullOrEmpty(token)) request.SetRequestHeader("Authorization", "Bearer " + token);
            yield return request.SendWebRequest();
            try
            {
                if (request.result == UnityWebRequest.Result.Success) success(request.downloadHandler.text);
                else failure(request.responseCode, ReadAccountError(request));
            }
            finally
            {
                done?.Invoke();
            }
        }

        private static string ReadAccountError(UnityWebRequest request)
        {
            var body = request.downloadHandler.text;
            if (!string.IsNullOrEmpty(body) && body.TrimStart().StartsWith("{", StringComparison.Ordinal))
            {
                var error = JsonUtility.FromJson<AccountError>(body);
                if (!string.IsNullOrEmpty(error?.error)) return error.error;
            }
            return request.responseCode == 429 ? "Too many attempts. Try again in a minute." : "Could not complete the request.";
        }

        [Serializable] private sealed class LoginInput { public string email, username, password; }
        [Serializable] private sealed class TokenInput { public string token; }
        [Serializable] private sealed class AuthResponse { public string token; }
        [Serializable] private sealed class AccountError { public string error; }
        [Serializable] private sealed class ClaimResponse { public int chips; public AccountProfile profile; }
        [Serializable]
        private sealed class AccountProfile
        {
            public string username, nextWeek;
            public int balance, weeklyChips, semesterId;
            public bool canClaim;
        }
        [Serializable]
        private sealed class RoomInfo
        {
            public string id, name, yourCharacter;
            public int players, capacity;
            public string[] takenCharacters;
        }
        [Serializable] private sealed class LobbyResponse { public int online; public RoomInfo[] rooms; }
    }
}
