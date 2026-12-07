using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AllInSect
{
    public sealed partial class MainMenu
    {
        [Header("Character selection")]
        [SerializeField] private GameObject characterView;
        [SerializeField] private TMP_Text characterName;
        [SerializeField] private TMP_Text characterStatus;
        [SerializeField] private RawImage characterPortrait;
        [SerializeField] private Button confirmCharacterButton;

        private int characterIndex;
        private string displayedCharacter;

        public void EnterRoom()
        {
            var room = Array.Find(rooms, item => item.id == selectedRoom);
            if (accountBusy || room == null || string.IsNullOrEmpty(GameSession.SessionToken)) return;

            var characters = PokerCharacterRoster.Characters;
            characterIndex = string.IsNullOrEmpty(room.yourCharacter)
                ? Array.FindIndex(characters, character => CharacterAvailable(room, character.id))
                : Array.FindIndex(characters, character => character.id == room.yourCharacter);
            if (characterIndex < 0) characterIndex = 0;
            RefreshCharacterChoice();
            Show(characterView);
            refreshAt = 0;
        }

        public void BackToRoomList() => OpenSelectedLobby();

        public void PreviousCharacter() => ChangeCharacter(-1);
        public void NextCharacter() => ChangeCharacter(1);

        private void ChangeCharacter(int direction)
        {
            var count = PokerCharacterRoster.Characters.Length;
            characterIndex = (characterIndex + direction + count) % count;
            RefreshCharacterChoice();
        }

        public void ConfirmCharacter()
        {
            var room = Array.Find(rooms, item => item.id == selectedRoom);
            var character = PokerCharacterRoster.Characters[characterIndex];
            if (room == null || !CharacterAvailable(room, character.id) || string.IsNullOrEmpty(GameSession.SessionToken))
                return;
            GameSession.RoomId = room.id;
            GameSession.CharacterId = character.id;
            GameSession.RequestAutoJoin();
            SceneManager.LoadScene(GameSession.TableScene);
        }

        private void RefreshCharacterChoice()
        {
            var character = PokerCharacterRoster.Characters[characterIndex];
            if (displayedCharacter != character.id)
            {
                displayedCharacter = character.id;
                characterName.text = character.name;
                characterPortrait.texture = Resources.Load<Texture2D>($"PokerCharacters/{character.model}_Portrait");
                var fitter = characterPortrait.GetComponent<AspectRatioFitter>();
                if (characterPortrait.texture != null && fitter != null)
                    fitter.aspectRatio = (float)characterPortrait.texture.width / characterPortrait.texture.height;
            }

            var room = Array.Find(rooms, item => item.id == selectedRoom);
            bool available = room != null && CharacterAvailable(room, character.id);
            characterStatus.text = room == null ? "This table is no longer available."
                : character.id == room.yourCharacter ? "Your seat"
                : available ? $"{characterIndex + 1} / {PokerCharacterRoster.Characters.Length}" : "Already taken";
            confirmCharacterButton.interactable = available;
        }

        private static bool CharacterAvailable(RoomInfo room, string id) =>
            !string.IsNullOrEmpty(room.yourCharacter) ? id == room.yourCharacter :
            room.takenCharacters == null || Array.IndexOf(room.takenCharacters, id) < 0;
    }
}
