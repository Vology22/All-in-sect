using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using static AllInSect.PokerUiKit;

namespace AllInSect
{
    public sealed class PokerTableUI : MonoBehaviour
    {
        public event Action<string, string> JoinRequested;
        public event Action LeaveRequested;
        public event Action MenuRequested;
        public event Action<string, int> ActionRequested;

        private RectTransform canvasRoot;
        private GameObject joinRoot;
        private GameObject tableRoot;
        private TMP_InputField serverInput;
        private TMP_InputField nicknameInput;
        private TextMeshProUGUI joinMessage;
        private Button joinButton;
        private Button menuButton;
        private Button leaveButton;

        private TextMeshProUGUI handLabel;
        private TextMeshProUGUI streetLabel;
        private TextMeshProUGUI potLabel;
        private TextMeshProUGUI opponentName;
        private TextMeshProUGUI opponentStats;
        private TextMeshProUGUI playerName;
        private TextMeshProUGUI playerStats;
        private GameObject opponentDealer;
        private GameObject playerDealer;
        private GameObject opponentCardsRoot;
        private readonly CardView[] opponentCards = new CardView[2];
        private readonly CardView[] boardCards = new CardView[5];
        private readonly CardView[] playerCards = new CardView[2];
        private TextMeshProUGUI turnLabel;
        private TextMeshProUGUI resultLabel;
        private Image turnDot;
        private TextMeshProUGUI tableMessage;
        private GameObject tableMessageRoot;

        private GameObject actionRoot;
        private GameObject raiseControls;
        private Button foldButton;
        private Button callButton;
        private Button raiseButton;
        private Button allInButton;
        private Button nextButton;
        private Slider raiseSlider;
        private TMP_InputField raiseInput;
        private TextMeshProUGUI raiseLimits;
        private PokerTableClient.TableState table;
        private long displayedVersion = -1;
        private bool busy;
        private bool editingRaise;

        public void Initialize(string address, string nickname)
        {
            BuildCanvas();
            BuildJoin();
            BuildTable();
            serverInput.text = address;
            nicknameInput.text = nickname;
            joinRoot.SetActive(true);
            tableRoot.SetActive(false);
        }

