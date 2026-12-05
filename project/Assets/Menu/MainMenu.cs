using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static AllInSect.PokerUiKit;

namespace AllInSect
{
    /// <summary>
    /// Главное меню в отдельной сцене. Весь интерфейс строится кодом в стиле PokerTableUI (PokerUiKit),
    /// поэтому в сцене нужна только камера и один объект с этим компонентом.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        private sealed class DriftCard
        {
            public RectTransform rect;
            public RawImage image;
            public float speed, spin;
        }

        private RectTransform canvasRoot, backdrop;
        private GameObject mainView, playView, settingsView, rulesView, currentView;
        private CanvasGroup currentGroup;
        private TMP_InputField serverInput, nicknameInput;
        private TextMeshProUGUI playMessage, volumeLabel, fullscreenLabel;
        private readonly List<DriftCard> cards = new();
        private Texture2D[] cardTextures = Array.Empty<Texture2D>();

        private void Start()
        {
            GameSession.ApplySettings();
            BuildCanvas();
            BuildBackdrop();
            BuildMain();
            BuildPlay();
            BuildSettings();
            BuildRules();
            Show(mainView);
        }

        private void Update()
        {
            if (currentGroup != null && currentGroup.alpha < 1)
                currentGroup.alpha = Mathf.MoveTowards(currentGroup.alpha, 1, Time.unscaledDeltaTime * 5f);

            var width = canvasRoot.rect.width > 1 ? canvasRoot.rect.width : 1600;
            var height = canvasRoot.rect.height > 1 ? canvasRoot.rect.height : 900;
            foreach (var card in cards)
            {
                var position = card.rect.anchoredPosition;
                position.y += card.speed * Time.unscaledDeltaTime;
                card.rect.anchoredPosition = position;
                card.rect.Rotate(0, 0, card.spin * Time.unscaledDeltaTime);
                if (position.y > height / 2 + 140) Respawn(card, width, height, false);
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && currentView != mainView)
                Show(mainView);
        }

        // ---------- Каркас ----------

