using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AllInSect.PokerUiKit;

namespace AllInSect
{
    public sealed partial class PokerTableUI
    {
        internal event Action<string> ChatRequested;
        internal event Action VoiceToggleRequested;
        internal bool ChatOpen => chatPanel != null && chatPanel.gameObject.activeSelf;
        internal bool EditingChat => ChatOpen && chatInput.isFocused;
        internal bool PointerOverChat => ChatOpen && RectTransformUtility.RectangleContainsScreenPoint(chatPanel, UnityEngine.Input.mousePosition);

        private readonly TextMeshProUGUI[] boardRanks = new TextMeshProUGUI[5], boardSuits = new TextMeshProUGUI[5];
        private GameObject boardStrip;
        private RectTransform chatPanel, chatHistory;
        private RectTransform previewRoot;
        private readonly List<(GameObject Row, float Expires)> previews = new();
        private ScrollRect chatScroll;
        private TMP_InputField chatInput;
        private TextMeshProUGUI chatToggleLabel, chatError, voiceLabel;
        private Button chatSend;
        private int unread;

        private static TMP_FontAsset ChatFont =>
            Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF - Fallback") ?? UiFont;

        private void BuildBoard()
        {
            var top = Panel(tableRoot.transform, "Community cards", new Color32(9, 23, 21, 200));
            Anchor(top.rectTransform, new Vector2(.5f, 1), new Vector2(0, -18), new Vector2(260, 68));
            boardStrip = top.gameObject;
            for (int i = 0; i < boardRanks.Length; i++)
            {
                var card = Image(top.transform, $"Board card {i + 1}", Cream, true);
                Center(card.rectTransform, new Vector2((i - 2) * 49, 0), new Vector2(42, 56));
                boardRanks[i] = CenterText(card.transform, "Rank", "", 19, Ink, 0, 12, 41, 22);
                boardRanks[i].fontStyle = FontStyles.Bold;
                boardSuits[i] = CenterText(card.transform, "Suit", "", 24, Ink, 0, -11, 40, 29);
                boardSuits[i].font = ChatFont;
            }
            boardStrip.SetActive(false);
        }

        private void ShowBoard(string[] cards)
        {
            int count = Mathf.Min(cards?.Length ?? 0, boardRanks.Length);
            boardStrip.SetActive(count > 0);
            if (count == 0) return;
            boardStrip.GetComponent<RectTransform>().sizeDelta = new Vector2(count * 49 + 15, 68);
            for (int i = 0; i < boardRanks.Length; i++)
            {
                bool dealt = i < count && cards[i]?.Length == 2;
                var cell = (RectTransform)boardRanks[i].transform.parent;
                cell.gameObject.SetActive(dealt);
                if (!dealt) continue;
                cell.anchoredPosition = new Vector2((i - (count - 1) * .5f) * 49, 0);
                var card = cards[i];
                var suit = card[1];
                var color = suit is 'h' or 'd' ? (Color)new Color32(157, 36, 44, 255) : Ink;
                boardRanks[i].text = card[0] == 'T' ? "10" : card[0].ToString();
                boardRanks[i].color = boardSuits[i].color = color;
                boardSuits[i].text = suit switch { 'h' => "♥", 'd' => "♦", 's' => "♠", _ => "♣" };
            }
        }