        internal void Render(PokerTableClient.TableState state, bool requestBusy, string message)
        {
            busy = requestBusy;
            if (state == null)
            {
                table = null;
                displayedVersion = -1;
                joinRoot.SetActive(true);
                tableRoot.SetActive(false);
                joinMessage.text = message ?? "";
                joinButton.interactable = !busy;
                menuButton.interactable = !busy;
                joinButton.GetComponentInChildren<TextMeshProUGUI>().text = busy ? "CONNECTING..." : "TAKE A SEAT";
                serverInput.interactable = !busy;
                nicknameInput.interactable = !busy;
                return;
            }

            joinRoot.SetActive(false);
            tableRoot.SetActive(true);
            table = state;
            handLabel.text = $"HAND {state.hand:000}";
            streetLabel.text = state.street.ToUpperInvariant();
            potLabel.text = $"POT  {state.pot:N0}";

            var hasOpponent = !string.IsNullOrEmpty(state.opponentName);
            opponentName.text = hasOpponent ? state.opponentName : "OPEN SEAT";
            opponentStats.text = hasOpponent
                ? $"{state.opponentStack:N0} CHIPS     BET {state.opponentBet:N0}"
                : "Waiting for another player";
            opponentDealer.SetActive(hasOpponent && state.street != "Waiting" && !state.button);
            playerName.text = state.name;
            playerStats.text = $"{state.stack:N0} CHIPS     BET {state.bet:N0}";
            playerDealer.SetActive(state.button);

            for (var i = 0; i < boardCards.Length; i++)
                boardCards[i].Show(i < state.board.Length ? state.board[i] : null);
            for (var i = 0; i < playerCards.Length; i++)
                playerCards[i].Show(i < state.cards.Length ? state.cards[i] : null);
            opponentCardsRoot.SetActive(hasOpponent && state.cards.Length == 2);
            for (var i = 0; i < opponentCards.Length; i++)
                opponentCards[i].Show(i < state.opponentCards.Length ? state.opponentCards[i] : null, "back");

            var hasResult = !string.IsNullOrEmpty(state.result);
            resultLabel.gameObject.SetActive(hasResult);
            resultLabel.text = state.result;
            turnLabel.gameObject.SetActive(!hasResult);
            turnDot.gameObject.SetActive(!hasResult && state.secondsLeft > 0);
            turnLabel.text = state.secondsLeft > 0
                ? $"{(state.myTurn ? "YOUR TURN" : "OPPONENT'S TURN")}   /   {state.secondsLeft}s"
                : hasOpponent ? "AT THE TABLE" : "WAITING FOR A SECOND PLAYER";
            turnLabel.color = state.myTurn ? PaleGold : Muted;
            turnDot.color = state.myTurn ? Green : Gold;

            tableMessageRoot.SetActive(!string.IsNullOrEmpty(message));
            tableMessage.text = message ?? "";
            actionRoot.SetActive(state.myTurn && !state.canNext);
            nextButton.gameObject.SetActive(state.canNext);
            raiseControls.SetActive(state.canRaise);
            raiseButton.gameObject.SetActive(state.canRaise);
            allInButton.gameObject.SetActive(state.canRaise);
            foldButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(state.canRaise ? -292 : -112, -35);
            callButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(state.canRaise ? -102 : 112, -35);
            foldButton.GetComponent<RectTransform>().sizeDelta = new Vector2(state.canRaise ? 166 : 204, 58);
            callButton.GetComponent<RectTransform>().sizeDelta = new Vector2(state.canRaise ? 194 : 204, 58);
            callButton.GetComponentInChildren<TextMeshProUGUI>().text = state.toCall == 0
                ? "CHECK"
                : $"CALL {state.toCall:N0}";

            if (state.canRaise && displayedVersion != state.version && !editingRaise)
            {
                raiseSlider.minValue = state.minRaiseTo;
                raiseSlider.maxValue = state.maxRaiseTo;
                raiseSlider.SetValueWithoutNotify(state.minRaiseTo);
                raiseInput.SetTextWithoutNotify(state.minRaiseTo.ToString());
                raiseLimits.text = $"RAISE TO  {state.minRaiseTo:N0} - {state.maxRaiseTo:N0}";
                displayedVersion = state.version;
            }
            else if (!state.canRaise) displayedVersion = state.version;
            RefreshButtons();
        }

        private void Update()
        {
            if (turnDot != null && turnDot.gameObject.activeSelf)
            {
                var color = turnDot.color;
                color.a = .7f + Mathf.Sin(Time.unscaledTime * 4f) * .3f;
                turnDot.color = color;
            }
        }

