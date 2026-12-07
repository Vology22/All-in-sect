using System.Security.Cryptography;
using System.Text.Json;

sealed partial class HoldemTable(PlayerStore store, bool practice = false)
{
    public static readonly string[] Characters = LoadCharacters();
    private const int BigBlind = 10;
    private const int TurnMs = 35_000;
    private const int RevealMs = 1_500;
    private const int ResultMs = 5_500;
    private readonly object gate = new();
    private readonly Seat?[] seats = new Seat?[Characters.Length];
    private readonly List<int> board = [];
    private readonly int[] deck = new int[52];
    private readonly Queue<TableSound> sounds = new();
    private readonly Dictionary<long, int>? practiceBalances = practice ? new() : null;
    private int dealer = -1, actor = -1, nextCard, hand, price, minRaise, settledPot;
    private long version, deadline, dealAt, revealAt;
    private long soundId;
    private long botTurnAt;
    private string street = "Waiting", result = "";
    private bool revealing;

    private IEnumerable<Seat> Players => seats.OfType<Seat>();
    private IEnumerable<Seat> InHand => Players.Where(seat => seat.InHand);
    private IEnumerable<Seat> Live => InHand.Where(seat => !seat.Folded);
    private bool HandRunning => street is not ("Waiting" or "Result");

    public (Player[] Members, string[] Taken, string? Yours) Occupancy(long playerId)
    {
        lock (gate)
        {
            UpdateTable();
            return (Players.Where(seat => !seat.Departed).Select(seat => seat.Player).ToArray(),
                Players.Select(seat => seat.Character).ToArray(),
                Players.FirstOrDefault(seat => !seat.Departed && seat.Player.Id == playerId)?.Character);
        }
    }

    public bool Contains(long playerId)
    {
        lock (gate)
        {
            UpdateTable();
            return Players.Any(seat => seat.Player.Id == playerId);
        }
    }

    public object Join(Player player, string? character)
    {
        lock (gate)
        {
            UpdateTable();
            var existing = Players.FirstOrDefault(seat => seat.Player.Id == player.Id);
            if (existing is { Departed: true }) throw new TableError("Your previous hand is still settling.");
            int balance = practiceBalances is null ? store.JoiningBalance(player) : PracticeBalance(player.Id);
            if (existing is not null) return Snapshot(FindSeat(player.Id));
            if (!Characters.Contains(character, StringComparer.Ordinal))
                throw new TableError("Choose a character before taking a seat.", 400);
            if (Players.Any(seat => seat.Character == character))
                throw new TableError("That character has already been taken.");
            int index = OpenSeat();
            if (index < 0) throw new TableError("The table is full.");
            if (balance == 0) throw new TableError("You are out of chips for this week.");
            var seat = new Seat(index, player, character!, balance);
            seats[index] = seat;
            RecordSound("player-joined");
            version++;
            ScheduleWaiting();
            return Snapshot(seat);
        }
    }

    public object View(long playerId)
    {
        lock (gate)
        {
            var seat = FindSeat(playerId);
            UpdateTable();
            return Snapshot(seat);
        }
    }

    public object SetControls(long playerId, TableControls controls)
    {
        lock (gate)
        {
            var seat = FindSeat(playerId);
            UpdateTable();
            seat.HideCards = controls.Hide;
            seat.Looking = controls.Looking;
            seat.Yaw = float.IsFinite(controls.Yaw) ? Math.Clamp(controls.Yaw, -112, 112) : 0;
            seat.Pitch = float.IsFinite(controls.Pitch) ? Math.Clamp(controls.Pitch, -44, 49) : 0;
            if (controls.PingMs is > 0 and <= 5000)
            {
                seat.PingMs = controls.PingMs.Value;
                seat.PingAt = Environment.TickCount64;
            }
            return new { applied = true };
        }
    }

    public object Leave(long playerId)
    {
        lock (gate)
        {
            var seat = FindSeat(playerId);
            UpdateTable();
            RemoveSeat(seat);
            return new { left = true };
        }
    }

    public object Act(long playerId, Move move)
    {
        lock (gate)
        {
            var seat = FindSeat(playerId);
            UpdateTable();
            if (move.Version != version) throw new TableError("The table changed. Try again.");
            if (actor != seat.Index) throw new TableError("It is not your turn.");

            ApplyMove(seat, move.Kind, move.Amount);
            return Snapshot(seat);
        }
    }

