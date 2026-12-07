sealed record RoomSummary(string Id, string Name, int Players, int Capacity, string[] TakenCharacters, string? YourCharacter);
sealed record Lobby(int Online, RoomSummary[] Rooms);

sealed class PokerRooms(PlayerStore store)
{
    private readonly object gate = new();
    private readonly Dictionary<string, Room> rooms = new();
    private readonly Dictionary<long, long> seen = new();

    public void Seen(long player)
    {
        lock (gate) seen[player] = Environment.TickCount64;
    }

    public int Online()
    {
        lock (gate)
        {
            var now = Environment.TickCount64;
            foreach (var offline in seen.Where(entry => now - entry.Value >= 60_000).Select(entry => entry.Key).ToArray())
                seen.Remove(offline);
            return seen.Count;
        }
    }

    public Lobby List(long playerId)
    {
        lock (gate)
        {
            var now = Environment.TickCount64;
            var summaries = new List<RoomSummary>();
            foreach (var room in rooms.Values.ToArray())
            {
                var occupancy = room.Table.Occupancy(playerId);
                int count = occupancy.Players;
                if (count == 0 && now - room.LastOccupied >= 900_000)
                {
                    rooms.Remove(room.Id);
                    continue;
                }
                if (count > 0) room.LastOccupied = now;
                summaries.Add(new RoomSummary(room.Id, room.Name, count, HoldemTable.Characters.Length, occupancy.Taken, occupancy.Yours));
            }
            return new Lobby(Online(), summaries.OrderBy(room => room.Players >= room.Capacity && room.YourCharacter is null).ToArray());
        }
    }

    public RoomSummary Create(Player player)
    {
        lock (gate)
        {
            var lobby = List(player.Id);
            if (rooms.Values.FirstOrDefault(room => room.Owner == player.Id) is { } existing)
                return lobby.Rooms.Single(room => room.Id == existing.Id);

            var id = Guid.NewGuid().ToString("N");
            var room = new Room(id, $"{player.Username}'s table", player.Id, new HoldemTable(store));
            rooms.Add(id, room);
            return new RoomSummary(id, room.Name, 0, HoldemTable.Characters.Length, [], null);
        }
    }

    public object Join(Player player, string? roomId, string? character)
    {
        lock (gate)
        {
            if (roomId is null || !rooms.TryGetValue(roomId, out var room))
                throw new TableError("This room is no longer available. Return to the lobby.", 404);
            if (rooms.Values.Any(other => other != room && other.Table.Contains(player.Id)))
                throw new TableError("You already have a seat at another table.");
            var reply = room.Table.Join(player, character);
            room.LastOccupied = Environment.TickCount64;
            return reply;
        }
    }

    public object View(Player player) => AtRoom(player, table => table.View(player.Id));
    public object Act(Player player, Move move) => AtRoom(player, table => table.Act(player.Id, move));
    public object Controls(Player player, TableControls controls) => AtRoom(player, table => table.SetControls(player.Id, controls));
    public object ReadChat(Player player, long after) => AtRoom(player, table => table.ReadChat(player.Id, after));
    public object WriteChat(Player player, string? text) => AtRoom(player, table => table.WriteChat(player.Id, text));
    public object ReadVoice(Player player, long after) => AtRoom(player, table => table.ReadVoice(player.Id, after));
    public object WriteVoice(Player player, byte[]? samples) => AtRoom(player, table => table.WriteVoice(player.Id, samples));
    public object Leave(Player player) => AtRoom(player, table => table.Leave(player.Id));

    public void RemoveGuest(Player player)
    {
        lock (gate)
        {
            var room = rooms.Values.FirstOrDefault(room => room.Table.Contains(player.Id));
            room?.Table.Leave(player.Id);
            seen.Remove(player.Id);
        }
    }

    private object AtRoom(Player player, Func<HoldemTable, object> action)
    {
        lock (gate)
        {
            var room = rooms.Values.FirstOrDefault(room => room.Table.Contains(player.Id))
                ?? throw new TableError("Join the table first.", 404);
            room.LastOccupied = Environment.TickCount64;
            return action(room.Table);
        }
    }

    private sealed record Room(string Id, string Name, long Owner, HoldemTable Table)
    {
        public long LastOccupied { get; set; } = Environment.TickCount64;
    }
}
