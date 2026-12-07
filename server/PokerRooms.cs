sealed record RoomSummary(string Id, string Name, string Host, int Players, int Capacity,
    string[] TakenCharacters, string? YourCharacter);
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
            PruneSeen();
            return seen.Count;
        }
    }

    public long[] OnlinePlayerIds()
    {
        lock (gate)
        {
            PruneSeen();
            return seen.Keys.ToArray();
        }
    }

    private void PruneSeen()
    {
        var now = Environment.TickCount64;
        foreach (var offline in seen.Where(entry => now - entry.Value >= 60_000).Select(entry => entry.Key).ToArray())
            seen.Remove(offline);
    }

    public AdminPlayer ApplyAdminAction(Player actor, Player target, string action, Guid requestId)
    {
        lock (gate)
        {
            if (action == "clear" && FindRoom(target.Id) is not null)
                throw new TableError("The player must leave the table before clearing their balance.");
            return store.ApplyAdminAction(actor, target, action, requestId);
        }
    }

    public Lobby List(long playerId)
    {
        lock (gate)
        {
            var summaries = new List<RoomSummary>();
            foreach (var room in rooms.Values.ToArray())
            {
                var summary = RefreshRoom(room, playerId);
                if (!room.Practice && summary is not null) summaries.Add(summary);
            }
            return new Lobby(Online(), summaries.OrderByDescending(room => room.YourCharacter is not null)
                .ThenBy(room => room.TakenCharacters.Length == room.Capacity).ToArray());
        }
    }

    public RoomSummary CreatePractice(Player owner)
    {
        lock (gate)
        {
            foreach (var previous in rooms.Values.Where(room => room.Practice).ToArray())
                RefreshRoom(previous, owner.Id);
            if (FindRoom(owner.Id) is { } existing)
            {
                if (existing.Practice && RefreshRoom(existing, owner.Id) is { } summary) return summary;
                throw new TableError("Leave your current table before starting practice.");
            }

            var id = Guid.NewGuid().ToString("N");
            var table = new HoldemTable(store, practice: true);
            var room = new Room(id, "Practice with House Bot", owner, table, Practice: true);
            table.Join(owner, HoldemTable.Characters[0]);
            table.Join(new Player(-owner.Id, "House Bot"), HoldemTable.Characters[1]);
            rooms.Add(id, room);
            return RefreshRoom(room, owner.Id)!;
        }
    }

    public RoomSummary Create(Player player, string? character)
    {
        lock (gate)
        {
            if (FindRoom(player.Id) is { } existing)
            {
                var previous = RefreshRoom(existing, player.Id);
                if (previous?.YourCharacter is not null) return previous;
                if (previous is not null) throw new TableError("Your previous hand is still settling.");
            }

            var id = Guid.NewGuid().ToString("N");
            var room = new Room(id, $"{player.Username}'s table", player, new HoldemTable(store));
            room.Table.Join(player, character ?? HoldemTable.Characters[0]);
            rooms.Add(id, room);
            return RefreshRoom(room, player.Id)!;
        }
    }

    public object Join(Player player, string? roomId, string? character)
    {
        lock (gate)
        {
            if (roomId is null || !rooms.TryGetValue(roomId, out var room)
                || room.Practice && room.Owner.Id != player.Id || RefreshRoom(room, player.Id) is null)
                throw new TableError("This room is no longer available. Return to the lobby.", 404);
            if (rooms.Values.Any(other => other != room && other.Table.Contains(player.Id)))
                throw new TableError("You already have a seat at another table.");
            return room.Table.Join(player, character);
        }
    }

    public object View(Player player) => AtRoom(player, table => table.View(player.Id));
    public object Act(Player player, Move move) => AtRoom(player, table => table.Act(player.Id, move));
    public object Controls(Player player, TableControls controls) => AtRoom(player, table => table.SetControls(player.Id, controls));
    public object ReadChat(Player player, long after) => AtRoom(player, table => table.ReadChat(player.Id, after));
    public object WriteChat(Player player, string? text) => AtRoom(player, table => table.WriteChat(player.Id, text));
    public object ReadVoice(Player player, long after) => AtRoom(player, table => table.ReadVoice(player.Id, after));
    public object WriteVoice(Player player, byte[]? samples) => AtRoom(player, table => table.WriteVoice(player.Id, samples));
    public object Leave(Player player)
    {
        lock (gate)
        {
            if (FindRoom(player.Id) is { } room && RefreshRoom(room, player.Id)?.YourCharacter is not null)
            {
                room.Table.Leave(player.Id);
                RefreshRoom(room, player.Id);
            }
            return new { left = true };
        }
    }

    public void RemovePlayer(Player player)
    {
        lock (gate)
        {
            Leave(player);
            seen.Remove(player.Id);
        }
    }

    private object AtRoom(Player player, Func<HoldemTable, object> action)
    {
        lock (gate)
        {
            var room = FindRoom(player.Id)
                ?? throw new TableError("Join the table first.", 404);
            return action(room.Table);
        }
    }

    private Room? FindRoom(long playerId) => rooms.Values.FirstOrDefault(room => room.Table.Contains(playerId));

    private RoomSummary? RefreshRoom(Room room, long playerId)
    {
        var (members, taken, yours) = room.Table.Occupancy(playerId);
        if (members.Length == 0 || room.Practice && !members.Any(member => member.Id == room.Owner.Id))
        {
            rooms.Remove(room.Id);
            return null;
        }
        if (!members.Any(member => member.Id == room.Host.Id)) room.Host = members[0];
        return new RoomSummary(room.Id, room.Name, room.Host.Username, members.Length,
            room.Practice ? 2 : HoldemTable.Characters.Length, taken, yours);
    }

    private sealed record Room(string Id, string Name, Player Owner, HoldemTable Table, bool Practice = false)
    {
        public Player Host { get; set; } = Owner;
    }
}