    private void ApplyMove(Seat seat, string? kind, int amount)
    {
        int call = ToCall(seat);
        switch (kind)
        {
            case "fold":
                seat.Folded = true;
                RecordSound("fold");
                break;
            case "check" when call == 0:
                RecordSound("check");
                break;
            case "call" when call > 0:
                Bet(seat, call);
                break;
            case "all-in" when seat.Available <= price && call > 0:
                Bet(seat, call);
                break;
            case "raise":
            case "all-in":
                Raise(seat, kind == "all-in" ? seat.Available : amount);
                RecordSound("raise");
                break;
            default:
                throw new TableError("Action unavailable.", 400);
        }

        seat.Pending = false;
        seat.LastActedAt = price;
        Advance(seat.Index, false);
        version++;
    }

    private void Raise(Seat seat, int target)
    {
        if (!CanRaise(seat) || target <= price || target < MinimumRaise(seat) || target > seat.Available)
            throw new TableError("Bet is outside the allowed range.", 400);
        var increase = target - price;
        price = target;
        if (increase >= minRaise) minRaise = increase;
        Bet(seat, target - seat.StreetBet);
        foreach (var other in Live.Where(other => other.Index != seat.Index && other.Stack > 0 && other.StreetBet < price))
            other.Pending = true;
    }

    private Seat FindSeat(long playerId)
    {
        var seat = Players.FirstOrDefault(seat => seat.Player.Id == playerId && !seat.Departed)
            ?? throw new TableError("Join the table first.", 404);
        seat.LastSeen = Environment.TickCount64;
        return seat;
    }

    private void UpdateTable()
    {
        long now = Environment.TickCount64;
        foreach (var seat in Players.Where(seat => !seat.IsBot && !seat.Departed && now - seat.LastSeen >= 90_000).ToArray())
            RemoveSeat(seat);

        if (actor >= 0 && seats[actor] is { IsBot: true } bot && now >= botTurnAt)
            PlayBotTurn(bot);
        else if (actor >= 0 && now >= deadline)
        {
            var seat = seats[actor]!;
            seat.Folded = true;
            RecordSound("fold");
            seat.Pending = false;
            Advance(actor, false);
            version++;
        }

        if (revealing && now >= revealAt)
        {
            foreach (var seat in Live) seat.ExposeCards = !seat.HideCards;
            revealing = false;
        }

        if (dealAt != 0 && now >= dealAt && !HandRunning)
        {
            dealAt = 0;
            if (!StartHand())
            {
                street = "Waiting";
                result = "";
                board.Clear();
                settledPot = 0;
                foreach (var seat in Players) seat.ClearCards();
                version++;
            }
        }
        ScheduleWaiting();
    }

    private void ScheduleWaiting()
    {
        if (street != "Waiting") return;
        if (Players.Count(seat => !seat.Departed && seat.Stack > 0) < 2)
        {
            dealAt = 0;
            return;
        }
        if (dealAt == 0)
            dealAt = Environment.TickCount64 + (Players.Count() == seats.Length ? 0 : 1_800);
    }

    private void RemoveSeat(Seat seat)
    {
        RecordSound("player-left");
        if (!HandRunning || !seat.InHand)
            seats[seat.Index] = null;
        else
        {
            seat.Departed = seat.Folded = true;
            seat.Pending = false;
            Advance(seat.Index, actor != seat.Index);
        }
        version++;
        ScheduleWaiting();
    }

    private bool StartHand()
    {
        var ready = Players.Where(seat => !seat.Departed).ToArray();
        foreach (var seat in ready)
            seat.Stack = practiceBalances is null ? store.TableBalance(seat.Player.Id) : PracticeBalance(seat.Player.Id);
        if (ready.Count(seat => seat.Stack > 0) < 2) return false;

        for (int i = 0; i < deck.Length; i++) deck[i] = i;
        RandomNumberGenerator.Shuffle(deck.AsSpan());
        nextCard = 0;
        board.Clear();
        result = "";
        settledPot = 0;
        street = "Preflop";
        hand++;
        version++;

        foreach (var seat in ready)
        {
            seat.ClearCards();
            seat.InHand = seat.Stack > 0;
            seat.Pending = seat.InHand;
        }
        dealer = Next(dealer, seat => seat.InHand)!.Index;
        var order = InHand.OrderBy(RoundOrder).ToArray();
        foreach (var seat in order) seat.Cards = [Draw(), -1];
        foreach (var seat in order) seat.Cards[1] = Draw();

        var small = order.Length == 2 ? seats[dealer]! : order[0];
        var big = Next(small.Index, seat => seat.InHand)!;
        Bet(small, Math.Min(BigBlind / 2, small.Stack));
        Bet(big, Math.Min(BigBlind, big.Stack));
        price = Math.Max(small.StreetBet, big.StreetBet);
        minRaise = BigBlind;
        Advance(big.Index, false);
        return true;
    }