        private void BuildComms()
        {
            var toggle = Button(tableRoot.transform, "Open chat", "CHAT · ENTER", Vector2.zero, Vector2.zero,
                Surface, Cream, () => { if (ChatOpen) CloseChat(); else OpenChat(); });
            Anchor(toggle.GetComponent<RectTransform>(), Vector2.zero, new Vector2(26, 117), new Vector2(146, 40));
            chatToggleLabel = toggle.GetComponentInChildren<TMP_Text>() as TextMeshProUGUI;
            chatToggleLabel.fontSize = 14;

            var voice = Button(tableRoot.transform, "Toggle voice", "HOLD V TO TALK", Vector2.zero, Vector2.zero,
                Surface, PaleGold, () => VoiceToggleRequested?.Invoke());
            Anchor(voice.GetComponent<RectTransform>(), Vector2.zero, new Vector2(182, 117), new Vector2(177, 40));
            voiceLabel = voice.GetComponentInChildren<TextMeshProUGUI>();
            voiceLabel.fontSize = 13;
            voiceLabel.enableAutoSizing = true;
            voiceLabel.fontSizeMin = 10;
            voiceLabel.fontSizeMax = 13;
            voiceLabel.characterSpacing = .5f;
            voiceLabel.richText = false;

            var panel = Panel(tableRoot.transform, "Table chat", Surface);
            chatPanel = Anchor(panel.rectTransform, Vector2.zero, new Vector2(26, 167), new Vector2(352, 289));
            var title = Text(chatPanel, "Chat heading", "TABLE CHAT", 15, Gold);
            title.characterSpacing = 2;
            title.fontStyle = FontStyles.Bold;
            Anchor(title.rectTransform, new Vector2(0, 1), new Vector2(14, -8), new Vector2(180, 25));
            var close = Button(chatPanel, "Close chat", "ESC", Vector2.zero, Vector2.zero, Raised, Cream, CloseChat);
            Anchor(close.GetComponent<RectTransform>(), Vector2.one, new Vector2(-12, -8), new Vector2(48, 25));
            close.GetComponentInChildren<TMP_Text>().fontSize = 12;

            var scrollRect = Stretch(Rect(chatPanel, "Chat log"), 14, 43, 14, 63);
            var view = Image(scrollRect, "Chat viewport", new Color32(9, 21, 20, 230), true);
            Stretch(view.rectTransform, 0, 0, 0, 0);
            view.raycastTarget = true;
            view.gameObject.AddComponent<RectMask2D>();
            chatHistory = Rect(view.transform, "Messages");
            chatHistory.anchorMin = new Vector2(0, 1);
            chatHistory.anchorMax = chatHistory.pivot = new Vector2(1, 1);
            chatHistory.sizeDelta = new Vector2(0, 0);
            var rows = chatHistory.gameObject.AddComponent<VerticalLayoutGroup>();
            rows.padding = new RectOffset(8, 8, 5, 5);
            rows.spacing = 4;
            rows.childAlignment = TextAnchor.UpperLeft;
            rows.childControlWidth = rows.childControlHeight = true;
            rows.childForceExpandWidth = true;
            rows.childForceExpandHeight = false;
            chatHistory.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            chatScroll = scrollRect.gameObject.AddComponent<ScrollRect>();
            chatScroll.content = chatHistory;
            chatScroll.viewport = view.rectTransform;
            chatScroll.horizontal = false;
            chatScroll.movementType = ScrollRect.MovementType.Clamped;
            chatScroll.scrollSensitivity = 22;

            chatInput = Input(chatPanel, "Message", "", "Message…", Vector2.zero, Vector2.zero, ChatFont);
            Anchor(chatInput.GetComponent<RectTransform>(), Vector2.zero, new Vector2(14, 12), new Vector2(236, 36));
            chatInput.characterLimit = 240;
            chatInput.richText = false;
            chatInput.restoreOriginalTextOnEscape = false;
            chatInput.textComponent.fontSize = 15;
            chatInput.onSubmit.AddListener(_ => SubmitMessage());
            chatSend = Button(chatPanel, "Send message", "SEND", Vector2.zero, Vector2.zero, Gold, Ink, SubmitMessage);
            Anchor(chatSend.GetComponent<RectTransform>(), new Vector2(1, 0), new Vector2(-14, 12), new Vector2(80, 36));
            chatSend.GetComponentInChildren<TMP_Text>().fontSize = 14;
            chatError = Text(chatPanel, "Message status", "", 11, new Color32(255, 155, 140, 255));
            Anchor(chatError.rectTransform, Vector2.zero, new Vector2(15, 47), new Vector2(314, 16));
            chatPanel.gameObject.SetActive(false);

            previewRoot = Anchor(Rect(tableRoot.transform, "Recent chat messages"), Vector2.zero,
                new Vector2(26, 167), new Vector2(352, 166));
            var previewLayout = previewRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            previewLayout.spacing = 5;
            previewLayout.childAlignment = TextAnchor.LowerLeft;
            previewLayout.childControlWidth = previewLayout.childControlHeight = true;
            previewLayout.childForceExpandWidth = true;
            previewLayout.childForceExpandHeight = false;
        }
        internal void OpenChat()
        {
            chatPanel.gameObject.SetActive(true);
            ClearChatPreviews();
            unread = 0;
            RefreshChatButton();
            ScrollChatToBottom();
            chatInput.Select();
            chatInput.ActivateInputField();
        }

