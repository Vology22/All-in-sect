using System;
using System.Collections;
using System.Net.NetworkInformation;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

namespace AllInSect
{
    public sealed partial class MainMenu
    {
        [Header("Local network")]
        [SerializeField] private GameObject lanView;
        [SerializeField] private TMP_InputField lanNameInput;
        [SerializeField] private TMP_InputField lanIpInput;
        [SerializeField] private TMP_Text lanMessage;
        [SerializeField] private GameObject onlineEconomy;
        [SerializeField] private GameObject lanLobbyControls;
        [SerializeField] private TMP_Text lanRoomAddress;
        [SerializeField] private TMP_Text leaveLobbyLabel;

        public void OpenLan()
        {
            if (accountBusy) return;
            if (!GameSession.IsLan)
            {
                GameSession.SelectLan(true);
                ResetLobby();
            }
            OpenSelectedLobby();
        }

        public void HostLan()
        {
            if (accountBusy || !TryLanName(out var name)) return;
            string address;
            try { address = LanServerHost.FindAddress(); }
            catch (NetworkInformationException) { address = null; }
            if (string.IsNullOrEmpty(address))
            {
                lanMessage.text = "Connect this PC to a local Wi-Fi or Ethernet network.";
                return;
            }

            accountBusy = true;
            lanMessage.text = "Starting the local server…";
            StartCoroutine(StartLanHost(address, name));
        }

        public void JoinLan()
        {
            if (accountBusy || !TryLanName(out var name)) return;
            if (!GameSession.TryLanEndpoint(lanIpInput.text, out var address, out var port))
            {
                lanMessage.text = "Enter the host's address, including the port if shown.";
                return;
            }

            accountBusy = true;
            lanMessage.text = "Connecting to the host…";
            StartCoroutine(LoginLan(GameSession.LanUrl(address, port), address, port, name, () => accountBusy = false));
        }

        public void CopyLanIp()
        {
            if (string.IsNullOrEmpty(GameSession.LanHostAddress)) return;
            GUIUtility.systemCopyBuffer = GameSession.LanHostAddress;
            lobbyMessage.text = "Host address copied.";
        }

        private IEnumerator StartLanHost(string ip, string name)
        {
            var instanceId = Guid.NewGuid().ToString("N");
            try
            {
                var port = LanServerHost.FindHostingPort(ip);
                if (port == 0)
                {
                    lanMessage.text = "No local hosting port is available. Check the network and ports 7777–7792.";
                    yield break;
                }
                yield return LanServerHost.Start(ip, port, instanceId, error => lanMessage.text = error);
                if (!LanServerHost.IsRunning)
                {
                    if (lanMessage.text == "Starting the local server…")
                        lanMessage.text = "The local server could not start.";
                    yield break;
                }

                var address = GameSession.LanUrl("127.0.0.1", port);
                var until = Time.realtimeSinceStartup + 12;
                bool ready = false;
                while (LanServerHost.IsRunning && Time.realtimeSinceStartup < until)
                {
                    using var request = UnityWebRequest.Get(address + "/lan/status");
                    request.timeout = 1;
                    request.redirectLimit = 0;
                    yield return request.SendWebRequest();
                    if (request.result == UnityWebRequest.Result.Success &&
                        JsonUtility.FromJson<LanStatus>(request.downloadHandler.text)?.instanceId == instanceId)
                    {
                        ready = true;
                        break;
                    }
                    yield return new WaitForSecondsRealtime(.25f);
                }

                if (!ready)
                {
                    lanMessage.text = $"The local server did not start on port {port}. Try hosting again.";
                    yield break;
                }
                yield return LoginLan(address, ip, port, name);
            }
            finally
            {
                accountBusy = false;
                if (string.IsNullOrEmpty(GameSession.SessionToken)) LanServerHost.Stop();
            }

            if (!string.IsNullOrEmpty(GameSession.SessionToken)) CreateRoom();
        }

        private IEnumerator LoginLan(string address, string ip, int port, string name, Action done = null)
        {
            yield return AccountRequest(address, "POST", "/lan/session",
                JsonUtility.ToJson(new GuestInput { username = name }), "", body =>
                {
                    var auth = JsonUtility.FromJson<AuthResponse>(body);
                    if (string.IsNullOrEmpty(auth?.token))
                    {
                        lanMessage.text = "The host did not return a local session.";
                        return;
                    }

                    GameSession.SaveLanSession(address, auth.token, ip, port, name);
                    ResetLobby();
                    OpenSelectedLobby();
                }, (status, error) => lanMessage.text = status == 0
                    ? $"Could not reach the host on port {port}. Check the address and the host's firewall."
                    : error, done, timeout: 8);
        }

        private bool TryLanName(out string name)
        {
            name = lanNameInput.text.Trim();
            if (name.Length >= 3) return true;
            lanMessage.text = "Enter a nickname of at least 3 characters.";
            return false;
        }

        private void UpdateLobbyMode()
        {
            onlineEconomy.SetActive(!GameSession.IsLan);
            lanLobbyControls.SetActive(GameSession.IsLan);
            if (GameSession.IsLan)
                lanRoomAddress.text = $"HOST  {GameSession.LanHostAddress}";
            leaveLobbyLabel.text = !GameSession.IsLan ? "SIGN OUT" :
                LanServerHost.IsRunning ? "STOP HOSTING" : "LEAVE LAN";
        }

        [Serializable] private sealed class GuestInput { public string username; }
        [Serializable] private sealed class LanStatus { public string instanceId; }
    }
}
