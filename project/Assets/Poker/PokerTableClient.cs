using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace AllInSect
{
    public sealed class PokerTableClient : MonoBehaviour
    {
        private string address = "http://127.0.0.1:5077";
        private string nickname = "Player";
        private string token, server, message, raiseTo = "20";
        private TableState table;
        private PokerStage stage;
        private bool busy;
        private float nextRefresh;

        [SerializeField] private PokerRoom room;

        private void Start()
        {
            stage = new PokerStage(transform, room);
            nickname = "Player " + UnityEngine.Random.Range(100, 1000);
        }

        private void Update()
        {
            if (Input.GetMouseButton(1))
                stage.Look(Input.GetAxisRaw("Mouse X") * 2.5f, Input.GetAxisRaw("Mouse Y") * 2.5f);
            if (!busy && token != null && Time.unscaledTime >= nextRefresh)
                Send("GET", "/table", null, body => SetTable(JsonUtility.FromJson<TableState>(body)));
        }

        private void OnGUI()
        {
            const float panelWidth = 390;
            float scale = Mathf.Min(1, Screen.width / 560f, Screen.height / 460f);
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1));
            GUI.Box(new Rect(10, 10, panelWidth, 346), GUIContent.none);
            GUILayout.BeginArea(new Rect(22, 18, panelWidth - 24, 330));
            GUILayout.Label("ALL-IN-SECT  /  TEXAS HOLD'EM");
            GUILayout.Space(8);
            if (table == null) DrawJoin();
            else DrawTable();
            if (!string.IsNullOrEmpty(message)) GUILayout.Label(message);
            GUILayout.EndArea();
        }

        private void DrawJoin()
        {
            GUI.enabled = !busy;
            GUILayout.Label("Server address");
            address = GUILayout.TextField(address, 256);
            GUILayout.Label("Nickname");
            nickname = GUILayout.TextField(nickname, 24);
            if (GUILayout.Button("Sit at the table"))
            {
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
                else message = "Enter an HTTP or HTTPS server address.";
            }
            GUILayout.Label("One table, two players. Blinds: 5 / 10.");
            GUILayout.Label("Hold right mouse button to look around.");
            GUI.enabled = true;
        }

        private void DrawTable()
        {
            GUILayout.Label($"Hand {table.hand}  /  {table.street}  /  Pot: {table.pot}");
            GUILayout.Label($"{table.name}{(table.button ? " [D]" : "")} — {table.stack} chips  ·  bet {table.bet}");
            bool hasOpponent = !string.IsNullOrEmpty(table.opponentName);
            GUILayout.Label(hasOpponent
                ? $"{table.opponentName}{(!table.button ? " [D]" : "")} — {table.opponentStack} chips  ·  bet {table.opponentBet}"
                : "Waiting for a second player…");
            DrawCards("Board", table.board, 5);
            DrawCards("Your hand", table.cards, 2);
            DrawCards("Opponent", table.opponentCards, table.cards.Length == 2 ? 2 : 0);
            if (!string.IsNullOrEmpty(table.result)) GUILayout.Label(table.result);
            else if (table.secondsLeft > 0)
                GUILayout.Label($"{(table.myTurn ? "Your turn" : "Opponent's turn")} — {table.secondsLeft}s");

            GUI.enabled = !busy;
            if (table.canNext && GUILayout.Button("Next hand")) Act("next");
            if (table.myTurn)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Fold")) Act("fold");
                if (table.toCall == 0)
                {
                    if (GUILayout.Button("Check")) Act("check");
                }
                else if (GUILayout.Button($"Call {table.toCall}")) Act("call");
                if (table.canRaise && GUILayout.Button("All-in")) Act("all-in");
                GUILayout.EndHorizontal();
                if (table.canRaise)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"Raise to ({table.minRaiseTo}–{table.maxRaiseTo})");
                    raiseTo = GUILayout.TextField(raiseTo, 8, GUILayout.Width(65));
                    if (GUILayout.Button("Raise"))
                    {
                        if (int.TryParse(raiseTo, out int amount)) Act("raise", amount);
                        else message = "Enter a whole number of chips.";
                    }
                    GUILayout.EndHorizontal();
                }
            }
            if (GUILayout.Button("Leave table")) Send("POST", "/leave", null, _ => ClearSeat());
            GUI.enabled = true;
        }

        private static void DrawCards(string label, string[] cards, int slots)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(76));
            for (int i = 0; i < slots; i++)
            {
                string card = i < cards.Length ? cards[i] : "";
                Color previous = GUI.contentColor;
                if (card.Length == 2)
                {
                    GUI.contentColor = card[1] == 'h' || card[1] == 'd' ? new Color(1f, .55f, .55f) : Color.white;
                    card = (card[0] == 'T' ? "10" : card[0].ToString()) + char.ToUpperInvariant(card[1]);
                }
                GUILayout.Box(string.IsNullOrEmpty(card) ? "–" : card, GUILayout.Width(47), GUILayout.Height(22));
                GUI.contentColor = previous;
            }
            GUILayout.EndHorizontal();
        }

        private void SetTable(TableState state)
        {
            if (table == null || state.seat != table.seat) stage.UseSeat(state.seat);
            if (state.canRaise && (table == null || state.version != table.version))
                raiseTo = state.minRaiseTo.ToString();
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

        private void Act(string kind, int amount = 0) => Send("POST", "/action",
            JsonUtility.ToJson(new MoveRequest { kind = kind, amount = amount, version = table.version }),
            body => SetTable(JsonUtility.FromJson<TableState>(body)));

        private void Send(string method, string route, string body, Action<string> success)
        {
            if (busy) return;
            busy = true;
            StartCoroutine(Request(method, route, body, success));
        }

        private IEnumerator Request(string method, string route, string body, Action<string> success)
        {
            using var request = new UnityWebRequest(server + route, method);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = 5;
            if (body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            if (token != null) request.SetRequestHeader("Authorization", "Bearer " + token);
            yield return request.SendWebRequest();
            busy = false;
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
        }

        [Serializable] private sealed class JoinRequest { public string name; }
        [Serializable] private sealed class JoinReply { public string token; public TableState table; }
        [Serializable] private sealed class MoveRequest { public string kind; public int amount; public long version; }
        [Serializable] private sealed class ErrorReply { public string error; }

        [Serializable]
        private sealed class TableState
        {
            public long version;
            public int seat, hand, pot, stack, bet, opponentStack, opponentBet, toCall, minRaiseTo, maxRaiseTo, secondsLeft;
            public string street, result, name, opponentName;
            public bool button, myTurn, canRaise, canNext;
            public string[] board = Array.Empty<string>(), cards = Array.Empty<string>(), opponentCards = Array.Empty<string>();
        }
    }
}
