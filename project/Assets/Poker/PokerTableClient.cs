using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace AllInSect
{
    public sealed class PokerTableClient : MonoBehaviour
    {
        private const float ConnectionTimeout = 8f;
        private string token, server, message;
        private bool seated, busy, looking, hiding, sentLooking, sentHiding, controlsPending, lookLocked;
        private bool monitorConnection, returningToMenu;
        private TableState table;
        private PokerStage stage;
        private PokerTableUI ui;
        private PokerTableComms comms;
        private UnityWebRequest refresh;
        private float nextRefresh, nextControls, lastServerReply, nextPingReport;
        private int sentYaw, sentPitch, pingMs;
        private long playedTableSound;

        [SerializeField] private PokerRoom room;

        private void Start()
        {
            stage = new PokerStage(transform, room);
            ui = gameObject.AddComponent<PokerTableUI>();
            ui.Initialize();
            comms = gameObject.AddComponent<PokerTableComms>();
            comms.Initialize(ui, CreateRequest);
            ui.JoinRequested += Join;
            ui.LeaveRequested += () => Send("POST", "/leave", null, _ =>
            {
                GameAudio.Play(GameAudio.Cue.PlayerLeft);
                ReturnToLobby();
            });
            ui.MenuRequested += ReturnToLobby;
            ui.ActionRequested += Act;
            if (GameSession.ConsumeAutoJoin()) Join();
        }

        private void Update()
        {
            if (stage == null || returningToMenu) return;
            if (monitorConnection && Time.unscaledTime - lastServerReply >= ConnectionTimeout)
            {
                ReturnAfterConnectionLoss(seated ? "Connection to the server was lost." : "The server did not respond in time.");
                return;
            }
            if (seated && Application.isFocused)
            {
                if (!ui.ChatOpen && !ui.EditingAmount && Input.GetKeyDown(KeyCode.Return)) ui.OpenChat();
                if (ui.ChatOpen && Input.GetKeyDown(KeyCode.Escape)) ui.CloseChat();
            }
            bool editing = ui.EditingAmount || ui.EditingChat;
            bool shortcuts = seated && Application.isFocused && !editing;
            if (shortcuts && Input.GetKeyDown(KeyCode.Q)) ui.ToggleHandGuide();
            ui.UpdateTablePanels(shortcuts && Input.GetKey(KeyCode.Tab));
            bool turning = seated && Application.isFocused && !editing && Input.GetMouseButton(1);
            if (lookLocked != turning)
            {
                lookLocked = turning;
                Cursor.lockState = turning ? CursorLockMode.Locked : CursorLockMode.None;
                Cursor.visible = !turning;
            }

            looking = seated && Application.isFocused && !editing && Input.GetKey(KeyCode.Space);
            hiding = seated && Application.isFocused && !editing && Input.GetKey(KeyCode.X);
            stage.Look(turning ? Input.GetAxisRaw("Mouse X") : 0, turning ? Input.GetAxisRaw("Mouse Y") : 0,
                seated && !editing && !ui.PointerOverChat ? Input.mouseScrollDelta.y : 0);
            stage.Tick(looking);
            ui.ShowControls(turning, looking, hiding);
            if (!seated) return;
            comms.Tick(Application.isFocused && !editing && Input.GetKey(KeyCode.V));

            int yaw = Mathf.RoundToInt(stage.HeadYaw);
            int pitch = Mathf.RoundToInt(stage.HeadPitch);
            if (!controlsPending && Time.unscaledTime >= nextControls
                && (looking != sentLooking || hiding != sentHiding || yaw != sentYaw || pitch != sentPitch
                    || pingMs > 0 && Time.unscaledTime >= nextPingReport))
                StartCoroutine(SendControls(looking, hiding, yaw, pitch, pingMs));
            if (!busy && refresh == null && Time.unscaledTime >= nextRefresh)
                StartCoroutine(Request("GET", "/table", null, ReadTable));
        }

        private void OnDestroy()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            stage?.Dispose();
        }

        private void Join()
        {
            if (busy || seated || monitorConnection) return;
            server = GameSession.Address;
            message = null;
            token = GameSession.SessionToken;
            if (string.IsNullOrEmpty(server) || string.IsNullOrEmpty(token)
                || string.IsNullOrEmpty(GameSession.RoomId) || string.IsNullOrEmpty(GameSession.CharacterId))
            {
                message = "Choose a room and character in the lobby.";
                ui.Render(null, false, message);
                return;
            }

            monitorConnection = true;
            lastServerReply = Time.unscaledTime;
            Send("POST", "/join", JsonUtility.ToJson(new JoinRequest
            {
                roomId = GameSession.RoomId, character = GameSession.CharacterId
            }), body =>
            {
                seated = true;
                sentLooking = sentHiding = false;
                ReadTable(body);
                GameAudio.Play(GameAudio.Cue.PlayerJoined);
                comms.Connect(body.name);
            });
        }

        private void ReturnToLobby()
        {
            if (returningToMenu) return;
            returningToMenu = true;
            GameSession.RequestLobby();
            SceneManager.LoadScene(GameSession.MenuScene);
        }

        private void ReturnAfterConnectionLoss(string notice)
        {
            if (returningToMenu) return;
            returningToMenu = true;
            ClearSeat();
            if (GameSession.IsLan) LanServerHost.Stop();
            GameSession.RecordConnectionLoss(notice);
            SceneManager.LoadScene(GameSession.MenuScene);
        }

        private void ReadTable(TableState state)
        {
            if (table != null && state.version < table.version) return;
            PlayTableSounds(state);
            table = state;
            stage.Show(state);
        }

        private void PlayTableSounds(TableState state)
        {
            if (state.sounds == null) return;
            foreach (var sound in state.sounds)
            {
                if (sound.id <= playedTableSound) continue;
                playedTableSound = sound.id;
                if (table == null) continue;
                switch (sound.kind)
                {
                    case "player-joined": GameAudio.Play(GameAudio.Cue.PlayerJoined); break;
                    case "player-left": GameAudio.Play(GameAudio.Cue.PlayerLeft); break;
                    case "check": GameAudio.Play(GameAudio.Cue.Check); break;
                    case "raise": GameAudio.Play(GameAudio.Cue.Raise); break;
                    case "fold": GameAudio.Play(GameAudio.Cue.Fold); break;
                    case "hand-end": GameAudio.Play(GameAudio.Cue.HandEnd); break;
                }
            }
        }

        private void ClearSeat()
        {
            seated = false;
            comms.Disconnect();
            table = null;
            playedTableSound = 0;
            stage.Clear();
        }

        private void Act(string kind, int amount = 0)
        {
            if (table is not { myTurn: true }) return;
            Send("POST", "/action", JsonUtility.ToJson(new MoveRequest { kind = kind, amount = amount, version = table.version }), ReadTable);
        }

        private IEnumerator SendControls(bool peek, bool hide, int yaw, int pitch, int ping)
        {
            controlsPending = true;
            nextControls = Time.unscaledTime + .10f;
            using var request = CreateRequest("POST", "/table/controls",
                JsonUtility.ToJson(new ControlRequest { looking = peek, hide = hide, yaw = yaw, pitch = pitch, pingMs = ping }));
            yield return request.SendWebRequest();
            controlsPending = false;
            if (request.result == UnityWebRequest.Result.Success)
            {
                sentLooking = peek;
                sentHiding = hide;
                sentYaw = yaw;
                sentPitch = pitch;
                nextPingReport = Time.unscaledTime + 1.5f;
            }
            else nextControls = Time.unscaledTime + .5f;
        }

        private void Send(string method, string route, string body, Action<TableState> success)
        {
            if (busy) return;
            busy = true;
            var previousRefresh = refresh;
            refresh = null;
            previousRefresh?.Abort();
            ui.Render(table, true, message);
            StartCoroutine(Request(method, route, body, success));
        }

        private UnityWebRequest CreateRequest(string method, string route, string body)
        {
            var request = new UnityWebRequest(server + route, method)
            {
                timeout = 5, redirectLimit = 0, downloadHandler = new DownloadHandlerBuffer()
            };
            if (body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            if (!string.IsNullOrEmpty(token)) request.SetRequestHeader("Authorization", "Bearer " + token);
            return request;
        }

        private IEnumerator Request(string method, string route, string body, Action<TableState> success)
        {
            using var request = CreateRequest(method, route, body);
            bool isRefresh = method == "GET";
            if (isRefresh) refresh = request;
            double started = Time.realtimeSinceStartupAsDouble;
            yield return request.SendWebRequest();
            if (returningToMenu) yield break;
            if (isRefresh)
            {
                if (refresh != request) yield break;
                refresh = null;
            }
            else busy = false;
            nextRefresh = Time.unscaledTime + .16f;

            var reply = request.result == UnityWebRequest.Result.Success && route != "/leave"
                ? DecodeTable(request.downloadHandler.text) : null;
            bool available = reply != null || request.result == UnityWebRequest.Result.Success && route == "/leave";
            if (available)
            {
                lastServerReply = Time.unscaledTime;
                if (isRefresh)
                {
                    int measured = Mathf.Clamp(Mathf.CeilToInt((float)((Time.realtimeSinceStartupAsDouble - started) * 1000)), 1, 5000);
                    pingMs = pingMs > 0 ? Mathf.RoundToInt(Mathf.Lerp(pingMs, measured, .4f)) : measured;
                }
                if (!isRefresh || message == "Server unavailable. Retrying…") message = null;
                success(reply);
            }
            else if (request.responseCode == 401)
            {
                if (GameSession.IsLan) LanServerHost.Stop();
                GameSession.ClearSession();
                ReturnAfterConnectionLoss("Session expired. Sign in again.");
                yield break;
            }
            else if (request.responseCode == 404 && isRefresh)
            {
                ReturnAfterConnectionLoss("This seat is no longer available.");
                yield break;
            }
            else if (request.result == UnityWebRequest.Result.ProtocolError
                && request.responseCode is >= 400 and < 500 and not 408)
            {
                lastServerReply = Time.unscaledTime;
                if (!seated) monitorConnection = false;
                message = request.error;
                if (request.downloadHandler.text.TrimStart().StartsWith("{", StringComparison.Ordinal))
                    message = JsonUtility.FromJson<ErrorReply>(request.downloadHandler.text)?.error ?? message;
            }
            else
            {
                nextRefresh = Time.unscaledTime + .65f;
                message = seated ? "Server unavailable. Retrying…" : "The server isn't responding…";
            }

            if (!returningToMenu) ui.Render(table, busy || monitorConnection && !seated, message);
        }

        private static TableState DecodeTable(string body)
        {
            if (string.IsNullOrEmpty(body) || !body.TrimStart().StartsWith("{", StringComparison.Ordinal)) return null;
            try
            {
                var state = JsonUtility.FromJson<TableState>(body);
                return state != null && !string.IsNullOrEmpty(state.street) && state.players != null ? state : null;
            }
            catch (ArgumentException) { return null; }
        }

        [Serializable] private sealed class JoinRequest { public string roomId, character; }
        [Serializable] private sealed class MoveRequest { public string kind; public int amount; public long version; }
        [Serializable] private sealed class ControlRequest { public bool looking, hide; public int yaw, pitch, pingMs; }
        [Serializable] private sealed class ErrorReply { public string error; }

        [Serializable]
        internal sealed class TableState
        {
            public long version;
            public int seat, actor, dealer, hand, pot, stack, bet, toCall, minRaiseTo, maxRaiseTo, secondsLeft, nextHandIn;
            public string street, result, name;
            public bool myTurn, canRaise, practice;
            public string[] board = Array.Empty<string>(), cards = Array.Empty<string>();
            public TablePlayer[] players = Array.Empty<TablePlayer>();
            public TableSound[] sounds = Array.Empty<TableSound>();
        }

        [Serializable] internal sealed class TableSound { public long id; public string kind; }

        [Serializable]
        internal sealed class TablePlayer
        {
            public int index, stack, bet, won, pingMs, handsWon;
            public string character, name, combination, bestHand;
            public bool hasCards, folded, looking;
            public float yaw, pitch;
            public string[] shownCards = Array.Empty<string>();
        }
    }
}
