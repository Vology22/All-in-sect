using TMPro;
using UnityEngine;
using static AllInSect.PokerUiKit;

namespace AllInSect
{
    public sealed partial class PokerTableUI
    {
        private const float GuideWidth = 326;
        private const float GuideOpenX = -26;
        private const float GuideClosedX = GuideWidth + 18;
        private RectTransform handGuide;
        private GameObject scoreboard;
        private (GameObject Panel, TextMeshProUGUI[] Cells)[] scoreRows;
        private bool guideOpen;
        private float guideVelocity;

        private static readonly (string Name, string Example)[] HandExamples =
        {
            ("Royal flush", "10♥ J♥ Q♥ K♥ A♥"),
            ("Straight flush", "5♣ 6♣ 7♣ 8♣ 9♣"),
            ("Four of a kind", "K♣ K♦ K♥ K♠ 3♣"),
            ("Full house", "Q♣ Q♦ Q♥ 8♣ 8♠"),
            ("Flush", "2♠ 5♠ 8♠ J♠ K♠"),
            ("Straight", "5♣ 6♦ 7♥ 8♠ 9♣"),
            ("Three of a kind", "9♣ 9♦ 9♥ 5♠ J♣"),
            ("Two pair", "J♣ J♦ 6♥ 6♠ A♣"),
            ("One pair", "A♣ A♥ 4♦ 7♠ 10♣"),
            ("High card", "A♠ J♣ 8♥ 5♦ 2♠")
        };

        internal void ToggleHandGuide()
        {
            guideOpen = !guideOpen;
            if (guideOpen) handGuide.gameObject.SetActive(true);
            HighlightHint(guideKey, guideOpen);
        }

        internal void UpdateTablePanels(bool showPlayers)
        {
            if (scoreboard.activeSelf != showPlayers)
            {
                scoreboard.SetActive(showPlayers);
                HighlightHint(playersKey, showPlayers);
                if (showPlayers && table != null) RenderScoreboard(table);
            }
            if (!handGuide.gameObject.activeSelf) return;

            var position = handGuide.anchoredPosition;
            float target = guideOpen ? GuideOpenX : GuideClosedX;
            position.x = Mathf.SmoothDamp(position.x, target, ref guideVelocity, .14f,
                Mathf.Infinity, Time.unscaledDeltaTime);
            handGuide.anchoredPosition = position;
            if (!guideOpen && Mathf.Abs(position.x - GuideClosedX) < .5f)
                handGuide.gameObject.SetActive(false);
        }

        private void BuildTablePanels()
        {
            var guide = Panel(tableRoot.transform, "Hand rankings", Surface);
            handGuide = Anchor(guide.rectTransform, Vector2.one, new Vector2(GuideClosedX, -81),
                new Vector2(GuideWidth, 464));
            PanelText(handGuide, "Hand guide title", "HAND RANKINGS", 20, Gold, 17, -15, 230, 34);
            HintKey(handGuide, "Q", GuideWidth - 57, -17);
            for (int i = 0; i < HandExamples.Length; i++)
            {
                var row = Image(handGuide, HandExamples[i].Name, i % 2 == 0 ? Raised : Surface, true);
                Anchor(row.rectTransform, new Vector2(0, 1), new Vector2(14, -58 - i * 39), new Vector2(298, 35));
                PanelText(row.transform, "Combination", HandExamples[i].Name, 15, Cream, 10, 0, 151, 35);
                var sample = PanelText(row.transform, "Example cards", HandExamples[i].Example, 15, PaleGold,
                    147, 0, 141, 35, TextAlignmentOptions.Right);
                sample.font = ChatFont;
            }
            guide.gameObject.SetActive(false);

            const int width = 788;
            var board = Panel(tableRoot.transform, "Player stats", Surface);
            Anchor(board.rectTransform, new Vector2(.5f, 1), new Vector2(0, -104), new Vector2(width, 419));
            scoreboard = board.gameObject;
            PanelText(board.transform, "Scoreboard title", "PLAYERS AT THIS TABLE", 22, Gold, 22, -13, 420, 40);
            HintKey(board.transform, "TAB", width - 63, -19);
            var positions = new[] { 11, 209, 296, 393, 490 };
            var widths = new[] { 191, 81, 91, 91, 254 };
            var headings = new[] { "PLAYER", "PING", "CHIPS", "HANDS WON", "BEST HAND" };
            for (int i = 0; i < headings.Length; i++)
                PanelText(board.transform, headings[i] + " heading", headings[i], 12, Muted,
                    positions[i] + 18, -62, widths[i], 28,
                    i is 0 or 4 ? TextAlignmentOptions.Left : TextAlignmentOptions.Center);

            scoreRows = new (GameObject, TextMeshProUGUI[])[PokerCharacterRoster.Characters.Length];
            for (int i = 0; i < scoreRows.Length; i++)
            {
                var row = Image(board.transform, $"Seat row {i + 1}", i % 2 == 0 ? Raised : Surface, true);
                Anchor(row.rectTransform, new Vector2(0, 1), new Vector2(12, -95 - i * 43), new Vector2(width - 24, 39));
                var cells = new TextMeshProUGUI[headings.Length];
                for (int column = 0; column < cells.Length; column++)
                {
                    cells[column] = PanelText(row.transform, headings[column], "", 16, Cream,
                        positions[column] + 6, 0, widths[column], 39,
                        column is 0 or 4 ? TextAlignmentOptions.Left : TextAlignmentOptions.Center);
                    cells[column].enableAutoSizing = true;
                    cells[column].fontSizeMin = 12;
                    cells[column].fontSizeMax = 16;
                    cells[column].richText = false;
                }
                scoreRows[i] = (row.gameObject, cells);
            }
            scoreboard.SetActive(false);
        }

        private void RenderScoreboard(PokerTableClient.TableState state)
        {
            for (int i = 0; i < scoreRows.Length; i++)
            {
                var row = scoreRows[i];
                bool occupied = i < state.players.Length;
                row.Panel.SetActive(occupied);
                if (!occupied) continue;
                var player = state.players[i];
                bool ownSeat = player.index == state.seat;
                row.Cells[0].text = ownSeat ? $"{player.name}  ·  YOU" : player.name;
                row.Cells[0].color = ownSeat ? PaleGold : Cream;
                row.Cells[1].text = player.pingMs > 0 ? $"{player.pingMs} ms" : "—";
                row.Cells[2].text = player.stack.ToString("N0");
                row.Cells[3].text = player.handsWon.ToString("N0");
                row.Cells[4].text = string.IsNullOrEmpty(player.bestHand) ? "—" : player.bestHand;
            }
        }

        private static TextMeshProUGUI PanelText(Transform panel, string name, string content, float size,
            Color color, float x, float y, float width, float height, TextAlignmentOptions alignment = TextAlignmentOptions.Left)
        {
            var label = Text(panel, name, content, size, color, alignment);
            Anchor(label.rectTransform, new Vector2(0, 1), new Vector2(x, y), new Vector2(width, height));
            return label;
        }

        private static void HintKey(Transform parent, string key, float x, float y)
        {
            var cap = Image(parent, key + " key", Raised, true);
            Anchor(cap.rectTransform, new Vector2(0, 1), new Vector2(x, y), new Vector2(41, 28));
            CenterText(cap.transform, "Key label", key, 13, PaleGold, 0, 0, 41, 28);
        }

    }
}
