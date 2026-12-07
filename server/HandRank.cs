static class HandRank
{
    public static int Best(int[] cards)
    {
        var best = 0;
        for (var first = 0; first < cards.Length; first++)
        for (var second = first + 1; second < cards.Length; second++)
            best = Math.Max(best, Five(cards.Where((_, i) => i != first && i != second).ToArray()));
        return best;
    }

    public static string Describe(int score)
    {
        const int radix = 15;
        const int categoryFactor = radix * radix * radix * radix * radix;
        var category = score / categoryFactor;
        var first = RankName(score / (categoryFactor / radix) % radix);
        var second = RankName(score / (categoryFactor / (radix * radix)) % radix);
        return category switch
        {
            8 when first == "ace" => "Royal flush",
            8 => $"{Title(first)}-high straight flush",
            7 => $"Four {Plural(first)}",
            6 => $"Full house · {Plural(first)} over {Plural(second)}",
            5 => $"{Title(first)}-high flush",
            4 => $"{Title(first)}-high straight",
            3 => $"Three {Plural(first)}",
            2 => $"Two pair · {Plural(first)} and {Plural(second)}",
            1 => $"Pair of {Plural(first)}",
            _ => $"{Title(first)} high"
        };
    }

    private static string RankName(int rank) => rank switch
    {
        2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six",
        7 => "seven", 8 => "eight", 9 => "nine", 10 => "ten",
        11 => "jack", 12 => "queen", 13 => "king", _ => "ace"
    };

    private static string Title(string rank) => char.ToUpperInvariant(rank[0]) + rank[1..];
    private static string Plural(string rank) => rank == "six" ? "sixes" : rank + "s";

    private static int Five(int[] cards)
    {
        var ranks = cards.Select(card => card % 13 + 2).OrderDescending().ToArray();
        var groups = ranks.GroupBy(rank => rank).OrderByDescending(group => group.Count()).ToArray();
        var byGroup = groups.Select(group => group.Key).ToArray();
        var flush = cards.All(card => card / 13 == cards[0] / 13);
        var straight = groups.Length == 5 && ranks[0] - ranks[4] == 4 ? ranks[0] : 0;
        if (ranks.SequenceEqual(new[] { 14, 5, 4, 3, 2 })) straight = 5;

        if (flush && straight > 0) return Score(8, straight);
        if (groups[0].Count() == 4) return Score(7, byGroup);
        if (groups[0].Count() == 3 && groups[1].Count() == 2) return Score(6, byGroup);
        if (flush) return Score(5, ranks);
        if (straight > 0) return Score(4, straight);
        if (groups[0].Count() == 3) return Score(3, byGroup);
        if (groups[1].Count() == 2) return Score(2, byGroup);
        if (groups[0].Count() == 2) return Score(1, byGroup);
        return Score(0, ranks);
    }

    private static int Score(int category, params int[] ranks)
    {
        var score = category;
        for (var i = 0; i < 5; i++) score = score * 15 + (i < ranks.Length ? ranks[i] : 0);
        return score;
    }
}
