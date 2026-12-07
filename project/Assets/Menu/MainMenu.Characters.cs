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
        [SerializeField] private TMP_Text characterMessage;
        [SerializeField] private RawImage characterPortrait;
        [SerializeField] private Button confirmCharacterButton;

        private int characterIndex;
        private string displayedCharacter;

        private void OpenCharacterChoice(RoomInfo room)
        {
            creatingRoom = room == null;
            selectedRoom = room?.id;
            characterMessage.text = "";
            var characters = PokerCharacterRoster.Characters;
            characterIndex = string.IsNullOrEmpty(room?.yourCharacter)
                ? Array.FindIndex(characters, character => CharacterAvailable(room, character.id))
                : Array.FindIndex(characters, character => character.id == room.yourCharacter);
            if (characterIndex < 0) characterIndex = 0;
            RefreshCharacterChoice();
            Show(characterView);
            refreshAt = 0;
        }

        public void BackToRoomList()
        {
            if (!accountBusy) OpenSelectedLobby();
        }

        public void PreviousCharacter() => ChangeCharacter(-1);
        public void NextCharacter() => ChangeCharacter(1);

        private void ChangeCharacter(int direction)
        {
            if (accountBusy) return;
            var count = PokerCharacterRoster.Characters.Length;
            characterIndex = (characterIndex + direction + count) % count;
            characterMessage.text = "";
            RefreshCharacterChoice();
        }

        public void ConfirmCharacter()
        {
            if (!CanUseRooms) return;
            var room = SelectedRoom;
            var character = PokerCharacterRoster.Characters[characterIndex];
            if (creatingRoom)
            {
                RunAccountAction("/rooms", JsonUtility.ToJson(new CharacterSelection { character = character.id }), body =>
                {
                    var created = JsonUtility.FromJson<RoomInfo>(body);
                    if (string.IsNullOrEmpty(created?.yourCharacter))
                    {
                        characterMessage.text = "The game server did not assign a seat.";
                        return;
                    }
                    EnterTable(created.id, created.yourCharacter);
                }, characterMessage);
            }
            else if (room != null && CanSelectRoom(room) && CharacterAvailable(room, character.id))
            {
                RunAccountAction("/join", JsonUtility.ToJson(new CharacterSelection { roomId = room.id, character = character.id }),
                    _ => EnterTable(room.id, character.id), characterMessage);
            }
        }

        private static void EnterTable(string roomId, string characterId)
        {
            GameSession.RoomId = roomId;
            GameSession.CharacterId = characterId;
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

            var room = SelectedRoom;
            bool available = creatingRoom || room != null && CanSelectRoom(room) && CharacterAvailable(room, character.id);
            if (!accountBusy)
            {
                characterStatus.text = creatingRoom ? "You will host this room."
                    : room == null ? "This room is no longer available."
                    : character.id == room.yourCharacter ? "Your seat"
                    : available ? $"{characterIndex + 1} / {PokerCharacterRoster.Characters.Length}" : "Character taken or room full.";
            }
            confirmCharacterButton.GetComponentInChildren<TMP_Text>().text = creatingRoom ? "CREATE & JOIN" : "TAKE A SEAT";
            confirmCharacterButton.interactable = available && CanUseRooms;
        }

        private static bool CharacterAvailable(RoomInfo room, string id) =>
            room == null || (!string.IsNullOrEmpty(room.yourCharacter) ? id == room.yourCharacter :
                room.takenCharacters == null || Array.IndexOf(room.takenCharacters, id) < 0);

        [Serializable] private sealed class CharacterSelection { public string roomId, character; }
    }
}
