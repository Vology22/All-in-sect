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
        private string address = "http://127.0.0.1:5077";
        private string nickname = "Player";
        private string token, server, message;
        private TableState table;
        private PokerStage stage;
        private PokerTableUI ui;
        private bool busy;
        private UnityWebRequest refresh;
        private float nextRefresh;

        [SerializeField] private PokerRoom room;

        private void Start()
        {
            stage = new PokerStage(transform, room);
            nickname = "Player " + UnityEngine.Random.Range(100, 1000);
            address = GameSession.Address;
            if (!string.IsNullOrWhiteSpace(GameSession.Nickname)) nickname = GameSession.Nickname;
            ui = gameObject.AddComponent<PokerTableUI>();
            ui.Initialize(address, nickname);
            ui.JoinRequested += Join;
            ui.LeaveRequested += () => Send("POST", "/leave", null, _ =>
            {
                ClearSeat();
                SceneManager.LoadScene(GameSession.MenuScene);
            });
            ui.MenuRequested += () => SceneManager.LoadScene(GameSession.MenuScene);
            ui.ActionRequested += Act;
            if (GameSession.ConsumeAutoJoin()) Join(address, nickname);
        }

        private void Update()
        {
            if (Input.GetMouseButton(1))
                stage.Look(Input.GetAxisRaw("Mouse X") * 2.5f, Input.GetAxisRaw("Mouse Y") * 2.5f);
            if (!busy && refresh == null && token != null && Time.unscaledTime >= nextRefresh)
                StartCoroutine(Request("GET", "/table", null, body => SetTable(JsonUtility.FromJson<TableState>(body))));
        }

        private void Join(string serverAddress, string playerName)
        {
            if (busy || token != null) return;
            address = serverAddress;
            nickname = playerName;
            message = null;
            if (Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) &&
                (uri.Scheme == "http" || uri.Scheme == "https"))
            {
                server = uri.AbsoluteUri.TrimEnd('/');
                Send("POST", "/join", JsonUtility.ToJson(new JoinRequest { name = nickname }), body =>
                {
                    var reply = JsonUtility.FromJson<JoinReply>(body);
                    token = reply.token;
                    SetTable(reply.table);
                });
            }
            else
            {
                message = "Enter an HTTP or HTTPS server address.";
                ui.Render(null, false, message);
            }
        }

        private void SetTable(TableState state)
        {
            if (table == null || state.seat != table.seat) stage.UseSeat(state.seat);
            table = state;
            stage.ShowCards(state.board, state.cards, state.opponentCards);
        }

        private void ClearSeat()
        {
            token = null;
            table = null;
            stage.UseSeat(0);
            stage.ShowCards(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());
        }

        private void Act(string kind, int amount = 0)
        {
            if (table == null) return;
            Send("POST", "/action", JsonUtility.ToJson(new MoveRequest { kind = kind, amount = amount, version = table.version }),
                body => SetTable(JsonUtility.FromJson<TableState>(body)));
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

        private IEnumerator Request(string method, string route, string body, Action<string> success)
        {
            using var request = new UnityWebRequest(server + route, method);
            bool isRefresh = method == "GET";
            if (isRefresh) refresh = request;
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = 5;
            if (body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            if (token != null) request.SetRequestHeader("Authorization", "Bearer " + token);
            yield return request.SendWebRequest();
            if (isRefresh)
            {
                if (refresh != request) yield break;
                refresh = null;
            }
            else busy = false;
            nextRefresh = Time.unscaledTime + .65f;

            if (request.result == UnityWebRequest.Result.Success)
            {
                if (route != "/table" || message == "Server unavailable. Retrying…") message = null;
                success(request.downloadHandler.text);
            }
            else if (request.responseCode == 401)
            {
                ClearSeat();
                message = "Seat expired. Join the table again.";
            }
            else if (request.result == UnityWebRequest.Result.ProtocolError)
            {
                message = request.error;
                if (request.downloadHandler.text.TrimStart().StartsWith("{", StringComparison.Ordinal))
                {
                    var response = JsonUtility.FromJson<ErrorReply>(request.downloadHandler.text);
                    message = response?.error ?? message;
                }
            }
            else
            {
                message = token == null ? "Could not connect to the server." : "Server unavailable. Retrying…";
            }
            ui.Render(table, busy, message);
        }

        [Serializable] private sealed class JoinRequest { public string name; }
        [Serializable] private sealed class JoinReply { public string token; public TableState table; }
        [Serializable] private sealed class MoveRequest { public string kind; public int amount; public long version; }
        [Serializable] private sealed class ErrorReply { public string error; }

        [Serializable]
        internal sealed class TableState
        {
            public long version;
            public int seat, hand, pot, stack, bet, opponentStack, opponentBet, toCall, minRaiseTo, maxRaiseTo, secondsLeft;
            public string street, result, name, opponentName;
            public bool button, myTurn, canRaise, canNext;
            public string[] board = Array.Empty<string>(), cards = Array.Empty<string>(), opponentCards = Array.Empty<string>();
        }
    }
}
