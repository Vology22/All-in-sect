using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using static AllInSect.PokerUiKit;

namespace AllInSect
{
    public sealed partial class PokerTableUI : MonoBehaviour
    {
        public event Action JoinRequested, LeaveRequested, MenuRequested;
        public event Action<string, int> ActionRequested;

        internal bool EditingAmount => raiseInput != null && raiseInput.isFocused;

        private RectTransform canvasRoot;
        private GameObject joinRoot, tableRoot, actionRoot, raiseControls, resultRoot, turnRoot;
        private TextMeshProUGUI joinMessage, handLabel, potLabel, playerName, playerStats, turnLabel;
        private TextMeshProUGUI resultLabel, nextHandLabel, tableMessage, raiseLimits;
        private Button joinButton, menuButton, leaveButton, foldButton, callButton, raiseButton, allInButton, confirmRaise;
        private Slider raiseSlider;
        private TMP_InputField raiseInput;
        private Image lookKey, peekKey, hideKey, guideKey, playersKey;
        private PokerTableClient.TableState table;
        private bool busy, selectingRaise;

        public void Initialize()
        {
            BuildCanvas();
            BuildJoin();
            BuildTable();
            Render(null, false, "");
        }

        internal void Render(PokerTableClient.TableState state, bool requestBusy, string message)
        {
            if (state == null || !state.myTurn || !state.canRaise || table?.hand != state.hand)
                selectingRaise = false;
            table = state;
            busy = requestBusy;
            joinRoot.SetActive(state == null);
            tableRoot.SetActive(state != null);
            if (state == null)
            {
                joinMessage.text = message ?? "";
                joinButton.interactable = menuButton.interactable = !busy;
                joinButton.GetComponentInChildren<TMP_Text>().text = busy ? "CONNECTING..." : "TAKE A SEAT";
                return;
            }

            var acting = Array.Find(state.players, player => player.index == state.actor);
            var me = Array.Find(state.players, player => player.index == state.seat);
            handLabel.text = (state.practice ? "PRACTICE  /  " : "") + (state.hand > 0
                ? $"HAND {state.hand:000}   /   {state.street.ToUpperInvariant()}" : "TEXAS HOLD’EM");
            potLabel.text = $"POT   {state.pot:N0}";
            playerName.text = state.name;
            playerStats.text = $"{state.stack:N0} chips" + (me != null && !string.IsNullOrEmpty(me.combination)
                ? $"\n{me.combination}" : $"   ·   Bet {state.bet:N0}");
            leaveButton.interactable = !busy;

            bool hasResult = !string.IsNullOrEmpty(state.result);
            resultRoot.SetActive(hasResult);
            resultLabel.text = state.result;
            nextHandLabel.text = state.nextHandIn > 0 ? $"NEXT HAND IN {state.nextHandIn}s" : "NEXT HAND";
            turnRoot.SetActive(!hasResult);
            turnLabel.text = state.secondsLeft > 0 && acting != null
                ? $"{(state.myTurn ? "YOUR TURN" : acting.name)}   ·   {state.secondsLeft}s"
                : state.players.Length < 2 ? "WAITING FOR ANOTHER PLAYER"
                : state.nextHandIn == 0 ? "WAITING FOR PLAYERS WITH CHIPS" : "PREPARING THE HAND";
            turnLabel.color = state.myTurn ? PaleGold : Cream;
            tableMessage.text = message ?? "";
            ShowBoard(state.board);
            RenderActions();
            if (scoreboard.activeSelf) RenderScoreboard(state);
        }

        internal void ShowControls(bool turning, bool peeking, bool hiding)
        {
            HighlightHint(lookKey, turning);
            HighlightHint(peekKey, peeking);
            HighlightHint(hideKey, hiding);
        }

        private static void HighlightHint(Image key, bool active)
        {
            key.color = active ? Gold : Raised;
            key.GetComponentInChildren<TMP_Text>().color = active ? Ink : PaleGold;
        }

