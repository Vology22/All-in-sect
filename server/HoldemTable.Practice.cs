sealed partial class HoldemTable
{
    private const int PracticeBuyIn = 500;

    private int PracticeBalance(long playerId)
    {
        var balances = practiceBalances!;
        int balance = balances.GetValueOrDefault(playerId);
        if (balance == 0) balances[playerId] = balance = PracticeBuyIn;
        return balance;
    }

    private Dictionary<long, int> SettlePractice(IEnumerable<(long Id, int Delta)> changes)
    {
        var settled = new Dictionary<long, int>();
        foreach (var (id, delta) in changes)
            settled[id] = practiceBalances![id] += delta;
        return settled;
    }

    private void PlayBotTurn(Seat bot)
    {
        int call = ToCall(bot);
        int first = bot.Cards[0] % 13, second = bot.Cards[1] % 13;
        bool strong = first == second || Math.Min(first, second) >= 9
            || board.Any(card => card % 13 == first || card % 13 == second);
        int roll = Random.Shared.Next(100);
        if (CanRaise(bot) && roll < (strong ? 35 : 12))
            ApplyMove(bot, "raise", MinimumRaise(bot));
        else if (call > BigBlind && !strong && roll >= (call >= bot.Stack / 3 ? 55 : 82))
            ApplyMove(bot, "fold", 0);
        else
            ApplyMove(bot, call == 0 ? "check" : "call", 0);
    }
}
