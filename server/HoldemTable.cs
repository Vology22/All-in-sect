using System.Security.Cryptography;

sealed class HoldemTable
{
    private const int BigBlind = 10;
    private const int StartingStack = 500;
    private readonly object gate = new();
    private readonly Seat?[] seats = new Seat?[2];
    private readonly List<int> board = [];
    private readonly int[] deck = new int[52];
    private int nextCard, dealer = 1, actor = -1, hand, minRaise;
    private long version;
    private string street = "Waiting", result = "";
    private bool acted, showdown;
    private long deadline;

    public object Join(string? name)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 24 || name.Any(char.IsControl))
            throw new TableError("Enter a name of 1–24 characters.", 400);
        lock (gate)
        {
            UpdateTable();
            int index = Array.IndexOf(seats, null);
            if (index < 0) throw new TableError("Both seats are taken.");
            var seat = new Seat(name);
            seats[index] = seat;
            version++;
            if (seats.All(player => player != null))
            {
                foreach (var player in seats.OfType<Seat>())
                    if (player.Stack == 0) player.Stack = StartingStack;
                StartHand();
            }
            return new { token = seat.Token, table = Snapshot(index) };
        }
    }

    public object View(string token)
    {
        lock (gate)
        {
            UpdateTable();
            return Snapshot(FindSeat(token));
        }
    }

    public object Leave(string token)
    {
        lock (gate)
        {
            UpdateTable();
            RemoveSeat(FindSeat(token));
            return new { left = true };
        }
    }

    public object Act(string token, Move move)
    {
        lock (gate)
        {
            UpdateTable();
            int index = FindSeat(token);
            if (move.Version != version) throw new TableError("The table changed. Try again.");
            if (street == "Result" && move.Kind == "next")
            {
                foreach (var player in seats.OfType<Seat>())
                    if (player.Stack == 0) player.Stack = StartingStack;
                StartHand();
                return Snapshot(index);
            }
            if (actor != index) throw new TableError("It is not your turn.");
            var playerActing = seats[index]!;
            var opponent = seats[1 - index]!;
            int toCall = CallAmount(playerActing, opponent);
            switch (move.Kind)
            {
                case "fold":
                    Finish(1 - index, false, $"{playerActing.Name} folded");
                    break;
                case "check" when toCall == 0:
                case "call" when toCall > 0:
                    Bet(playerActing, toCall);
                    AfterPassiveMove(index);
                    break;
                case "raise":
                case "all-in":
                    int max = MaxRaiseTo(playerActing, opponent);
                    int target = move.Kind == "all-in" ? max : move.Amount;
                    if (move.Kind == "all-in" && max <= opponent.StreetBet && toCall > 0)
                    {
                        Bet(playerActing, toCall);
                        AfterPassiveMove(index);
                        break;
                    }
                    if (max <= opponent.StreetBet || target < MinimumRaiseTo(opponent, max) || target > max)
                        throw new TableError("Bet is outside the allowed range.", 400);
                    int increase = target - opponent.StreetBet;
                    Bet(playerActing, target - playerActing.StreetBet);
                    minRaise = Math.Max(minRaise, increase);
                    acted = true;
                    SetActor(1 - index);
                    break;
                default:
                    throw new TableError("Action unavailable.", 400);
            }
            version++;
            return Snapshot(index);
        }
    }

    private int FindSeat(string token)
    {
        int index = Array.FindIndex(seats, seat => seat?.Token == token);
        if (index < 0) throw new TableError("Join the table first.", 401);
        seats[index]!.LastSeen = Environment.TickCount64;
        return index;
    }

    private void UpdateTable()
    {
        var now = Environment.TickCount64;
        for (var i = 0; i < seats.Length; i++)
            if (seats[i] is { } seat && now - seat.LastSeen >= 90_000) RemoveSeat(i);
        if (actor >= 0 && now >= deadline)
        {
            Finish(1 - actor, false, $"{seats[actor]!.Name} ran out of time");
            version++;
        }
    }

    private void RemoveSeat(int index)
    {
        if (actor >= 0) Finish(1 - index, false, $"{seats[index]!.Name} left");
        else result = $"{seats[index]!.Name} left";
        seats[index] = null;
        if (seats[1 - index] is { } remaining) remaining.Cards = [];
        board.Clear();
        showdown = false;
        street = "Waiting";
        version++;
    }

    private void StartHand()
    {
        var first = seats[0]!;
        var second = seats[1]!;
        for (var i = 0; i < deck.Length; i++) deck[i] = i;
        RandomNumberGenerator.Shuffle(deck.AsSpan());
        nextCard = 0;
        hand++;
        version++;
        dealer = 1 - dealer;
        street = "Preflop";
        result = "";
        showdown = false;
        board.Clear();
        first.Cards = [Draw(), Draw()];
        second.Cards = [Draw(), Draw()];
        minRaise = BigBlind;
        acted = false;
        int effectiveStack = Math.Min(first.Stack, second.Stack);
        Bet(seats[dealer]!, Math.Min(effectiveStack, BigBlind / 2));
        Bet(seats[1 - dealer]!, Math.Min(effectiveStack, BigBlind));
        if (seats[dealer]!.StreetBet == seats[1 - dealer]!.StreetBet && effectiveStack <= BigBlind)
            RunOutBoard();
        else SetActor(dealer);
    }

    private void AfterPassiveMove(int index)
    {
        if (seats.Any(player => player!.Stack == 0)) { RunOutBoard(); return; }
        if (!acted)
        {
            acted = true;
            SetActor(1 - index);
            return;
        }
        if (street == "River") { Reveal(); return; }
        DealStreet();
        foreach (var player in seats.OfType<Seat>()) player.StreetBet = 0;
        acted = false;
        minRaise = BigBlind;
        SetActor(1 - dealer);
    }

    private void DealStreet()
    {
        Draw(); // Burn one card before each postflop street.
        if (board.Count == 0) { board.AddRange([Draw(), Draw(), Draw()]); street = "Flop"; }
        else { board.Add(Draw()); street = board.Count == 4 ? "Turn" : "River"; }
    }

    private void RunOutBoard()
    {
        while (board.Count < 5) DealStreet();
        Reveal();
    }

    private void Reveal()
    {
        int first = HandRank.Best([.. seats[0]!.Cards, .. board]);
        int second = HandRank.Best([.. seats[1]!.Cards, .. board]);
        Finish(first == second ? -1 : first > second ? 0 : 1, true, "Showdown");
    }

    private void Finish(int winner, bool reveal, string reason)
    {
        int pot = seats[0]!.Committed + seats[1]!.Committed;
        if (winner < 0)
        {
            seats[0]!.Stack += pot / 2;
            seats[1]!.Stack += pot / 2;
            seats[1 - dealer]!.Stack += pot % 2;
            result = $"{reason}: split pot ({pot})";
        }
        else
        {
            var winningSeat = seats[winner]!;
            var losingSeat = seats[1 - winner]!;
            int refund = Math.Max(0, winningSeat.Committed - losingSeat.Committed);
            winningSeat.Stack += pot;
            result = $"{reason}: {winningSeat.Name} wins {pot - refund}";
        }
        foreach (var player in seats.OfType<Seat>()) player.Committed = player.StreetBet = 0;
        showdown = reveal;
        street = "Result";
        actor = -1;
    }

    private void SetActor(int index)
    {
        actor = index;
        deadline = Environment.TickCount64 + 35_000;
    }

    private int Draw() => deck[nextCard++];
    private static void Bet(Seat seat, int amount)
    {
        seat.Stack -= amount;
        seat.StreetBet += amount;
        seat.Committed += amount;
    }

    private static int CallAmount(Seat seat, Seat opponent) => Math.Max(0, opponent.StreetBet - seat.StreetBet);
    // Heads-up: cap new bets at what both players can put in this street.
    private static int MaxRaiseTo(Seat seat, Seat opponent) => Math.Min(seat.Stack + seat.StreetBet, opponent.Stack + opponent.StreetBet);
    private int MinimumRaiseTo(Seat opponent, int max) => Math.Min(max, opponent.StreetBet + minRaise);

    private object Snapshot(int index)
    {
        var seat = seats[index]!;
        var opponent = seats[1 - index];
        bool myTurn = actor == index && opponent != null;
        int max = myTurn ? MaxRaiseTo(seat, opponent!) : 0;
        bool canRaise = myTurn && max > opponent!.StreetBet;
        return new
        {
            version, hand, street, result, myTurn, canRaise, seat = index,
            toCall = myTurn ? CallAmount(seat, opponent!) : 0,
            minRaiseTo = canRaise ? MinimumRaiseTo(opponent!, max) : 0,
            maxRaiseTo = canRaise ? max : 0,
            canNext = street == "Result",
            secondsLeft = actor < 0 ? 0 : Math.Max(0, (deadline - Environment.TickCount64 + 999) / 1000),
            pot = seat.Committed + (opponent?.Committed ?? 0),
            name = seat.Name, stack = seat.Stack, bet = seat.StreetBet,
            opponentName = opponent?.Name, opponentStack = opponent?.Stack ?? 0, opponentBet = opponent?.StreetBet ?? 0,
            button = street != "Waiting" && dealer == index,
            cards = seat.Cards.Select(CardName).ToArray(),
            opponentCards = showdown ? opponent!.Cards.Select(CardName).ToArray() : [],
            board = board.Select(CardName).ToArray()
        };
    }

    private static string CardName(int card) => $"{"23456789TJQKA"[card % 13]}{"cdhs"[card / 13]}";

    private sealed class Seat(string name)
    {
        public readonly string Name = name;
        public readonly string Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        public int Stack = StartingStack, StreetBet, Committed;
        public int[] Cards = [];
        public long LastSeen = Environment.TickCount64;
    }
}