        private void RenderActions()
        {
            actionRoot.SetActive(table.myTurn);
            raiseControls.SetActive(table.myTurn && selectingRaise);
            foldButton.gameObject.SetActive(!selectingRaise);
            callButton.gameObject.SetActive(!selectingRaise);
            raiseButton.gameObject.SetActive(table.canRaise && !selectingRaise);
            allInButton.gameObject.SetActive(table.canRaise && !selectingRaise);
            if (!table.myTurn) return;

            callButton.GetComponentInChildren<TMP_Text>().text = table.toCall == 0 ? "CHECK" : $"CALL {table.toCall:N0}";
            foldButton.interactable = callButton.interactable = raiseButton.interactable = allInButton.interactable = !busy;
            foldButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(table.canRaise ? -265 : -90, 0);
            callButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(table.canRaise ? -90 : 90, 0);
            if (!selectingRaise) return;

            raiseSlider.minValue = table.minRaiseTo;
            raiseSlider.maxValue = table.maxRaiseTo;
            raiseLimits.text = $"TOTAL BET    {table.minRaiseTo:N0} — {table.maxRaiseTo:N0}";
            RefreshRaiseButton();
        }

        private void OpenRaise()
        {
            selectingRaise = true;
            raiseInput.SetTextWithoutNotify(table.minRaiseTo.ToString());
            RenderActions();
            raiseSlider.SetValueWithoutNotify(table.minRaiseTo);
        }

        private bool ReadRaise(out int amount) => int.TryParse(raiseInput.text, out amount)
            && amount >= table.minRaiseTo && amount <= table.maxRaiseTo;