        private void BuildCanvas()
        {
            var canvasObject = new GameObject("Poker Interface", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvasRoot = canvasObject.GetComponent<RectTransform>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100;

            if (EventSystem.current == null)
            {
                var eventSystem = new GameObject("Poker Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
                eventSystem.transform.SetParent(transform, false);
            }
        }

        private void BuildJoin()
        {
            var dim = Image(canvasRoot, "Join Screen", new Color(3f / 255, 12f / 255, 11f / 255, .88f));
            Stretch(dim.rectTransform, 0, 0, 0, 0);
            dim.raycastTarget = true;
            joinRoot = dim.gameObject;

            var glow = Image(joinRoot.transform, "Ambient Glow", new Color(Gold.r, Gold.g, Gold.b, .055f), true);
            Center(glow.rectTransform, new Vector2(0, 40), new Vector2(820, 780));
            var panel = Panel(joinRoot.transform, "Welcome", Surface);
            Center(panel.rectTransform, Vector2.zero, new Vector2(610, 680));

            var suit = Text(panel.transform, "Emblem", "♠", 64, Gold, TextAlignmentOptions.Center);
            Center(suit.rectTransform, new Vector2(0, 278), new Vector2(100, 82));
            var title = Text(panel.transform, "Title", "ALL-IN-SECT", 46, Cream, TextAlignmentOptions.Center);
            title.fontStyle = FontStyles.Bold;
            title.characterSpacing = 8;
            Center(title.rectTransform, new Vector2(0, 215), new Vector2(540, 64));
            var subtitle = Text(panel.transform, "Subtitle", "THE MIDNIGHT POKER CLUB", 17, Gold, TextAlignmentOptions.Center);
            subtitle.characterSpacing = 5;
            Center(subtitle.rectTransform, new Vector2(0, 174), new Vector2(520, 30));
            Line(panel.transform, new Vector2(0, 143), new Vector2(500, 1), new Color(Gold.r, Gold.g, Gold.b, .45f));

            AddLabel(panel.transform, "SERVER ADDRESS", new Vector2(-232, 104));
            serverInput = Input(panel.transform, "Server", "http://127.0.0.1:5077", "Server address",
                new Vector2(0, 64), new Vector2(510, 54), UiFont);
            serverInput.characterLimit = 256;
            AddLabel(panel.transform, "NICKNAME", new Vector2(-232, 13));
            nicknameInput = Input(panel.transform, "Nickname", "Player", "Your name at the table",
                new Vector2(0, -27), new Vector2(510, 54), UiFont);
            nicknameInput.characterLimit = 24;

            joinButton = Button(panel.transform, "Join", "TAKE A SEAT", new Vector2(0, -108), new Vector2(510, 62),
                Gold, Ink, () => JoinRequested?.Invoke(serverInput.text, nicknameInput.text), true);
            menuButton = Button(joinRoot.transform, "Main Menu", "MAIN MENU", Vector2.zero, new Vector2(190, 46),
                new Color32(40, 50, 44, 255), Cream, () => MenuRequested?.Invoke());
            Anchor(menuButton.GetComponent<RectTransform>(), new Vector2(0, 1), new Vector2(30, -30), new Vector2(190, 46));
            joinMessage = Text(panel.transform, "Join Message", "", 16, new Color32(232, 126, 110, 255), TextAlignmentOptions.Center);
            joinMessage.textWrappingMode = TextWrappingModes.Normal;
            Center(joinMessage.rectTransform, new Vector2(0, -164), new Vector2(500, 42));
            Line(panel.transform, new Vector2(0, -201), new Vector2(500, 1), new Color(Gold.r, Gold.g, Gold.b, .22f));
            var details = Text(panel.transform, "Table Details", "TEXAS HOLD'EM   /   2 PLAYERS   /   BLINDS 5 - 10", 15,
                Muted, TextAlignmentOptions.Center);
            details.characterSpacing = 2;
            Center(details.rectTransform, new Vector2(0, -231), new Vector2(520, 28));
            var hint = Text(panel.transform, "Look Hint", "Hold the right mouse button to look around", 16, Muted,
                TextAlignmentOptions.Center);
            hint.fontStyle = FontStyles.Italic;
            Center(hint.rectTransform, new Vector2(0, -272), new Vector2(520, 30));
            var footer = Text(panel.transform, "Footer", "GOOD COMPANY. HIGH STAKES. NO ANTLERS.", 12, Gold,
                TextAlignmentOptions.Center);
            footer.characterSpacing = 3;
            Center(footer.rectTransform, new Vector2(0, -321), new Vector2(520, 24));
        }

        private void BuildTable()
        {
            tableRoot = Rect(canvasRoot, "Table HUD").gameObject;
            Stretch(tableRoot.GetComponent<RectTransform>(), 0, 0, 0, 0);

            var topShade = Image(tableRoot.transform, "Table Shade", new Color(0, 0, 0, .12f));
            Stretch(topShade.rectTransform, 0, 0, 0, 0);
            BuildTopBar();
            BuildOpponent();
            BuildBoard();
            BuildPlayer();
            BuildActions();

            tableMessageRoot = Panel(tableRoot.transform, "Table Message", new Color32(53, 25, 23, 245)).gameObject;
            var messageRect = tableMessageRoot.GetComponent<RectTransform>();
            Anchor(messageRect, new Vector2(.5f, 1), new Vector2(0, -330), new Vector2(560, 48));
            tableMessage = Text(tableMessageRoot.transform, "Message", "", 16, Cream, TextAlignmentOptions.Center);
            tableMessage.richText = false;
            tableMessage.textWrappingMode = TextWrappingModes.Normal;
            Stretch(tableMessage.rectTransform, 18, 5, 18, 5);
        }

        private void BuildTopBar()
        {
            var bar = Panel(tableRoot.transform, "Top Bar", new Color32(10, 23, 21, 238));
            var rect = bar.rectTransform;
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = new Vector2(1, 1);
            rect.pivot = new Vector2(.5f, 1);
            rect.offsetMin = new Vector2(30, -106);
            rect.offsetMax = new Vector2(-30, -30);

            var brand = Text(bar.transform, "Brand", "ALL-IN-SECT", 27, Cream);
            brand.fontStyle = FontStyles.Bold;
            brand.characterSpacing = 5;
            Anchor(brand.rectTransform, new Vector2(0, .5f), new Vector2(26, 7), new Vector2(290, 40));
            var room = Text(bar.transform, "Room", "MANTIS LOUNGE", 12, Gold);
            room.characterSpacing = 3;
            Anchor(room.rectTransform, new Vector2(0, .5f), new Vector2(28, -22), new Vector2(300, 22));

            handLabel = Text(bar.transform, "Hand", "HAND 000", 15, Gold, TextAlignmentOptions.Center);
            handLabel.characterSpacing = 2;
            Anchor(handLabel.rectTransform, new Vector2(.5f, .5f), new Vector2(30, 8), new Vector2(150, 28));
            streetLabel = Text(bar.transform, "Street", "WAITING", 23, Cream, TextAlignmentOptions.Center);
            streetLabel.fontStyle = FontStyles.Bold;
            streetLabel.characterSpacing = 4;
            Anchor(streetLabel.rectTransform, new Vector2(.5f, .5f), new Vector2(-160, 7), new Vector2(180, 34));
            potLabel = Text(bar.transform, "Pot", "POT  0", 20, PaleGold, TextAlignmentOptions.Center);
            potLabel.fontStyle = FontStyles.Bold;
            potLabel.characterSpacing = 2;
            Anchor(potLabel.rectTransform, new Vector2(.5f, .5f), new Vector2(225, 7), new Vector2(180, 32));
            leaveButton = Button(bar.transform, "Leave", "LEAVE TABLE", Vector2.zero, new Vector2(176, 46),
                new Color32(40, 50, 44, 255), Cream, () => LeaveRequested?.Invoke());
            var leaveRect = leaveButton.GetComponent<RectTransform>();
            Anchor(leaveRect, new Vector2(1, .5f), new Vector2(-22, 0), new Vector2(176, 46));
        }

        private void BuildOpponent()
        {
            var panel = Panel(tableRoot.transform, "Opponent", new Color32(12, 28, 25, 238));
            Anchor(panel.rectTransform, new Vector2(.5f, 1), new Vector2(0, -130), new Vector2(470, 94));
            var avatar = Image(panel.transform, "Opponent Avatar", Raised, true);
            Anchor(avatar.rectTransform, new Vector2(0, .5f), new Vector2(20, 0), new Vector2(58, 58));
            var icon = Text(avatar.transform, "Icon", "♣", 31, Gold, TextAlignmentOptions.Center);
            Stretch(icon.rectTransform, 0, 0, 0, 0);
            opponentName = Text(panel.transform, "Name", "OPEN SEAT", 22, Cream);
            opponentName.richText = false;
            opponentName.fontStyle = FontStyles.Bold;
            Anchor(opponentName.rectTransform, new Vector2(0, .5f), new Vector2(96, 16), new Vector2(330, 30));
            opponentStats = Text(panel.transform, "Stats", "Waiting for another player", 14, Muted);
            opponentStats.characterSpacing = 1;
            Anchor(opponentStats.rectTransform, new Vector2(0, .5f), new Vector2(96, -18), new Vector2(340, 26));
            opponentDealer = CreateDealerBadge(panel.transform, new Vector2(1, .5f), new Vector2(-22, 18));

            opponentCardsRoot = Rect(tableRoot.transform, "Opponent Cards").gameObject;
            Anchor(opponentCardsRoot.GetComponent<RectTransform>(), new Vector2(.5f, 1), new Vector2(310, -161),
                new Vector2(120, 70));
            for (var i = 0; i < opponentCards.Length; i++)
                opponentCards[i] = new CardView(opponentCardsRoot.transform, new Vector2((i - .5f) * 54, 0), new Vector2(46, 66));
        }

        private void BuildBoard()
        {
            var board = Rect(tableRoot.transform, "Community Cards");
            Center(board, new Vector2(0, 47), new Vector2(600, 152));
            for (var i = 0; i < boardCards.Length; i++)
                boardCards[i] = new CardView(board, new Vector2((i - 2) * 108, 0), new Vector2(94, 136));

            resultLabel = Text(tableRoot.transform, "Result", "", 24, PaleGold, TextAlignmentOptions.Right);
            resultLabel.richText = false;
            resultLabel.fontStyle = FontStyles.Bold;
            resultLabel.textWrappingMode = TextWrappingModes.Normal;
            Anchor(resultLabel.rectTransform, new Vector2(1, .5f), new Vector2(-30, -30), new Vector2(350, 110));
            turnLabel = Text(tableRoot.transform, "Turn", "AT THE TABLE", 17, Muted, TextAlignmentOptions.Right);
            turnLabel.fontStyle = FontStyles.Bold;
            turnLabel.characterSpacing = 2;
            Anchor(turnLabel.rectTransform, new Vector2(1, .5f), new Vector2(-30, -30), new Vector2(350, 60));
            turnDot = Image(tableRoot.transform, "Turn Indicator", Green, true);
            Anchor(turnDot.rectTransform, new Vector2(1, .5f), new Vector2(-32, 10), new Vector2(12, 12));
        }

        private void BuildPlayer()
        {
            var panel = Panel(tableRoot.transform, "Player", new Color32(12, 28, 25, 244));
            Anchor(panel.rectTransform, new Vector2(0, 0), new Vector2(30, 30), new Vector2(360, 116));
            var avatar = Image(panel.transform, "Player Avatar", Raised, true);
            Anchor(avatar.rectTransform, new Vector2(0, .5f), new Vector2(22, 0), new Vector2(66, 66));
            var icon = Text(avatar.transform, "Icon", "♠", 35, Gold, TextAlignmentOptions.Center);
            Stretch(icon.rectTransform, 0, 0, 0, 0);
            var you = Text(panel.transform, "Seat", "YOUR SEAT", 11, Gold);
            you.characterSpacing = 3;
            Anchor(you.rectTransform, new Vector2(0, .5f), new Vector2(106, 34), new Vector2(220, 20));
            playerName = Text(panel.transform, "Name", "PLAYER", 24, Cream);
            playerName.richText = false;
            playerName.fontStyle = FontStyles.Bold;
            Anchor(playerName.rectTransform, new Vector2(0, .5f), new Vector2(106, 5), new Vector2(235, 34));
            playerStats = Text(panel.transform, "Stats", "0 CHIPS     BET 0", 14, Muted);
            playerStats.characterSpacing = 1;
            Anchor(playerStats.rectTransform, new Vector2(0, .5f), new Vector2(106, -28), new Vector2(235, 26));
            playerDealer = CreateDealerBadge(panel.transform, new Vector2(1, .5f), new Vector2(-20, 31));

            var hand = Rect(tableRoot.transform, "Your Hand");
            Anchor(hand, new Vector2(.5f, 0), new Vector2(0, 205), new Vector2(230, 148));
            for (var i = 0; i < playerCards.Length; i++)
                playerCards[i] = new CardView(hand, new Vector2((i - .5f) * 110, 0), new Vector2(98, 140));
        }

        private void BuildActions()
        {
            var panel = Panel(tableRoot.transform, "Actions", new Color32(10, 23, 21, 248));
            Anchor(panel.rectTransform, new Vector2(.5f, 0), new Vector2(0, 30), new Vector2(790, 174));
            actionRoot = panel.gameObject;

            raiseControls = Rect(actionRoot.transform, "Raise Controls").gameObject;
            Stretch(raiseControls.GetComponent<RectTransform>(), 0, 0, 0, 0);
            raiseLimits = Text(raiseControls.transform, "Limits", "RAISE TO", 13, Muted);
            raiseLimits.characterSpacing = 1;
            Center(raiseLimits.rectTransform, new Vector2(-265, 43), new Vector2(220, 24));

            var sliderRoot = Rect(raiseControls.transform, "Raise Slider");
            Center(sliderRoot, new Vector2(-25, 43), new Vector2(280, 26));
            var sliderBackground = Image(sliderRoot, "Background", new Color32(5, 14, 12, 255), true);
            Stretch(sliderBackground.rectTransform, 0, 9, 0, 9);
            sliderBackground.raycastTarget = true;
            var fillArea = Rect(sliderRoot, "Fill Area");
            Stretch(fillArea, 0, 8, 0, 8);
            var fill = Image(fillArea, "Fill", Gold, true);
            Stretch(fill.rectTransform, 0, 0, 0, 0);
            var handleArea = Rect(sliderRoot, "Handle Slide Area");
            Stretch(handleArea, 8, 0, 8, 0);
            var handle = Image(handleArea, "Handle", PaleGold, true);
            handle.rectTransform.sizeDelta = new Vector2(20, 20);
            handle.raycastTarget = true;
            raiseSlider = sliderRoot.gameObject.AddComponent<Slider>();
            raiseSlider.fillRect = fill.rectTransform;
            raiseSlider.handleRect = handle.rectTransform;
            raiseSlider.targetGraphic = handle;
            raiseSlider.wholeNumbers = true;
            raiseSlider.onValueChanged.AddListener(value =>
            {
                raiseInput.SetTextWithoutNotify(Mathf.RoundToInt(value).ToString());
            });

            raiseInput = Input(raiseControls.transform, "Raise Amount", "0", "Amount", new Vector2(269, 43),
                new Vector2(126, 44), UiFont);
            raiseInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            raiseInput.characterLimit = 8;
            raiseInput.onSelect.AddListener(_ => editingRaise = true);
            raiseInput.onDeselect.AddListener(_ => editingRaise = false);
            raiseInput.onEndEdit.AddListener(value =>
            {
                editingRaise = false;
                if (table == null || !int.TryParse(value, out var amount)) return;
                amount = Mathf.Clamp(amount, table.minRaiseTo, table.maxRaiseTo);
                raiseSlider.SetValueWithoutNotify(amount);
                raiseInput.SetTextWithoutNotify(amount.ToString());
            });

            foldButton = Button(actionRoot.transform, "Fold", "FOLD", new Vector2(-292, -35), new Vector2(166, 58),
                new Color32(75, 35, 34, 255), Cream, () => ActionRequested?.Invoke("fold", 0));
            callButton = Button(actionRoot.transform, "Call", "CHECK", new Vector2(-102, -35), new Vector2(194, 58),
                new Color32(35, 102, 76, 255), Cream, () => ActionRequested?.Invoke(table.toCall == 0 ? "check" : "call", 0), true);
            raiseButton = Button(actionRoot.transform, "Raise", "RAISE", new Vector2(104, -35), new Vector2(190, 58),
                Gold, Ink, () => ActionRequested?.Invoke("raise", Mathf.RoundToInt(raiseSlider.value)), true);
            allInButton = Button(actionRoot.transform, "All In", "ALL-IN", new Vector2(296, -35), new Vector2(174, 58),
                new Color32(87, 61, 31, 255), PaleGold, () => ActionRequested?.Invoke("all-in", 0));

            nextButton = Button(tableRoot.transform, "Next Hand", "NEXT HAND", Vector2.zero, new Vector2(300, 64),
                Gold, Ink, () => ActionRequested?.Invoke("next", 0), true);
            Anchor(nextButton.GetComponent<RectTransform>(), new Vector2(.5f, 0), new Vector2(0, 74), new Vector2(300, 64));
        }

        private void RefreshButtons()
        {
            if (table == null) return;
            var enabled = !busy;
            leaveButton.interactable = enabled;
            foldButton.interactable = enabled && table.myTurn;
            callButton.interactable = enabled && table.myTurn;
            raiseButton.interactable = enabled && table.myTurn && table.canRaise;
            allInButton.interactable = enabled && table.myTurn && table.canRaise;
            nextButton.interactable = enabled && table.canNext;
            raiseSlider.interactable = enabled && table.myTurn && table.canRaise;
            raiseInput.interactable = enabled && table.myTurn && table.canRaise;
        }

        private static void AddLabel(Transform parent, string value, Vector2 position)
        {
            var label = Text(parent, value, value, 12, Gold);
            label.characterSpacing = 2;
            Center(label.rectTransform, position + new Vector2(230, 0), new Vector2(460, 24));
        }

        private static GameObject CreateDealerBadge(Transform parent, Vector2 anchor, Vector2 position)
        {
            var badge = Image(parent, "Dealer", Gold, true);
            Anchor(badge.rectTransform, anchor, position, new Vector2(34, 34));
            var label = Text(badge.transform, "D", "D", 17, Ink, TextAlignmentOptions.Center);
            label.fontStyle = FontStyles.Bold;
            Stretch(label.rectTransform, 0, 0, 0, 0);
            return badge.gameObject;
        }

        private sealed class CardView
        {
            private readonly RawImage image;
            private readonly TextMeshProUGUI empty;

            public CardView(Transform parent, Vector2 position, Vector2 size)
            {
                var shadow = Image(parent, "Card Shadow", new Color(0, 0, 0, .55f), true);
                Center(shadow.rectTransform, position + new Vector2(0, -5), size);
                var frame = Image(parent, "Card", new Color32(207, 190, 149, 255), true);
                Center(frame.rectTransform, position, size);
                var inner = Image(frame.transform, "Face", new Color32(239, 233, 213, 255), true);
                Stretch(inner.rectTransform, 2, 2, 2, 2);
                image = Rect(inner.transform, "Artwork").gameObject.AddComponent<RawImage>();
                Stretch(image.rectTransform, 0, 0, 0, 0);
                image.raycastTarget = false;
                image.enabled = false;
                empty = Text(frame.transform, "Empty", "·", Mathf.Max(22, size.y * .32f),
                    new Color(Gold.r, Gold.g, Gold.b, .35f), TextAlignmentOptions.Center);
                Stretch(empty.rectTransform, 0, 0, 0, 0);
            }

            public void Show(string card, string fallback = null)
            {
                var key = string.IsNullOrEmpty(card) ? fallback : card;
                var texture = string.IsNullOrEmpty(key) ? null : Resources.Load<Texture2D>("PokerCards/" + key.ToUpperInvariant());
                image.texture = texture;
                image.enabled = texture != null;
                empty.gameObject.SetActive(texture == null);
            }
        }
    }
}
