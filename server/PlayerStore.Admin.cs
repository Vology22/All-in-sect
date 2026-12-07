using System.Text.Json;
using Microsoft.Data.Sqlite;

sealed record AdminPlayer(string Username, int Balance, bool BrsImported, bool BrsAccessOverride, int? WeeklyChips);

sealed partial class PlayerStore
{
    private const int MillionChips = 1_000_000;
    private static readonly string ChipsFromStoredScore =
        $"CAST(ROUND({BrsAward.MinimumChips} + {BrsAward.ChipsPerPercent} * brs_score) AS INTEGER)";

    public Player FindPlayer(string username)
    {
        using var db = Open();
        using var command = Command(db, "SELECT id, username FROM players WHERE username = $name",
            ("$name", NormalizeUsername(username)));
        using var row = command.ExecuteReader();
        if (!row.Read()) throw new TableError("Player not found.", 404);
        return new Player(row.GetInt64(0), row.GetString(1));
    }

    public AdminPlayer[] OnlinePlayers(long[] playerIds)
    {
        using var db = Open();
        using var command = AdminPlayersQuery(db, "id IN (SELECT value FROM json_each($ids)) ORDER BY username",
            ("$ids", JsonSerializer.Serialize(playerIds)));
        using var rows = command.ExecuteReader();
        var players = new List<AdminPlayer>();
        while (rows.Read()) players.Add(ReadAdminPlayer(rows));
        return players.ToArray();
    }

    public AdminPlayer ApplyAdminAction(Player actor, Player target, string action, Guid requestId)
    {
        var now = MoscowNow();
        using var db = Open();
        using var transaction = db.BeginTransaction();
        using var register = Command(db, """
            INSERT INTO admin_actions (id, actor_id, target_id, action, created_at)
            VALUES ($request, $actor, $id, $action, $now) ON CONFLICT (id) DO NOTHING
            """, ("$request", requestId.ToString("N")), ("$actor", actor.Id), ("$id", target.Id),
            ("$action", action), ("$now", now.ToUnixTimeSeconds()));
        register.Transaction = transaction;
        if (register.ExecuteNonQuery() != 0)
        {
            switch (action)
            {
                case "clear":
                    ExecuteAdminSql(db, transaction, "UPDATE players SET balance = 0 WHERE id = $id", ("$id", target.Id));
                    ExecuteAdminSql(db, transaction, """
                        INSERT INTO weekly_claims (player_id, week, chips) VALUES ($id, $week, 0)
                        ON CONFLICT (player_id, week) DO NOTHING
                        """, ("$id", target.Id), ("$week", Week(now).ToString("yyyy-MM-dd")));
                    break;
                case "grant":
                    if (ExecuteAdminSql(db, transaction, """
                        UPDATE players SET balance = balance + $amount WHERE id = $id AND balance <= $limit
                        """, ("$id", target.Id), ("$amount", MillionChips), ("$limit", int.MaxValue - MillionChips)) == 0)
                        throw new TableError("This grant would exceed the balance limit.");
                    break;
                case "allow":
                    ExecuteAdminSql(db, transaction, """
                        INSERT INTO brs_access_overrides (player_id) VALUES ($id) ON CONFLICT DO NOTHING
                        """, ("$id", target.Id));
                    break;
                case "recalculate":
                    if (ExecuteAdminSql(db, transaction, $"""
                        UPDATE players SET weekly_chips = {ChipsFromStoredScore}
                        WHERE id = $id AND brs_score IS NOT NULL AND award_period = $period
                        """, ("$id", target.Id), ("$period", AwardPeriod(now))) == 0)
                        throw new TableError("This player needs a BRS import for the current term.");
                    CreditWeekly(db, transaction, target.Id, now);
                    break;
                default:
                    throw new TableError("Unknown admin action.", 400);
            }
        }
        else
        {
            using var previous = Command(db, """
                SELECT 1 FROM admin_actions WHERE id = $request AND actor_id = $actor AND target_id = $id AND action = $action
                """, ("$request", requestId.ToString("N")), ("$actor", actor.Id), ("$id", target.Id), ("$action", action));
            previous.Transaction = transaction;
            if (previous.ExecuteScalar() is null) throw new TableError("This action ID was already used.");
        }

        using var summary = AdminPlayersQuery(db, "id = $id", ("$id", target.Id));
        summary.Transaction = transaction;
        AdminPlayer updated;
        using (var row = summary.ExecuteReader())
        {
            if (!row.Read()) throw new TableError("Player not found.", 404);
            updated = ReadAdminPlayer(row);
        }
        transaction.Commit();
        return updated;
    }

    private SqliteCommand AdminPlayersQuery(SqliteConnection db, string filter, (string, object?) parameter) =>
        Command(db, $"""
            SELECT username, balance, award_period = $period,
                EXISTS (SELECT 1 FROM brs_access_overrides WHERE player_id = players.id),
                CASE WHEN award_period = $period THEN weekly_chips END
            FROM players WHERE {filter}
            """, ("$period", AwardPeriod(MoscowNow())), parameter);

    private static AdminPlayer ReadAdminPlayer(SqliteDataReader row) => new(row.GetString(0), row.GetInt32(1),
        !row.IsDBNull(2) && row.GetBoolean(2), row.GetBoolean(3), row.IsDBNull(4) ? null : row.GetInt32(4));

    private static int ExecuteAdminSql(SqliteConnection db, SqliteTransaction transaction, string sql,
        params (string Name, object? Value)[] parameters)
    {
        using var command = Command(db, sql, parameters);
        command.Transaction = transaction;
        return command.ExecuteNonQuery();
    }
}