    private void Advance(int index, bool preserveActor)
    {
        var live = Live.ToArray();
        if (live.Length <= 1)
        {
            Finish(false);
            return;
        }

        var able = live.Where(seat => seat.Stack > 0).ToArray();
        if (able.Length == 0 || able.Length == 1 && ToCall(able[0]) == 0)
        {
            while (board.Count < 5) DealStreet();
            Finish(true);
            return;
        }

        if (preserveActor && actor >= 0 && seats[actor] is { Pending: true, Folded: false })
            return;

        if (Next(index, seat => seat.InHand && !seat.Folded && seat.Stack > 0 && seat.Pending) is { } next)
        {
            StartTurn(next.Index);
            return;
        }

        if (street == "River")
        {
            Finish(true);
            return;
        }
        DealStreet();
        price = 0;
        minRaise = BigBlind;
        foreach (var seat in InHand)
        {
            seat.StreetBet = 0;
            seat.LastActedAt = -1;
            seat.Pending = !seat.Folded && seat.Stack > 0;
        }
        StartTurn(Next(dealer, seat => seat.Pending)!.Index);
    }

    private void Finish(bool showdown)
    {
        var players = InHand.ToArray();
        var live = players.Where(seat => !seat.Folded).ToArray();
        var scores = live.ToDictionary(seat => seat.Index,
            seat => showdown ? HandRank.Best([.. seat.Cards, .. board]) : 0);
        var awards = new int[seats.Length];
        var refunds = new int[seats.Length];
        int previous = 0;

        foreach (int level in players.Select(seat => seat.Committed).Where(chips => chips > 0).Distinct().Order())
        {
            var contributors = players.Where(seat => seat.Committed >= level).ToArray();
            int increment = level - previous;
            previous = level;
            var eligible = live.Where(seat => seat.Committed >= level).ToArray();
            if (contributors.Length == 1 || eligible.Length == 0)
            {
                foreach (var seat in contributors) refunds[seat.Index] += increment;
                continue;
            }

            int amount = increment * contributors.Length;
            int best = eligible.Max(seat => scores[seat.Index]);
            var winners = eligible.Where(seat => scores[seat.Index] == best).OrderBy(RoundOrder).ToArray();
            for (int i = 0; i < winners.Length; i++)
                awards[winners[i].Index] += amount / winners.Length + (i < amount % winners.Length ? 1 : 0);
        }

        var changes = players.Select(seat =>
            (Id: seat.Player.Id, Delta: awards[seat.Index] + refunds[seat.Index] - seat.Committed));
        var settled = practiceBalances is null ? store.Settle(changes) : SettlePractice(changes);
        RecordSound("hand-end");
        settledPot = awards.Sum();
        foreach (var seat in players)
        {
            seat.Stack = settled[seat.Player.Id];
            seat.Won = awards[seat.Index];
            if (seat.Won > 0 || !showdown && live.Length == 1 && live[0] == seat)
                seat.HandsWon++;
            if (showdown && scores.TryGetValue(seat.Index, out int score))
            {
                seat.BestRank = Math.Max(seat.BestRank, score);
                seat.Combination = HandRank.Describe(score);
            }
            else seat.Combination = "";
            seat.Committed = seat.StreetBet = 0;
            seat.ExposeCards = false;
        }

        var payouts = live.Where(seat => seat.Won > 0).OrderByDescending(seat => seat.Won).ToArray();
        result = payouts.Length > 0
            ? string.Join("\n", payouts.Select(seat => $"{seat.Name} · +{seat.Won:N0} chips · "
                + (showdown ? seat.Combination : "others folded")))
            : live.Length == 1 ? $"{live[0].Name} wins by fold" : "Hand ended · no contested pot";
        foreach (var seat in players.Where(seat => seat.Departed)) seats[seat.Index] = null;
        actor = -1;
        street = "Result";
        revealing = showdown;
        revealAt = Environment.TickCount64 + RevealMs;
        dealAt = Environment.TickCount64 + ResultMs;
    }

    private Seat? Next(int index, Func<Seat, bool> condition)
    {
        for (int offset = 1; offset <= seats.Length; offset++)
        {
            if (seats[(index + offset) % seats.Length] is { } seat && condition(seat))
                return seat;
        }
        return null;
    }

    private int OpenSeat()
    {
        var occupied = Players.Select(seat => seat.Index).ToArray();
        return Enumerable.Range(0, seats.Length).Where(index => seats[index] is null)
            .OrderByDescending(index => occupied.Select(other =>
            {
                int gap = Math.Abs(index - other);
                return Math.Min(gap, seats.Length - gap);
            }).DefaultIfEmpty(seats.Length).Min())
            .FirstOrDefault(-1);
    }

    private int RoundOrder(Seat seat) => (seat.Index - dealer - 1 + seats.Length) % seats.Length;

