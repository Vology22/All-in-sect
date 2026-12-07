using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

sealed record BrsAward(int? SemesterId, int ExamCount, decimal Score, int WeeklyChips)
{
    public const int MinimumChips = 1_000;
    public const int ChipsPerPercent = 10;

    public static BrsAward Calculate(int? semesterId, IEnumerable<decimal> exams)
    {
        const int examSlots = 3;
        const decimal averageScore = 50;
        var selected = exams.OrderDescending().Take(examSlots).ToArray();
        decimal score = (selected.Sum() + (examSlots - selected.Length) * averageScore) / examSlots;
        int chips = (int)Math.Round(MinimumChips + ChipsPerPercent * score, MidpointRounding.AwayFromZero);
        return new BrsAward(semesterId, selected.Length, score, chips);
    }
}

sealed class BrsClient(HttpClient client)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public async Task<BrsAward> ImportAsync(string? suppliedToken, CancellationToken cancellation)
    {
        var token = suppliedToken?.Trim() ?? "";
        if (token.Length is < 16 or > 256 || !token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
            throw new TableError("Enter the permanent BRS token from your own account.", 400);

        try
        {
            var semesterList = ReadAsync<Dictionary<string, JsonElement>>("semester_list", token, cancellation);
            var currentDisciplines = GetDisciplinesAsync(token, cancellation);
            await Task.WhenAll(semesterList, currentDisciplines);
            var list = await semesterList;
            var current = await currentDisciplines;
            var semesters = list.Values
                .Where(value => value.ValueKind == JsonValueKind.Object)
                .Select(value => value.Deserialize<Semester>(Json))
                .OfType<Semester>()
                .Where(semester => semester.Id > 0 &&
                    (semester.Type is null || string.Equals(semester.Type, "semester", StringComparison.OrdinalIgnoreCase)))
                .DistinctBy(semester => semester.Id)
                .OrderByDescending(semester => semester.Id)
                .ToArray();

            if (semesters.Length == 0)
                throw new TableError("BRS returned no recognized semesters.", 422);

            int currentId = current.Select(item => item.SemesterId).OfType<int>().Where(id => id > 0)
                .DefaultIfEmpty(semesters[0].Id).Max();
            var activeSemester = Array.Find(semesters, semester => semester.Id == currentId);
            bool firstSemester = current.Length == 0
                ? semesters.Length == 1 && activeSemester?.Num == 1
                : current.Any(item => item.SemesterId.GetValueOrDefault(currentId) == currentId
                    && item.GradeNum == 1 && (item.SemesterNum ?? activeSemester?.Num) == 1);
            if (firstSemester) return BrsAward.Calculate(null, []);

            var previous = Array.Find(semesters, semester => semester.Id < currentId);
            if (previous is null)
                throw new TableError("A previous semester could not be found in BRS.", 422);

            var disciplines = await GetDisciplinesAsync(token, cancellation, previous.Id);
            var examCourseScores = disciplines
                .Where(item => !item.Hidden && !item.WasRemoved && !item.IsBonus
                    && (string.Equals(item.Type, "exam", StringComparison.OrdinalIgnoreCase) || item.Type == "Экзамен")
                    && item.Id > 0 && item.SemesterPoints >= 0 && item.SemesterMaximum > 0)
                .GroupBy(item => item.Id)
                .Select(group => group.Max(item => Math.Min(100m, 100m * item.SemesterPoints!.Value / item.SemesterMaximum!.Value)));
            return BrsAward.Calculate(previous.Id, examCourseScores);
        }
        catch (Exception error) when (error is JsonException or HttpRequestException || error is TaskCanceledException && !cancellation.IsCancellationRequested)
        {
            throw new TableError("Could not read BRS data. Try again later.", 502);
        }
    }

    private async Task<Discipline[]> GetDisciplinesAsync(string token, CancellationToken cancellation, int? semester = null)
    {
        var result = await ReadAsync<StudentData>("", token, cancellation, semester);
        var disciplines = result.Disciplines?.OfType<Discipline>().ToArray() ?? throw new JsonException("Missing disciplines.");
        if (semester is int expected && disciplines.Any(item => item.SemesterId is > 0 && item.SemesterId != expected))
            throw new TableError("BRS returned results for a different semester.", 502);
        return disciplines;
    }

    private async Task<T> ReadAsync<T>(string route, string token, CancellationToken cancellation, int? semester = null) where T : class
    {
        var url = $"{route}?token={Uri.EscapeDataString(token)}";
        if (semester is int id) url += $"&SemesterID={id}";
        using var response = await client.GetAsync(url, cancellation);
        var body = await response.Content.ReadAsStringAsync(cancellation);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized ||
            body.Contains("Token is broken", StringComparison.OrdinalIgnoreCase))
            throw new TableError("BRS rejected the token. Check it in your BRS account.", 422);
        response.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<Envelope<T>>(body, Json)?.Response ?? throw new JsonException("Missing BRS response.");
    }

    private sealed record Envelope<T>(T? Response);
    private sealed record Semester(int Id, int? Num, string? Type);
    private sealed record StudentData(Discipline[]? Disciplines);
    private sealed record Discipline(
        int Id,
        string? Type,
        [property: JsonPropertyName("Rate")] int? SemesterPoints,
        [property: JsonPropertyName("MaxCurrentRate")] int? SemesterMaximum,
        int? GradeNum,
        int? SemesterNum,
        int? SemesterId,
        bool Hidden,
        bool WasRemoved,
        bool IsBonus);
}
