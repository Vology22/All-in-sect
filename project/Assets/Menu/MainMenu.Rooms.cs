using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AllInSect
{
    public sealed partial class MainMenu
    {
        [Header("Room list")]
        [SerializeField] private RectTransform roomListContent;
        [SerializeField] private RoomListRow roomRowTemplate;
        [SerializeField] private TMP_Text roomAvailability;
        [SerializeField] private Button createRoomButton;

        private readonly List<RoomListRow> roomRows = new();
        private bool creatingRoom;

        private bool CanUseRooms => !accountBusy && !string.IsNullOrEmpty(GameSession.SessionToken) &&
            (GameSession.IsLan || profile is { balance: > 0 } && (profile.brsImported || profile.brsAccessOverride));

        private RoomInfo SelectedRoom => Array.Find(rooms, item => item.id == selectedRoom);

        public void CreateRoom()
        {
            if (!CanUseRooms) return;
            var mine = Array.Find(rooms, room => !string.IsNullOrEmpty(room.yourCharacter));
            if (mine != null) SelectRoom(mine.id);
            else OpenCharacterChoice(null);
        }

        private void SelectRoom(string id)
        {
            if (!CanUseRooms) return;
            var room = Array.Find(rooms, item => item.id == id);
            if (room != null && CanSelectRoom(room)) OpenCharacterChoice(room);
        }

        private static bool CanSelectRoom(RoomInfo room) =>
            !string.IsNullOrEmpty(room.yourCharacter) || (room.takenCharacters?.Length ?? room.players) < room.capacity;

        private void RefreshRoomList()
        {
            bool usable = CanUseRooms;
            createRoomButton.interactable = usable;
            roomAvailability.text = !GameSession.IsLan && profile == null ? "Loading account…"
                : !GameSession.IsLan && !profile.brsImported && !profile.brsAccessOverride ? "Import BRS to create or join an online room."
                : !GameSession.IsLan && profile.balance == 0 ? $"Out of chips · next weekly credit {profile.nextWeek}"
                : rooms.Length == 0 ? "No open rooms. Create one to play." : "";

            for (int i = 0; i < rooms.Length; i++)
            {
                if (roomRows.Count == i)
                {
                    var row = Instantiate(roomRowTemplate, roomListContent);
                    row.Clicked(() => SelectRoom(row.RoomId));
                    roomRows.Add(row);
                }
                var room = rooms[i];
                var canSelect = CanSelectRoom(room);
                var action = !string.IsNullOrEmpty(room.yourCharacter) ? "REJOIN" : canSelect ? "JOIN" : "FULL";
                roomRows[i].Render(room.id, room.name, room.host, room.players, room.capacity, action, usable && canSelect);
            }
            for (int i = rooms.Length; i < roomRows.Count; i++)
                roomRows[i].gameObject.SetActive(false);
        }
    }
}
