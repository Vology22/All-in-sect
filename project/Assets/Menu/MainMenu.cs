using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AllInSect
{
    public sealed partial class MainMenu : MonoBehaviour
    {
        [Header("Pages")]
        [SerializeField] private GameObject mainView;
        [SerializeField] private GameObject authView;
        [SerializeField] private GameObject playView;
        [SerializeField] private GameObject brsView;
        [SerializeField] private GameObject settingsView;
        [SerializeField] private GameObject rulesView;
        [SerializeField] private TMP_Text connectionNotice;

        [Header("Settings")]
        [SerializeField] private Slider volumeSlider;
        [SerializeField] private TMP_Text volumeLabel;
        [SerializeField] private Slider voiceVolumeSlider;
        [SerializeField] private TMP_Text voiceVolumeLabel;
        [SerializeField] private TMP_Text fullscreenLabel;

        private GameObject[] pages;
        private GameObject currentView;

        private void Start()
        {
            pages = new[] { mainView, authView, playView, brsView, settingsView, rulesView, lanView, characterView, adminView };
            GameSession.ApplySettings();
            foreach (var button in mainView.transform.parent.GetComponentsInChildren<Button>(true))
                if (!button.TryGetComponent<RoomListRow>(out _)) button.onClick.AddListener(GameAudio.PlayMenuClick);
            volumeSlider.SetValueWithoutNotify(GameSession.Volume);
            RefreshVolumeLabel(GameSession.Volume);
            voiceVolumeSlider.SetValueWithoutNotify(GameSession.VoiceVolume);
            RefreshVoiceVolumeLabel(GameSession.VoiceVolume);
            RefreshFullscreenLabel();
            RefreshLobbyView();
            lanNameInput.SetTextWithoutNotify(GameSession.LanName.Length > 0
                ? GameSession.LanName : $"Player{UnityEngine.Random.Range(100, 999)}");
            if (GameSession.ConsumeLobby() && !string.IsNullOrEmpty(GameSession.SessionToken)) OpenSelectedLobby();
            else ShowHomeWithNotice();
        }

        private void Update()
        {
            TickAccount();
            if (currentView == mainView) TickHomeWallet();
            if (currentView == mainView && Application.isFocused && Keyboard.current?.aKey.wasPressedThisFrame == true)
                CountAdminPress();
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && currentView != mainView)
                OpenHome();
        }

        private void Show(GameObject view)
        {
            if (currentView == adminView && view != adminView) ClearAdminAccess();
            if (view != mainView) adminPresses = 0;
            if (view != mainView && connectionNotice != null) connectionNotice.text = "";
            EventSystem.current?.SetSelectedGameObject(null);
            foreach (var page in pages)
                page.SetActive(page == view);
            currentView = view;
            if (view == mainView) nextHomeWalletPoll = 0;
        }

        public void OpenHome()
        {
            if (!accountBusy && !adminBusy) Show(mainView);
        }

        private void ShowHomeWithNotice()
        {
            Show(mainView);
            var notice = GameSession.ConsumeConnectionNotice();
            if (connectionNotice != null) connectionNotice.text = notice ?? "";
        }

        public void OpenRules() => Show(rulesView);
        public void OpenSettings() => Show(settingsView);

        public void SetVolume(float volume)
        {
            GameSession.Volume = volume;
            AudioListener.volume = volume;
            RefreshVolumeLabel(volume);
        }

        private void RefreshVolumeLabel(float volume) => volumeLabel.text = $"{Mathf.RoundToInt(volume * 100)}%";

        public void SetVoiceVolume(float volume)
        {
            GameSession.VoiceVolume = volume;
            RefreshVoiceVolumeLabel(GameSession.VoiceVolume);
            PlayerPrefs.Save();
        }

        private void RefreshVoiceVolumeLabel(float volume) => voiceVolumeLabel.text = $"{Mathf.RoundToInt(volume * 100)}%";

        public void ToggleFullscreen()
        {
            GameSession.Fullscreen = !GameSession.Fullscreen;
            Screen.fullScreen = GameSession.Fullscreen;
            RefreshFullscreenLabel();
        }

        private void RefreshFullscreenLabel() =>
            fullscreenLabel.text = GameSession.Fullscreen ? "FULLSCREEN  ON" : "FULLSCREEN  OFF";

        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
