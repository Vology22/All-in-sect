var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 4096);
var app = builder.Build();
var table = new HoldemTable();

app.MapPost("/join", (Join request) => Request(() => table.Join(request.Name)));
app.MapGet("/table", (HttpContext context) => Request(() => table.View(Token(context))));
app.MapPost("/action", (HttpContext context, Move move) => Request(() => table.Act(Token(context), move)));
app.MapPost("/leave", (HttpContext context) => Request(() => table.Leave(Token(context))));
app.Run();

static string Token(HttpContext context)
{
    var header = context.Request.Headers.Authorization.ToString();
    return header.StartsWith("Bearer ", StringComparison.Ordinal) ? header[7..] : "";
}

static IResult Request(Func<object> operation)
{
    try { return Results.Ok(operation()); }
    catch (TableError error) { return Results.Json(new { error = error.Message }, statusCode: error.Status); }
}

record Join(string? Name);
record Move(string? Kind, int Amount, long Version);
sealed class TableError(string message, int status = 409) : Exception(message)
{
    public int Status { get; } = status;
}