        private void BuildCanvas()
        {
            var canvasObject = new GameObject("Main Menu Interface", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvasRoot = canvasObject.GetComponent<RectTransform>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100;

            if (EventSystem.current == null)
            {
                var eventSystem = new GameObject("Menu Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
                eventSystem.transform.SetParent(transform, false);
            }
        }

        private void BuildBackdrop()
        {
            var background = Image(canvasRoot, "Background", Ink);
            Stretch(background.rectTransform, 0, 0, 0, 0);
            var glow = Image(canvasRoot, "Ambient Glow", new Color(Gold.r, Gold.g, Gold.b, .07f), true);
            Center(glow.rectTransform, new Vector2(0, 20), new Vector2(1100, 840));

            backdrop = Rect(canvasRoot, "Drifting Cards");
            Stretch(backdrop, 0, 0, 0, 0);
            cardTextures = Resources.LoadAll<Texture2D>("PokerCards");
            if (cardTextures.Length > 0)
            {
                var width = canvasRoot.rect.width > 1 ? canvasRoot.rect.width : 1600;
                var height = canvasRoot.rect.height > 1 ? canvasRoot.rect.height : 900;
                for (var i = 0; i < 16; i++)
                {
                    var card = new DriftCard();
                    var rect = Rect(backdrop, "Card");
                    card.rect = rect;
                    card.image = rect.gameObject.AddComponent<RawImage>();
                    card.image.raycastTarget = false;
                    cards.Add(card);
                    Respawn(card, width, height, true);
                }
            }

            var shade = Image(canvasRoot, "Vignette", new Color(3f / 255, 12f / 255, 11f / 255, .55f));
            Stretch(shade.rectTransform, 0, 0, 0, 0);
        }

        private void Respawn(DriftCard card, float width, float height, bool anywhere)
        {
            var texture = cardTextures[UnityEngine.Random.Range(0, cardTextures.Length)];
            card.image.texture = texture;
            card.image.color = new Color(1, 1, 1, UnityEngine.Random.Range(.10f, .22f));
            var cardWidth = UnityEngine.Random.Range(90f, 150f);
            var cardHeight = cardWidth * texture.height / Mathf.Max(1, texture.width);
            card.rect.sizeDelta = new Vector2(cardWidth, cardHeight);
            card.rect.anchorMin = card.rect.anchorMax = card.rect.pivot = new Vector2(.5f, .5f);
            card.rect.anchoredPosition = new Vector2(
                UnityEngine.Random.Range(-width / 2, width / 2),
                anywhere ? UnityEngine.Random.Range(-height / 2, height / 2) : -height / 2 - 140);
            card.rect.localRotation = Quaternion.Euler(0, 0, UnityEngine.Random.Range(-35f, 35f));
            card.speed = UnityEngine.Random.Range(16f, 42f);
            card.spin = UnityEngine.Random.Range(-7f, 7f);
        }

        private GameObject NewView(string name)
        {
            var view = Rect(canvasRoot, name);
            Stretch(view, 0, 0, 0, 0);
            view.gameObject.AddComponent<CanvasGroup>();
            view.gameObject.SetActive(false);
            return view.gameObject;
        }

        private void Show(GameObject view)
        {
            if (currentView != null) currentView.SetActive(false);
            currentView = view;
            currentGroup = view.GetComponent<CanvasGroup>();
            currentGroup.alpha = 0;
            view.SetActive(true);
        }

        private void Title(Transform parent, float y)
        {
            var title = Text(parent, "Title", "ALL-IN-SECT", 84, Cream, TextAlignmentOptions.Center);
            title.fontStyle = FontStyles.Bold;
            title.characterSpacing = 14;
            Center(title.rectTransform, new Vector2(0, y), new Vector2(1000, 110));
            var subtitle = Text(parent, "Subtitle", "THE MIDNIGHT POKER CLUB", 20, Gold, TextAlignmentOptions.Center);
            subtitle.characterSpacing = 8;
            Center(subtitle.rectTransform, new Vector2(0, y - 66), new Vector2(800, 34));
        }

        private Image SubPanel(Transform parent, string heading, Vector2 size)
        {
            var panel = Panel(parent, heading, Surface);
            Center(panel.rectTransform, new Vector2(0, -20), size);
            var title = Text(panel.transform, "Heading", heading, 30, Cream, TextAlignmentOptions.Center);
            title.fontStyle = FontStyles.Bold;
            title.characterSpacing = 8;
            Center(title.rectTransform, new Vector2(0, size.y / 2 - 52), new Vector2(size.x - 60, 44));
            Line(panel.transform, new Vector2(0, size.y / 2 - 92), new Vector2(size.x - 80, 1),
                new Color(Gold.r, Gold.g, Gold.b, .45f));
            return panel;
        }

        private void BackButton(Transform parent, float y)
        {
            Button(parent, "Back", "BACK", new Vector2(0, y), new Vector2(240, 52),
                new Color32(40, 50, 44, 255), Cream, () => Show(mainView));
        }

        // ---------- Главный экран ----------

        private void BuildMain()
        {
            mainView = NewView("Main");
            Title(mainView.transform, 250);
            Line(mainView.transform, new Vector2(0, 168), new Vector2(520, 1), new Color(Gold.r, Gold.g, Gold.b, .45f));

            var size = new Vector2(420, 66);
            Button(mainView.transform, "Play", "PLAY", new Vector2(0, 100), size, Gold, Ink,
                () => Show(playView), true);
            Button(mainView.transform, "How To Play", "HOW TO PLAY", new Vector2(0, 20), size, Raised, Cream,
                () => Show(rulesView));
            Button(mainView.transform, "Settings", "SETTINGS", new Vector2(0, -60), size, Raised, Cream,
                () => Show(settingsView));
            Button(mainView.transform, "Quit", "QUIT", new Vector2(0, -140), size, new Color32(58, 33, 31, 255), Cream, Quit);

            var details = Text(mainView.transform, "Details", "TEXAS HOLD'EM   /   HEADS-UP   /   BLINDS 5 - 10", 15,
                Muted, TextAlignmentOptions.Center);
            details.characterSpacing = 3;
            Center(details.rectTransform, new Vector2(0, -230), new Vector2(800, 28));

            var footer = Text(mainView.transform, "Footer", "GOOD COMPANY. HIGH STAKES. NO ANTLERS.", 13, Gold,
                TextAlignmentOptions.Center);
            footer.characterSpacing = 4;
            Anchor(footer.rectTransform, new Vector2(.5f, 0), Vector2.zero, new Vector2(700, 24));
            footer.rectTransform.anchoredPosition = new Vector2(0, 54);
            footer.rectTransform.pivot = new Vector2(.5f, 0);

            var credit = Text(mainView.transform, "Credit", "PROJECT WORK  /  SFEDU  /  INSTITUTE OF MATHEMATICS, MECHANICS AND COMPUTER SCIENCE",
                11, Muted, TextAlignmentOptions.Center);
            credit.characterSpacing = 2;
            Anchor(credit.rectTransform, new Vector2(.5f, 0), new Vector2(0, 22), new Vector2(1100, 22));
            credit.rectTransform.pivot = new Vector2(.5f, 0);
        }

        // ---------- Вход за стол ----------

        private void BuildPlay()
        {
            playView = NewView("Play");
            var panel = SubPanel(playView.transform, "TAKE A SEAT", new Vector2(610, 520));
            var p = panel.transform;

            AddLabel(p, "SERVER ADDRESS", new Vector2(-232, 112));
            serverInput = Input(p, "Server", GameSession.Address, "Server address", new Vector2(0, 72),
                new Vector2(510, 54), UiFont);
            serverInput.characterLimit = 256;
            AddLabel(p, "NICKNAME", new Vector2(-232, 21));
            var saved = GameSession.Nickname;
            nicknameInput = Input(p, "Nickname", string.IsNullOrWhiteSpace(saved) ? "Player " + UnityEngine.Random.Range(100, 1000) : saved,
                "Your name at the table", new Vector2(0, -19), new Vector2(510, 54), UiFont);
            nicknameInput.characterLimit = 24;

            Button(p, "Join", "TAKE A SEAT", new Vector2(0, -100), new Vector2(510, 62), Gold, Ink, Join, true);
            playMessage = Text(p, "Message", "", 16, new Color32(232, 126, 110, 255), TextAlignmentOptions.Center);
            playMessage.textWrappingMode = TextWrappingModes.Normal;
            Center(playMessage.rectTransform, new Vector2(0, -152), new Vector2(500, 36));
            BackButton(p, -205);
        }

        private void AddLabel(Transform parent, string value, Vector2 position)
        {
            var label = Text(parent, "Label", value, 13, Gold);
            label.characterSpacing = 3;
            Center(label.rectTransform, position, new Vector2(250, 22));
        }

        private void Join()
        {
            var address = serverInput.text.Trim();
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            {
                playMessage.text = "Enter an HTTP or HTTPS server address.";
                return;
            }
            var nickname = nicknameInput.text.Trim();
            if (nickname.Length == 0) nickname = "Player " + UnityEngine.Random.Range(100, 1000);

            GameSession.Address = address;
            GameSession.Nickname = nickname;
            PlayerPrefs.Save();
            GameSession.RequestAutoJoin();
            SceneManager.LoadScene(GameSession.TableScene);
        }

        // ---------- Настройки ----------

        private void BuildSettings()
        {
            settingsView = NewView("Settings");
            var panel = SubPanel(settingsView.transform, "SETTINGS", new Vector2(610, 440));
            var p = panel.transform;

            AddLabel(p, "VOLUME", new Vector2(-232, 70));
            volumeLabel = Text(p, "Volume Value", "", 16, PaleGold, TextAlignmentOptions.Right);
            Center(volumeLabel.rectTransform, new Vector2(212, 70), new Vector2(100, 24));
            BuildVolumeSlider(p, new Vector2(0, 28));

            fullscreenLabel = null;
            var toggle = Button(p, "Fullscreen", "", new Vector2(0, -50), new Vector2(510, 56), Raised, Cream, ToggleFullscreen);
            fullscreenLabel = toggle.GetComponentInChildren<TextMeshProUGUI>();
            RefreshFullscreenLabel();
            BackButton(p, -150);
        }

        private void BuildVolumeSlider(Transform parent, Vector2 position)
        {
            var track = Image(parent, "Volume Slider", Raised, true);
            Center(track.rectTransform, position, new Vector2(510, 16));
            track.raycastTarget = true;

            var fillArea = Rect(track.transform, "Fill Area");
            Stretch(fillArea, 0, 0, 0, 0);
            var fill = Image(fillArea, "Fill", Gold, true);
            var handleArea = Rect(track.transform, "Handle Area");
            handleArea.anchorMin = new Vector2(0, .5f);
            handleArea.anchorMax = new Vector2(1, .5f);
            handleArea.pivot = new Vector2(.5f, .5f);
            handleArea.anchoredPosition = Vector2.zero;
            handleArea.sizeDelta = new Vector2(-28, 28);
            var handle = Image(handleArea, "Handle", PaleGold, true);
            handle.rectTransform.sizeDelta = new Vector2(28, 0);
            handle.raycastTarget = true;

            var slider = track.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0;
            slider.maxValue = 1;
            slider.transition = Selectable.Transition.None;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.SetValueWithoutNotify(GameSession.Volume);
            RefreshVolumeLabel(GameSession.Volume);
            slider.onValueChanged.AddListener(value =>
            {
                GameSession.Volume = value;
                AudioListener.volume = value;
                RefreshVolumeLabel(value);
            });
        }

        private void RefreshVolumeLabel(float value) => volumeLabel.text = $"{Mathf.RoundToInt(value * 100)}%";

        private void ToggleFullscreen()
        {
            GameSession.Fullscreen = !GameSession.Fullscreen;
            Screen.fullScreen = GameSession.Fullscreen;
            RefreshFullscreenLabel();
        }

        private void RefreshFullscreenLabel() =>
            fullscreenLabel.text = GameSession.Fullscreen ? "FULLSCREEN:  ON" : "FULLSCREEN:  OFF";

        // ---------- Как играть ----------

        private void BuildRules()
        {
            rulesView = NewView("Rules");
            var panel = SubPanel(rulesView.transform, "HOW TO PLAY", new Vector2(760, 560));
            var p = panel.transform;

            var body = Text(p, "Rules", string.Join("\n\n", new[]
            {
                "Two players, one table: Texas Hold'em, heads-up, blinds 5 and 10.",
                "Everyone gets two hole cards. Five shared cards follow: flop, turn and river. The best five-card hand wins the pot.",
                "On your turn: FOLD, CHECK / CALL, RAISE or go ALL-IN. You have a limited time to act.",
                "Hold the right mouse button to look around the Mantis Lounge.",
                "In the full game your chips depend on your BRS results, and the best players climb the leaderboard.",
            }), 19, Cream, TextAlignmentOptions.TopLeft);
            body.textWrappingMode = TextWrappingModes.Normal;
            body.overflowMode = TextOverflowModes.Overflow;
            body.lineSpacing = 6;
            Center(body.rectTransform, new Vector2(0, 14), new Vector2(660, 360));
            BackButton(p, -222);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
