using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;

sealed record Player(long Id, string Username);
sealed record PlayerProfile(string Username, int Balance, int? WeeklyChips, double? Score,
    int? SemesterId, int? ExamCount, bool BrsImported, bool AwardedThisWeek, string NextWeek,
    long ServerUnixTime, long NextWeekUnixTime, bool BrsAccessOverride);

sealed partial class PlayerStore : IDisposable
{
    private const int PracticeStack = 500;
    private static readonly TimeSpan MoscowOffset = TimeSpan.FromHours(3);
    private readonly string connectionString;
    private readonly SqliteConnection? practiceDatabase;
    private readonly PasswordHasher<string> passwords = new();
    private readonly string dummyHash;
    private readonly TimeProvider clock;

    public PlayerStore(string? path, TimeProvider clock)
    {
        this.clock = clock;
        var connection = new SqliteConnectionStringBuilder { ForeignKeys = true };
        if (path is null)
        {
            connection.DataSource = "all-in-sect-lan";
            connection.Mode = SqliteOpenMode.Memory;
            connection.Cache = SqliteCacheMode.Shared;
            connection.Pooling = false;
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            connection.DataSource = path;
        }

        connectionString = connection.ToString();
        if (path is null) practiceDatabase = Open();
        dummyHash = passwords.HashPassword("", Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        using var db = Open();
        using var command = Command(db, """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS players (
                id INTEGER PRIMARY KEY,
                email TEXT NOT NULL UNIQUE,
                username TEXT NOT NULL COLLATE NOCASE UNIQUE,
                password_hash TEXT NOT NULL,
                balance INTEGER NOT NULL DEFAULT 0 CHECK (balance >= 0),
                semester_id INTEGER,
                exam_count INTEGER,
                brs_score REAL,
                weekly_chips INTEGER,
                award_period TEXT
            );
            CREATE TABLE IF NOT EXISTS sessions (
                token_hash TEXT PRIMARY KEY,
                player_id INTEGER NOT NULL REFERENCES players(id),
                expires INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS weekly_claims (
                player_id INTEGER NOT NULL REFERENCES players(id),
                week TEXT NOT NULL,
                chips INTEGER NOT NULL,
                PRIMARY KEY (player_id, week)
            );
            CREATE TABLE IF NOT EXISTS brs_access_overrides (
                player_id INTEGER PRIMARY KEY REFERENCES players(id)
            );
            CREATE TABLE IF NOT EXISTS admin_actions (
                id TEXT PRIMARY KEY,
                actor_id INTEGER NOT NULL REFERENCES players(id),
                target_id INTEGER NOT NULL REFERENCES players(id),
                action TEXT NOT NULL,
                created_at INTEGER NOT NULL
            );
            """);
        command.ExecuteNonQuery();
        using var migrate = Command(db, $"""
            UPDATE players SET weekly_chips = {ChipsFromStoredScore}
            WHERE brs_score IS NOT NULL AND COALESCE(weekly_chips, 0) <> {ChipsFromStoredScore}
            """);
        migrate.ExecuteNonQuery();
    }

    public void Dispose() => practiceDatabase?.Dispose();

    public void ValidateRegistration(string? email, string? username, string? password)
    {
        NormalizeEmail(email);
        NormalizeUsername(username);
        if (password is null || password.Length is < 10 or > 128)
            throw new TableError("Use a new game password of 10–128 characters.", 400);
    }

    public string Register(string? email, string? username, string? password, BrsAward award)
    {
        ValidateRegistration(email, username, password);
        var address = NormalizeEmail(email);
        var name = NormalizeUsername(username);
        return CreatePlayer(address, name, passwords.HashPassword(address, password!), 0, award);
    }

    public string RegisterGuest(string? username)
    {
        if (practiceDatabase is null) throw new InvalidOperationException("Guest registration requires LAN mode.");
        return CreatePlayer($"{Guid.NewGuid():N}@invalid", NormalizeUsername(username), "", PracticeStack);
    }

    private string CreatePlayer(string address, string name, string hash, int startingBalance, BrsAward? award = null)
    {
        using var db = Open();
        using var transaction = db.BeginTransaction();
        using var command = Command(db, """
            INSERT INTO players (email, username, password_hash, balance) VALUES ($email, $name, $password, $balance)
            RETURNING id
            """, ("$email", address), ("$name", name), ("$password", hash), ("$balance", startingBalance));
        command.Transaction = transaction;
        long id;
        try { id = (long)command.ExecuteScalar()!; }
        catch (SqliteException error) when (error.SqliteExtendedErrorCode == 2067)
        {
            throw new TableError(practiceDatabase is null ? "Email or username already registered." : "This nickname is already used.");
        }

        if (award is not null)
        {
            var now = MoscowNow();
            WriteAward(db, transaction, id, award, now);
            CreditWeekly(db, transaction, id, now);
        }
        var token = NewSession(db, id, transaction);
        transaction.Commit();
        return token;
    }

    public string Login(string? email, string? password)
    {
        var address = NormalizeEmail(email);
        if (string.IsNullOrEmpty(password) || password.Length > 128)
            throw new TableError("Incorrect email or password.", 401);

        using var db = Open();
        using var command = Command(db, "SELECT id, password_hash FROM players WHERE email = $email", ("$email", address));
        using var reader = command.ExecuteReader();
        var found = reader.Read();
        var hash = found ? reader.GetString(1) : dummyHash;
        var id = found ? reader.GetInt64(0) : 0;
        reader.Close();
        var verification = passwords.VerifyHashedPassword(address, hash, password);
        if (!found || verification == PasswordVerificationResult.Failed)
            throw new TableError("Incorrect email or password.", 401);
        return NewSession(db, id);
    }

    public Player Authenticate(string token)
    {
        if (token.Length != 64) throw new TableError("Sign in first.", 401);
        using var db = Open();
        using var command = Command(db, """
            SELECT p.id, p.username FROM players p JOIN sessions s ON p.id = s.player_id
            WHERE s.token_hash = $token AND s.expires > $now
            """, ("$token", Hash(token)), ("$now", clock.GetUtcNow().ToUnixTimeSeconds()));
        using var reader = command.ExecuteReader();
        if (!reader.Read()) throw new TableError("Sign in again.", 401);
        return new Player(reader.GetInt64(0), reader.GetString(1));
    }

    public void Logout(string token)
    {
        using var db = Open();
        using var command = Command(db, "DELETE FROM sessions WHERE token_hash = $token", ("$token", Hash(token)));
        command.ExecuteNonQuery();
    }

    public void ForgetGuest(long id)
    {
        if (practiceDatabase is null) throw new InvalidOperationException("Guest sign-out requires LAN mode.");
        using var db = Open();
        using var transaction = db.BeginTransaction();
        using var command = Command(db, "DELETE FROM sessions WHERE player_id = $id; UPDATE players SET username = $removed WHERE id = $id;",
            ("$id", id), ("$removed", $"guest_{Guid.NewGuid():N}"));
        command.Transaction = transaction;
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public void SaveAward(long id, BrsAward award)
    {
        var now = MoscowNow();
        using var db = Open();
        using var transaction = db.BeginTransaction();
        WriteAward(db, transaction, id, award, now);
        CreditWeekly(db, transaction, id, now);
        transaction.Commit();
    }

    private static void WriteAward(SqliteConnection db, SqliteTransaction transaction, long id, BrsAward award, DateTimeOffset now)
    {
        using var command = Command(db, """
            UPDATE players SET semester_id = $semester, exam_count = $exams, brs_score = $score,
                weekly_chips = $chips, award_period = $period WHERE id = $id
            """, ("$semester", award.SemesterId), ("$exams", award.ExamCount), ("$score", (double)award.Score),
            ("$chips", award.WeeklyChips), ("$period", AwardPeriod(now)), ("$id", id));
        command.Transaction = transaction;
        command.ExecuteNonQuery();
    }

    public PlayerProfile Profile(Player player)
    {
        var now = MoscowNow();
        if (practiceDatabase is null) CreditWeekly(player.Id, now);
        var week = Week(now);
        var nextWeek = week.AddDays(7);
        long nextWeekUnixTime = new DateTimeOffset(nextWeek.ToDateTime(TimeOnly.MinValue), MoscowOffset).ToUnixTimeSeconds();
        using var db = Open();
        using var command = Command(db, """
            SELECT balance, weekly_chips, brs_score, semester_id, exam_count, award_period,
                EXISTS (SELECT 1 FROM weekly_claims WHERE player_id = $id AND week = $week),
                EXISTS (SELECT 1 FROM brs_access_overrides WHERE player_id = $id)
            FROM players WHERE id = $id
            """, ("$id", player.Id), ("$week", week.ToString("yyyy-MM-dd")));
        using var reader = command.ExecuteReader();
        if (!reader.Read()) throw new TableError("Sign in again.", 401);
        bool hasAward = !reader.IsDBNull(5) && reader.GetString(5) == AwardPeriod(now);
        return new PlayerProfile(player.Username, reader.GetInt32(0), hasAward ? reader.GetInt32(1) : null,
            hasAward ? reader.GetDouble(2) : null, hasAward && !reader.IsDBNull(3) ? reader.GetInt32(3) : null,
            hasAward ? reader.GetInt32(4) : null, hasAward, reader.GetBoolean(6),
            nextWeek.ToString("yyyy-MM-dd"), now.ToUnixTimeSeconds(), nextWeekUnixTime, reader.GetBoolean(7));
    }

    public int CreditWeekly(long? id = null) => CreditWeekly(id, MoscowNow());

    private int CreditWeekly(long? id, DateTimeOffset now)
    {
        using var db = Open();
        using var transaction = db.BeginTransaction();
        int chips = CreditWeekly(db, transaction, id, now);
        transaction.Commit();
        return chips;
    }

    private static int CreditWeekly(SqliteConnection db, SqliteTransaction transaction, long? id, DateTimeOffset now)
    {
        using var command = Command(db, """
            INSERT INTO weekly_claims (player_id, week, chips)
            SELECT id, $week, weekly_chips FROM players
            WHERE ($id IS NULL OR id = $id) AND award_period = $period
                AND weekly_chips >= $minimum AND balance < weekly_chips
            ON CONFLICT (player_id, week) DO NOTHING
            RETURNING player_id, chips
            """, ("$id", id), ("$week", Week(now).ToString("yyyy-MM-dd")), ("$period", AwardPeriod(now)),
            ("$minimum", BrsAward.MinimumChips));
        command.Transaction = transaction;
        var credits = new List<(long PlayerId, int Chips)>();
        using (var rows = command.ExecuteReader())
            while (rows.Read()) credits.Add((rows.GetInt64(0), rows.GetInt32(1)));
        foreach (var credit in credits) ChangeBalance(db, transaction, credit.PlayerId, credit.Chips);
        return id.HasValue && credits.Count > 0 ? credits[0].Chips : 0;
    }

    public int JoiningBalance(Player player)
    {
        if (practiceDatabase is not null) return TableBalance(player.Id);
        var profile = Profile(player);
        if (!profile.BrsImported && !profile.BrsAccessOverride)
            throw new TableError("Import BRS results before joining an online room.", 403);
        return profile.Balance;
    }

    public int TableBalance(long id)
    {
        using var db = Open();
        if (practiceDatabase is not null)
        {
            using var refill = Command(db, "UPDATE players SET balance = $stack WHERE id = $id AND balance = 0",
                ("$id", id), ("$stack", PracticeStack));
            refill.ExecuteNonQuery();
        }

        using var command = Command(db, "SELECT balance FROM players WHERE id = $id", ("$id", id));
        return checked((int)(long)command.ExecuteScalar()!);
    }

    public Dictionary<long, int> Settle(IEnumerable<(long Id, int Delta)> changes)
    {
        using var db = Open();
        using var transaction = db.BeginTransaction();
        var balances = changes.ToDictionary(change => change.Id,
            change => ChangeBalance(db, transaction, change.Id, change.Delta));
        transaction.Commit();
        return balances;
    }

    private static int ChangeBalance(SqliteConnection db, SqliteTransaction transaction, long id, int delta)
    {
        using var command = Command(db, "UPDATE players SET balance = balance + $delta WHERE id = $id RETURNING balance",
            ("$delta", delta), ("$id", id));
        command.Transaction = transaction;
        return checked((int)(long)command.ExecuteScalar()!);
    }

    private string NewSession(SqliteConnection db, long id, SqliteTransaction? transaction = null)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        using var command = Command(db, """
            DELETE FROM sessions WHERE expires <= $now;
            INSERT INTO sessions (token_hash, player_id, expires) VALUES ($token, $id, $expires);
            """, ("$now", clock.GetUtcNow().ToUnixTimeSeconds()), ("$token", Hash(token)), ("$id", id),
            ("$expires", clock.GetUtcNow().AddDays(30).ToUnixTimeSeconds()));
        command.Transaction = transaction;
        command.ExecuteNonQuery();
        return token;
    }

    private DateTimeOffset MoscowNow() => clock.GetUtcNow().ToOffset(MoscowOffset);

    private static DateOnly Week(DateTimeOffset now)
    {
        var day = DateOnly.FromDateTime(now.DateTime);
        return day.AddDays(-((int)day.DayOfWeek + 6) % 7);
    }

    private static string AwardPeriod(DateTimeOffset now)
    {
        return now.Month switch
        {
            >= 9 => $"{now.Year}-autumn",
            1 => $"{now.Year - 1}-autumn",
            _ => $"{now.Year}-spring"
        };
    }

    private static string NormalizeUsername(string? username)
    {
        var name = username?.Trim() ?? "";
        if (name.Length is < 3 or > 24 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            throw new TableError("Username must contain 3–24 letters (A–Z), digits or underscores.", 400);
        return name;
    }

    private static string NormalizeEmail(string? email)
    {
        var address = email?.Trim().ToLowerInvariant();
        if (address is null || address.Length > 254 || !MailAddress.TryCreate(address, out var parsed)
            || parsed.Address != address || parsed.Host != "sfedu.ru")
            throw new TableError("Use your @sfedu.ru email address.", 400);
        return address;
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        db.Open();
        return db;
    }

    private static SqliteCommand Command(SqliteConnection db, string sql, params (string Name, object? Value)[] parameters)
    {
        var command = db.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }
}