    private void DealStreet()
    {
        Draw();
        if (board.Count == 0)
        {
            board.AddRange([Draw(), Draw(), Draw()]);
            street = "Flop";
        }
        else
        {
            board.Add(Draw());
            street = board.Count == 4 ? "Turn" : "River";
        }
    }

    private void StartTurn(int index)
    {
        actor = index;
        var now = Environment.TickCount64;
        deadline = now + TurnMs;
        if (seats[index]?.IsBot == true) botTurnAt = now + Random.Shared.Next(650, 1400);
    }

    private int Draw() => deck[nextCard++];

    private static void Bet(Seat seat, int amount)
    {
        seat.Stack -= amount;
        seat.StreetBet += amount;
        seat.Committed += amount;
    }

    private int ToCall(Seat seat) => Math.Min(seat.Stack, Math.Max(0, price - seat.StreetBet));

    private bool CanRaise(Seat seat) => seat.Available > price
        && (seat.LastActedAt < 0 || price - seat.LastActedAt >= minRaise)
        && Live.Any(other => other.Index != seat.Index && other.Stack > 0);

    private int MinimumRaise(Seat seat) => Math.Min(seat.Available, price + minRaise);

    private object Snapshot(Seat seat)
    {
        bool myTurn = actor == seat.Index;
        bool canRaise = myTurn && CanRaise(seat);
        long now = Environment.TickCount64;
        return new
        {
            version, hand, street, result, practice = practiceBalances is not null, myTurn, canRaise, seat = seat.Index, actor, dealer,
            toCall = myTurn ? ToCall(seat) : 0,
            minRaiseTo = canRaise ? MinimumRaise(seat) : 0,
            maxRaiseTo = canRaise ? seat.Available : 0,
            secondsLeft = actor < 0 ? 0 : Seconds(deadline - now),
            nextHandIn = Seconds(dealAt - now),
            pot = street == "Result" ? settledPot : InHand.Sum(player => player.Committed),
            name = seat.Name, stack = seat.Stack, bet = seat.StreetBet,
            cards = seat.InHand && !seat.Folded ? seat.Cards.Select(CardName).ToArray() : [],
            board = board.Select(CardName).ToArray(),
            sounds = sounds.ToArray(),
            players = Players.Where(player => !player.Departed).Select(player => new
            {
                index = player.Index, player.Character, name = player.Name, player.Stack, bet = player.StreetBet,
                hasCards = player.InHand && !player.Folded, player.Folded, player.Combination, player.Won,
                looking = HandRunning && player.InHand && !player.Folded && player.Looking,
                player.Yaw, player.Pitch,
                player.HandsWon,
                pingMs = now - player.PingAt < 6_000 && player.PingMs > 0 ? (int?)player.PingMs : null,
                bestHand = player.BestRank > 0 ? HandRank.Describe(player.BestRank) : null,
                shownCards = player.ExposeCards ? player.Cards.Select(CardName).ToArray() : []
            }).ToArray()
        };
    }

    private void RecordSound(string kind)
    {
        sounds.Enqueue(new TableSound(++soundId, kind));
        if (sounds.Count > 16) sounds.Dequeue();
    }

    private sealed record TableSound(long Id, string Kind);

    private static int Seconds(long time) => (int)Math.Max(0, (time + 999) / 1000);

    private static string CardName(int card) => $"{"23456789TJQKA"[card % 13]}{"cdhs"[card / 13]}";

    private static string[] LoadCharacters()
    {
        using var stream = typeof(HoldemTable).Assembly.GetManifestResourceStream("AllInSect.PokerCharacters")
            ?? throw new InvalidOperationException("The poker character roster is missing.");
        using var json = JsonDocument.Parse(stream);
        return json.RootElement.GetProperty("characters").EnumerateArray()
            .Select(character => character.GetProperty("id").GetString()!).ToArray();
    }

    private sealed class Seat(int index, Player player, string character, int balance)
    {
        public readonly int Index = index;
        public readonly Player Player = player;
        public readonly string Character = character;
        public string Name => Player.Username;
        public bool IsBot => Player.Id < 0;
        public int Stack = balance, StreetBet, Committed, LastActedAt = -1, Won;
        public int Available => Stack + StreetBet;
        public string Combination = "";
        public int HandsWon, BestRank, PingMs;
        public long PingAt;
        public float Yaw, Pitch;
        public long NextChatAt, NextVoiceAt;
        public int[] Cards = [];
        public bool InHand, Pending, Folded, Departed, HideCards, Looking, ExposeCards;
        public long LastSeen = Environment.TickCount64;

        public void ClearCards()
        {
            InHand = Pending = Folded = ExposeCards = false;
            Cards = [];
            LastActedAt = -1;
            StreetBet = Committed = Won = 0;
            Combination = "";
        }
    }
}
