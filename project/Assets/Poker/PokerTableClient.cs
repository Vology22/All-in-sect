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
        private string token, server, message;
        private bool seated, busy, looking, hiding, sentLooking, sentHiding, controlsPending, lookLocked;
        private TableState table;
        private PokerStage stage;
        private PokerTableUI ui;
        private PokerTableComms comms;
        private UnityWebRequest refresh;
        private float nextRefresh, nextControls;
        private int sentYaw, sentPitch;

        [SerializeField] private PokerRoom room;

        private void Start()
        {
            stage = new PokerStage(transform, room);
            ui = gameObject.AddComponent<PokerTableUI>();
            ui.Initialize();
            comms = gameObject.AddComponent<PokerTableComms>();
            comms.Initialize(ui, CreateRequest);
            ui.JoinRequested += Join;
            ui.LeaveRequested += () => Send("POST", "/leave", null, _ => ReturnToLobby());
            ui.MenuRequested += ReturnToLobby;
            ui.ActionRequested += Act;
            if (GameSession.ConsumeAutoJoin()) Join();
        }

        private void Update()
        {
            if (stage == null) return;
            if (seated && Application.isFocused)
            {
                if (!ui.ChatOpen && !ui.EditingAmount && Input.GetKeyDown(KeyCode.Return)) ui.OpenChat();
                if (ui.ChatOpen && Input.GetKeyDown(KeyCode.Escape)) ui.CloseChat();
            }
            bool editing = ui.EditingAmount || ui.EditingChat;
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
                && (looking != sentLooking || hiding != sentHiding || yaw != sentYaw || pitch != sentPitch))
                StartCoroutine(SendControls(looking, hiding, yaw, pitch));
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
            if (busy || seated) return;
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

            Send("POST", "/join", JsonUtility.ToJson(new JoinRequest
            {
                roomId = GameSession.RoomId, character = GameSession.CharacterId
            }), body =>
            {
                seated = true;
                sentLooking = sentHiding = false;
                ReadTable(body);
                comms.Connect();
            });
        }

        private void ReturnToLobby()
        {
            GameSession.RequestLobby();
            SceneManager.LoadScene(GameSession.MenuScene);
        }

        private void ReadTable(string body)
        {
            var state = JsonUtility.FromJson<TableState>(body);
            if (state == null || table != null && state.version < table.version) return;
            table = state;
            stage.Show(state);
        }

        private void ClearSeat()
        {
            seated = false;
            comms.Disconnect();
            table = null;
            stage.Clear();
        }

        private void Act(string kind, int amount = 0)
        {
            if (table is not { myTurn: true }) return;
            Send("POST", "/action", JsonUtility.ToJson(new MoveRequest { kind = kind, amount = amount, version = table.version }), ReadTable);
        }

        private IEnumerator SendControls(bool peek, bool hide, int yaw, int pitch)
        {
            controlsPending = true;
            nextControls = Time.unscaledTime + .10f;
            using var request = CreateRequest("POST", "/table/controls",
                JsonUtility.ToJson(new ControlRequest { looking = peek, hide = hide, yaw = yaw, pitch = pitch }));
            yield return request.SendWebRequest();
            controlsPending = false;
            if (request.result == UnityWebRequest.Result.Success)
            {
                sentLooking = peek;
                sentHiding = hide;
                sentYaw = yaw;
                sentPitch = pitch;
            }
            else nextControls = Time.unscaledTime + .5f;
        }

        private void Send(string method, string route, string body, Action<string> success)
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
            OnlineConnection.ConfigureTls(request, server);
            if (body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            if (!string.IsNullOrEmpty(token)) request.SetRequestHeader("Authorization", "Bearer " + token);
            return request;
        }

        private IEnumerator Request(string method, string route, string body, Action<string> success)
        {
            using var request = CreateRequest(method, route, body);
            bool isRefresh = method == "GET";
            if (isRefresh) refresh = request;
            yield return request.SendWebRequest();
            if (isRefresh)
            {
                if (refresh != request) yield break;
                refresh = null;
            }
            else busy = false;
            nextRefresh = Time.unscaledTime + .16f;

            if (request.result == UnityWebRequest.Result.Success)
            {
                if (!isRefresh || message == "Server unavailable. Retrying…") message = null;
                success(request.downloadHandler.text);
            }
            else if (request.responseCode == 401)
            {
                ClearSeat();
                GameSession.ClearSession();
                message = "Session expired. Reconnect from the main menu.";
            }
            else if (request.responseCode == 404 && isRefresh)
            {
                ClearSeat();
                message = "Seat expired. Return to the lobby or try joining again.";
            }
            else if (request.result == UnityWebRequest.Result.ProtocolError)
            {
                message = request.error;
                if (request.downloadHandler.text.TrimStart().StartsWith("{", StringComparison.Ordinal))
                    message = JsonUtility.FromJson<ErrorReply>(request.downloadHandler.text)?.error ?? message;
            }
            else message = seated ? "Server unavailable. Retrying…" : "Could not connect to the server.";

            ui.Render(table, busy, message);
        }

        [Serializable] private sealed class JoinRequest { public string roomId, character; }
        [Serializable] private sealed class MoveRequest { public string kind; public int amount; public long version; }
        [Serializable] private sealed class ControlRequest { public bool looking, hide; public int yaw, pitch; }
        [Serializable] private sealed class ErrorReply { public string error; }

        [Serializable]
        internal sealed class TableState
        {
            public long version;
            public int seat, actor, dealer, hand, pot, stack, bet, toCall, minRaiseTo, maxRaiseTo, secondsLeft, nextHandIn;
            public string street, result, name;
            public bool myTurn, canRaise;
            public string[] board = Array.Empty<string>(), cards = Array.Empty<string>();
            public TablePlayer[] players = Array.Empty<TablePlayer>();
        }

        [Serializable]
        internal sealed class TablePlayer
        {
            public int index, stack, bet, won;
            public string character, name, combination;
            public bool hasCards, folded, looking;
            public float yaw, pitch;
            public string[] shownCards = Array.Empty<string>();
        }
    }
}