        private void RefreshRaiseButton()
        {
            if (selectingRaise) confirmRaise.interactable = !busy && ReadRaise(out _);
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

            joinButton = Button(panel.transform, "Join", "TAKE A SEAT", new Vector2(0, 40), new Vector2(510, 62),
                Gold, Ink, () => JoinRequested?.Invoke(), true);
            menuButton = Button(joinRoot.transform, "Main Menu", "MAIN MENU", Vector2.zero, new Vector2(190, 46),
                new Color32(40, 50, 44, 255), Cream, () => MenuRequested?.Invoke());
            Anchor(menuButton.GetComponent<RectTransform>(), new Vector2(0, 1), new Vector2(30, -30), new Vector2(190, 46));
            joinMessage = Text(panel.transform, "Join Message", "", 16, new Color32(232, 126, 110, 255), TextAlignmentOptions.Center);
            joinMessage.textWrappingMode = TextWrappingModes.Normal;
            Center(joinMessage.rectTransform, new Vector2(0, -30), new Vector2(500, 54));
            Line(panel.transform, new Vector2(0, -201), new Vector2(500, 1), new Color(Gold.r, Gold.g, Gold.b, .22f));
            var details = Text(panel.transform, "Table Details", "TEXAS HOLD'EM   /   2–7 PLAYERS   /   BLINDS 5 - 10", 15,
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
            tableRoot = Stretch(Rect(canvasRoot, "At the table"), 0, 0, 0, 0).gameObject;
            var header = Panel(tableRoot.transform, "Hand and pot", Surface);
            var topLeft = new Vector2(0, 1);
            Anchor(header.rectTransform, topLeft, new Vector2(26, -24), new Vector2(240, 68));
            handLabel = CenterText(header.transform, "Hand", "", 15, Muted, 0, 14, 232, 26);
            potLabel = CenterText(header.transform, "Pot", "", 25, PaleGold, 0, -12, 232, 29);
            potLabel.fontStyle = FontStyles.Bold;
            var turnPanel = Panel(tableRoot.transform, "Turn status", new Color32(11, 24, 21, 220));
            turnRoot = turnPanel.gameObject;
            Anchor(turnPanel.rectTransform, topLeft, new Vector2(26, -100), new Vector2(240, 35));
            turnLabel = CenterText(turnPanel.transform, "Turn", "", 16, Cream, 0, 0, 232, 30);
            turnLabel.enableAutoSizing = true;
            turnLabel.fontSizeMin = 12;
            turnLabel.fontSizeMax = 16;

            leaveButton = Button(tableRoot.transform, "Leave table", "LEAVE TABLE", Vector2.zero, Vector2.zero,
                Surface, Cream, () => LeaveRequested?.Invoke());
            Anchor(leaveButton.GetComponent<RectTransform>(), Vector2.one, new Vector2(-26, -24), new Vector2(166, 42));

            var seat = Panel(tableRoot.transform, "Your seat", Surface);
            Anchor(seat.rectTransform, Vector2.zero, new Vector2(26, 24), new Vector2(318, 83));
            var name = new Vector2(20, 44);
            playerName = Text(seat.transform, "Name", "", 23, Cream);
            Anchor(playerName.rectTransform, Vector2.zero, name, new Vector2(278, 34));
            playerName.fontStyle = FontStyles.Bold;
            playerStats = Text(seat.transform, "Stack and combination", "", 17, PaleGold);
            Anchor(playerStats.rectTransform, Vector2.zero, new Vector2(20, 8), new Vector2(278, 38));
            playerStats.textWrappingMode = TextWrappingModes.Normal;
            playerStats.enableAutoSizing = true;
            playerStats.fontSizeMin = 13;
            playerStats.fontSizeMax = 17;
            BuildBoard();
            BuildComms();
            BuildHints();

            var result = Panel(tableRoot.transform, "Hand result", Ink);
            Anchor(result.rectTransform, new Vector2(.5f, 0), new Vector2(0, 24), new Vector2(650, 167));
            resultRoot = result.gameObject;
            Line(result.transform, new Vector2(0, 63), new Vector2(62, 2), Gold);
            resultLabel = CenterText(result.transform, "Winning hands", "", 26, Cream, 0, 5, 606, 108);
            resultLabel.fontStyle = FontStyles.Bold;
            resultLabel.textWrappingMode = TextWrappingModes.Normal;
            resultLabel.enableAutoSizing = true;
            resultLabel.fontSizeMin = 13;
            resultLabel.fontSizeMax = 26;
            nextHandLabel = CenterText(result.transform, "Next hand timer", "", 14, PaleGold, 0, -65, 600, 24);
            nextHandLabel.characterSpacing = 3;

            tableMessage = Text(tableRoot.transform, "Server message", "", 18, new Color32(255, 139, 119, 255), TextAlignmentOptions.Center);
            Anchor(tableMessage.rectTransform, new Vector2(.5f, 0), new Vector2(0, 110), new Vector2(700, 40));
            tableMessage.textWrappingMode = TextWrappingModes.Normal;
            BuildActions();
            BuildTablePanels();
        }

        private void BuildHints()
        {
            var panel = Panel(tableRoot.transform, "Controls guide", Surface);
            Anchor(panel.rectTransform, new Vector2(1, 0), new Vector2(-26, 24), new Vector2(243, 249));
            var title = Text(panel.transform, "Controls", "AT THE TABLE", 13, Gold);
            Anchor(title.rectTransform, Vector2.zero, new Vector2(15, 215), new Vector2(210, 24));
            title.fontStyle = FontStyles.Bold;
            title.characterSpacing = 3;
            lookKey = Hint(panel.transform, "RMB", "Hold to look around", 179);
            Hint(panel.transform, "WHEEL", "Zoom table", 145);
            peekKey = Hint(panel.transform, "SPACE", "Hold to peek", 111);
            hideKey = Hint(panel.transform, "X", "Hold to hide at reveal", 77);
            guideKey = Hint(panel.transform, "Q", "Hand rankings", 43);
            playersKey = Hint(panel.transform, "TAB", "Hold for player stats", 9);
        }

        private static Image Hint(Transform panel, string key, string description, int y)
        {
            var cap = Image(panel, key + " key", Raised, true);
            Anchor(cap.rectTransform, Vector2.zero, new Vector2(14, y), new Vector2(59, 27));
            var label = CenterText(cap.transform, "Key", key, 13, PaleGold, 0, 0, 57, 25);
            label.fontStyle = FontStyles.Bold;
            var text = Text(panel, description, description, 14, Cream);
            Anchor(text.rectTransform, Vector2.zero, new Vector2(84, y), new Vector2(151, 27));
            return cap;
        }
        private void BuildActions()
        {
            var bar = Panel(tableRoot.transform, "Poker actions", Surface);
            Anchor(bar.rectTransform, new Vector2(.5f, 0), new Vector2(0, 23), new Vector2(716, 79));
            actionRoot = bar.gameObject;
            foldButton = MoveButton(bar.transform, "Fold", "FOLD", -265, new Color32(76, 43, 41, 255), Cream, () => ActionRequested?.Invoke("fold", 0));
            callButton = MoveButton(bar.transform, "Check or call", "CHECK", -90, Gold, Ink,
                () => ActionRequested?.Invoke(table.toCall == 0 ? "check" : "call", 0));
            raiseButton = MoveButton(bar.transform, "Open raise", "RAISE", 85, Raised, Cream, OpenRaise);
            allInButton = MoveButton(bar.transform, "All-in", "ALL-IN", 260, Raised, Cream, () => ActionRequested?.Invoke("all-in", 0));

            var amount = Stretch(Rect(bar.transform, "Choose raise amount"), 0, 0, 0, 0);
            raiseControls = amount.gameObject;
            raiseLimits = CenterText(amount, "Raise limits", "", 12, Muted, -220, 18, 243, 21);
            raiseSlider = Rect(amount, "Raise slider").gameObject.AddComponent<Slider>();
            Center(raiseSlider.GetComponent<RectTransform>(), new Vector2(-220, -11), new Vector2(229, 30));
            raiseSlider.wholeNumbers = true;
            raiseSlider.navigation = new Navigation { mode = Navigation.Mode.None };
            var track = Image(raiseSlider.transform, "Track", Raised, true);
            Center(track.rectTransform, Vector2.zero, new Vector2(229, 8));
            var handleArea = Stretch(Rect(raiseSlider.transform, "Handle travel"), 11, 0, 11, 0);
            var handle = Image(handleArea, "Handle", Gold, true);
            Center(handle.rectTransform, Vector2.zero, new Vector2(22, 23));
            handle.raycastTarget = true;
            raiseSlider.targetGraphic = handle;
            raiseSlider.handleRect = handle.rectTransform;
            raiseInput = Input(amount, "Custom total", "", "", new Vector2(-40, 0), new Vector2(112, 49), UiFont);
            raiseInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            raiseInput.characterLimit = 10;
            raiseSlider.onValueChanged.AddListener(value =>
            {
                raiseInput.SetTextWithoutNotify(Mathf.RoundToInt(value).ToString());
                RefreshRaiseButton();
            });
            raiseInput.onValueChanged.AddListener(_ =>
            {
                if (ReadRaise(out int value)) raiseSlider.SetValueWithoutNotify(value);
                RefreshRaiseButton();
            });
            confirmRaise = Button(amount, "Confirm raise", "RAISE", new Vector2(98, 0), new Vector2(141, 49), Gold, Ink,
                () => { if (ReadRaise(out int value)) ActionRequested?.Invoke("raise", value); });
            Button(amount, "Cancel raise", "CANCEL", new Vector2(261, 0), new Vector2(161, 49), Raised, Cream, () =>
            {
                selectingRaise = false;
                RenderActions();
            });
        }

        private static Button MoveButton(Transform parent, string name, string label, int x, Color background, Color foreground, Action click) =>
            Button(parent, name, label, new Vector2(x, 0), new Vector2(159, 51), background, foreground, click);

        private static TextMeshProUGUI CenterText(Transform parent, string name, string value, float size, Color ink,
            float x, float y, float width, float height)
        {
            var label = Text(parent, name, value, size, ink, TextAlignmentOptions.Center);
            Center(label.rectTransform, new Vector2(x, y), new Vector2(width, height));
            return label;
        }
    }
}
