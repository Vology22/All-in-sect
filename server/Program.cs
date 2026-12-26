using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;

bool lanMode = args.Contains("--lan", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(argument => argument != "--lan").ToArray());
if (lanMode)
{
    builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
    if (builder.Configuration["urls"] is null)
        builder.WebHost.UseUrls("http://127.0.0.1:7777");
}
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 4096);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull);
builder.Services.AddSingleton(services => new PlayerStore(
    lanMode ? null : builder.Configuration["ALLINSECT_DB_PATH"] ?? Path.Combine(builder.Environment.ContentRootPath, "data", "all-in-sect.db"),
    services.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<PokerRooms>();
if (!lanMode) builder.Services.AddHostedService<WeeklyBrsCredits>();
builder.Services.AddHttpClient<BrsClient>(client =>
{
    client.BaseAddress = new Uri("https://grade.sfedu.ru/api/v1/student/");
    client.Timeout = TimeSpan.FromSeconds(12);
    client.MaxResponseContentBufferSize = 2 * 1024 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseCookies = false,
    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
}).RemoveAllLoggers();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetTokenBucketLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "",
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = 240,
                TokensPerPeriod = 120,
                ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy("brs", context => RateLimitPartition.GetFixedWindowLimiter(
        BrsRateLimitKey(context),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 6, Window = TimeSpan.FromMinutes(5) }));
    options.AddPolicy("admin", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
var store = app.Services.GetRequiredService<PlayerStore>();
var rooms = app.Services.GetRequiredService<PokerRooms>();
if (!lanMode)
{
    app.UseForwardedHeaders(new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
    });
}
app.UseRateLimiter();

if (lanMode)
{
    app.Use(async (context, next) =>
    {
        if (!IsLanPeer(context.Connection.RemoteIpAddress))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        await next(context);
    });
    app.MapGet("/lan/status", () => new { lan = true, instanceId = builder.Configuration["LanInstanceId"] ?? "" });
    app.MapPost("/lan/session", (Guest input) => Result(() => new { token = store.RegisterGuest(input.Username) }))
        .RequireRateLimiting("auth");
}
else
{
    var auth = app.MapGroup("/auth").RequireRateLimiting("auth");
    auth.MapPost("/register", async (HttpContext context, Registration input, BrsClient brs) =>
    {
        try
        {
            store.ValidateRegistration(input.Email, input.Username, input.Password);
            var award = await brs.ImportAsync(input.BrsToken, context.RequestAborted);
            return Results.Ok(new { token = store.Register(input.Email, input.Username, input.Password, award) });
        }
        catch (TableError error) { return Error(error); }
    });
    auth.MapPost("/login", (Login input) => Result(() => new { token = store.Login(input.Email, input.Password) }));
    app.MapPost("/brs/import", async (HttpContext context, BrsInput input, BrsClient brs) =>
    {
        try
        {
            var player = Authenticate(context);
            var award = await brs.ImportAsync(input.Token, context.RequestAborted);
            store.SaveAward(player.Id, award);
            return Results.Ok(store.Profile(player));
        }
        catch (TableError error) { return Error(error); }
    }).RequireRateLimiting("brs");
    app.MapPost("/chips/claim", (HttpContext context) => WithPlayer(context, player => new
    {
        chips = store.CreditWeekly(player.Id),
        profile = store.Profile(player)
    }));

    var adminKey = new AdminKey(builder.Configuration["ALLINSECT_ADMIN_KEY_HASH"]);
    if (adminKey.Enabled)
    {
        var admin = app.MapGroup("/admin").RequireRateLimiting("admin");
        admin.MapGet("", (HttpContext context) => AdminResult(context, actor => new
        {
            username = actor.Username,
            players = store.OnlinePlayers(rooms.OnlinePlayerIds())
        }));
        admin.MapPost("", (HttpContext context, AdminInput input) => AdminResult(context, actor =>
        {
            if (input.RequestId == Guid.Empty || string.IsNullOrEmpty(input.Action))
                throw new TableError("Supply the admin action and request ID.", 400);
            var target = string.IsNullOrWhiteSpace(input.Username) ? actor : store.FindPlayer(input.Username);
            var updated = rooms.ApplyAdminAction(actor, target, input.Action, input.RequestId);
            return new
            {
                username = actor.Username,
                target = updated,
                players = store.OnlinePlayers(rooms.OnlinePlayerIds())
            };
        }));
        admin.MapPost("/practice", (HttpContext context) => AdminResult(context, rooms.CreatePractice));

        IResult AdminResult(HttpContext context, Func<Player, object> operation) => Result(() =>
        {
            if ((!context.Request.IsHttps && (context.Connection.RemoteIpAddress is not { } address || !IPAddress.IsLoopback(address)))
                || !adminKey.IsValid(context.Request.Headers["X-Game-Admin-Key"].ToString()))
                throw new TableError("Admin key required.", 403);
            return operation(Authenticate(context));
        });
    }
}

app.MapPost("/auth/logout", (HttpContext context) => WithPlayer(context, player =>
{
    if (lanMode)
    {
        rooms.RemovePlayer(player);
        store.ForgetGuest(player.Id);
    }
    else store.Logout(Token(context));
    return new { loggedOut = true };
}));

app.MapGet("/me", (HttpContext context) => WithPlayer(context, store.Profile));

app.MapGet("/online", () => new { online = rooms.Online() });
app.MapGet("/rooms", (HttpContext context) => WithPlayer(context, player => rooms.List(player.Id)));
app.MapPost("/rooms", (HttpContext context, CreateRoom? input) => WithPlayer(context, player => rooms.Create(player, input?.Character)));
app.MapPost("/join", (HttpContext context, Join input) => WithPlayer(context, player => rooms.Join(player, input.RoomId, input.Character)));
app.MapGet("/table", (HttpContext context) => WithPlayer(context, rooms.View));
app.MapPost("/action", (HttpContext context, Move move) => WithPlayer(context, player => rooms.Act(player, move)));
app.MapPost("/table/controls", (HttpContext context, TableControls input) => WithPlayer(context, player => rooms.Controls(player, input)));
app.MapGet("/table/chat", (HttpContext context, long? after) => WithPlayer(context, player => rooms.ReadChat(player, after ?? 0)));
app.MapPost("/table/chat", (HttpContext context, ChatInput input) => WithPlayer(context, player => rooms.WriteChat(player, input.Text)));
app.MapGet("/table/voice", (HttpContext context, long? after) => WithPlayer(context, player => rooms.ReadVoice(player, after ?? 0)));
app.MapPost("/table/voice", (HttpContext context, VoiceInput input) => WithPlayer(context, player => rooms.WriteVoice(player, input.Samples)))
    .WithMetadata(new RequestSizeLimitAttribute(16 * 1024));
app.MapPost("/leave", (HttpContext context) => WithPlayer(context, rooms.Leave));
using var parent = lanMode ? WatchParent(builder.Configuration.GetValue<int>("LanParentPid"), app.Lifetime) : null;
if (!app.Lifetime.ApplicationStopping.IsCancellationRequested)
    app.Run();

static Process? WatchParent(int processId, IHostApplicationLifetime lifetime)
{
    if (processId <= 0) return null;
    try
    {
        var process = Process.GetProcessById(processId);
        process.Exited += (_, _) => lifetime.StopApplication();
        process.EnableRaisingEvents = true;
        if (process.HasExited) lifetime.StopApplication();
        return process;
    }
    catch (ArgumentException)
    {
        lifetime.StopApplication();
        return null;
    }
}

static bool IsLanPeer(IPAddress? address)
{
    if (address is null) return false;
    if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
    if (IPAddress.IsLoopback(address)) return true;
    var parts = address.GetAddressBytes();
    return parts.Length == 4 && (parts[0] == 10
        || parts[0] == 172 && parts[1] is >= 16 and <= 31
        || parts[0] == 192 && parts[1] == 168
        || parts[0] == 169 && parts[1] == 254);
}

Player Authenticate(HttpContext context)
{
    var player = store.Authenticate(Token(context));
    rooms.Seen(player.Id);
    return player;
}

IResult WithPlayer(HttpContext context, Func<Player, object> operation) =>
    Result(() => operation(Authenticate(context)));

static string Token(HttpContext context)
{
    var header = context.Request.Headers.Authorization.ToString();
    return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..] : "";
}

static string BrsRateLimitKey(HttpContext context)
{
    var token = Token(context);
    return token.Length == 64
        ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)))
        : context.Connection.RemoteIpAddress?.ToString() ?? "";
}

static IResult Result(Func<object> operation)
{
    try { return Results.Ok(operation()); }
    catch (TableError error) { return Error(error); }
}

static IResult Error(TableError error) => Results.Json(new { error = error.Message }, statusCode: error.Status);

record Guest(string? Username);
record Registration(string? Email, string? Username, string? Password, string? BrsToken);
record CreateRoom(string? Character);
record Login(string? Email, string? Password);
record BrsInput(string? Token);
record AdminInput(string? Action, string? Username, Guid RequestId);
record Join(string? RoomId, string? Character);
record TableControls(bool Hide, bool Looking, float Yaw, float Pitch, int? PingMs);
record ChatInput(string? Text);
record VoiceInput(byte[]? Samples);
record Move(string? Kind, int Amount, long Version);
sealed class TableError(string message, int status = 409) : Exception(message)
{
    public int Status { get; } = status;
}