        internal void CloseChat()
        {
            chatInput.DeactivateInputField();
            chatPanel.gameObject.SetActive(false);
            RefreshChatButton();
        }

        internal void ResetChat()
        {
            if (chatPanel == null) return;
            CloseChat();
            ClearChatPreviews();
            foreach (Transform row in chatHistory) Destroy(row.gameObject);
            chatInput.SetTextWithoutNotify("");
            SetChatSending(false);
            SetChatError("");
            unread = 0;
            RefreshChatButton();
        }

        internal void SetChatSending(bool sending) => chatSend.interactable = !sending;
        internal void SetChatError(string error) => chatError.text = error;

        internal void ChatSent(string sent)
        {
            if (chatInput.text.Trim() == sent) chatInput.SetTextWithoutNotify("");
            if (ChatOpen)
            {
                chatInput.Select();
                chatInput.ActivateInputField();
            }
        }

        internal void AddChatMessage(string from, string text, bool notify)
        {
            bool follow = chatHistory.childCount == 0 || chatScroll.verticalNormalizedPosition <= .04f;
            if (chatHistory.childCount >= 48)
            {
                var oldest = chatHistory.GetChild(0);
                oldest.SetParent(chatPanel, false);
                oldest.gameObject.SetActive(false);
                Destroy(oldest.gameObject);
            }
            var row = Text(chatHistory, "Chat message", from + "  ·  " + text, 15, Cream, TextAlignmentOptions.TopLeft);
            row.font = ChatFont;
            row.richText = false;
            row.textWrappingMode = TextWrappingModes.Normal;
            row.overflowMode = TextOverflowModes.Overflow;
            var size = row.GetPreferredValues(row.text, 308, 0);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = Mathf.Max(19, size.y);
            if (!ChatOpen)
            {
                unread++;
                RefreshChatButton();
                if (notify) AddChatPreview(row.text);
            }
            else if (follow) ScrollChatToBottom();
        }

        internal void SetVoiceStatus(string status, bool speaking)
        {
            voiceLabel.text = status;
            voiceLabel.color = speaking ? (Color)new Color32(129, 219, 164, 255) : PaleGold;
        }

        private void Update()
        {
            while (previews.Count > 0 && previews[0].Expires <= Time.unscaledTime)
                RemoveChatPreview();
        }

        private void AddChatPreview(string message)
        {
            if (previews.Count == 3) RemoveChatPreview();
            var panel = Image(previewRoot, "Incoming chat", Surface, true);
            var text = Text(panel.transform, "Message", message, 14, Cream, TextAlignmentOptions.Left);
            text.font = ChatFont;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.richText = false;
            text.maxVisibleLines = 3;
            Stretch(text.rectTransform, 12, 4, 12, 4);
            float height = text.GetPreferredValues(message, 328, 0).y + 8;
            panel.gameObject.AddComponent<LayoutElement>().preferredHeight = Mathf.Clamp(height, 27, 55);
            previews.Add((panel.gameObject, Time.unscaledTime + 10));
        }

        private void RemoveChatPreview()
        {
            var row = previews[0].Row;
            previews.RemoveAt(0);
            row.SetActive(false);
            Destroy(row);
        }

        private void ClearChatPreviews()
        {
            while (previews.Count > 0) RemoveChatPreview();
        }

        private void SubmitMessage()
        {
            if (string.IsNullOrWhiteSpace(chatInput.text)) return;
            SetChatError("");
            ChatRequested?.Invoke(chatInput.text);
        }

        private void ScrollChatToBottom()
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(chatHistory);
            chatScroll.verticalNormalizedPosition = 0;
        }

        private void RefreshChatButton() =>
            chatToggleLabel.text = ChatOpen ? "CLOSE CHAT" : unread > 0 ? $"CHAT  ·  {Math.Min(99, unread)} NEW" : "CHAT · ENTER";
    }
}
