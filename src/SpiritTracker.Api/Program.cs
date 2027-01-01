using SpiritTracker.Api.Bots;
using SpiritTracker.Api.Data;
using SpiritTracker.Api.Demo;
using SpiritTracker.Api.Events;
using SpiritTracker.Api.Games;
using SpiritTracker.Api.Stats;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<DbConnectionFactory>();
builder.Services.AddScoped<GameRepository>();
builder.Services.AddScoped<BotRepository>();
builder.Services.AddProblemDetails();

// Events: written to the outbox with each change, relayed to Kafka in the background.
builder.Services.Configure<KafkaOptions>(builder.Configuration.GetSection(KafkaOptions.Section));
builder.Services.AddHostedService<OutboxRelay>();

// Bot lab: runs arrive on bots.events; progress reports on bots.live, kept in memory per replica.
builder.Services.AddHostedService<BotEventConsumer>();
builder.Services.AddSingleton<BotLiveStore>();
builder.Services.AddSingleton<BotLivePublisher>();
builder.Services.AddHostedService<BotLiveFeed>();

// Stats come from the stats service.
var statsUrl = builder.Configuration["StatsService:BaseUrl"] ?? "http://localhost:8081/";
builder.Services.AddHttpClient<StatsClient>(c =>
{
    c.BaseAddress = new Uri(statsUrl.EndsWith('/') ? statsUrl : statsUrl + "/");
    c.Timeout = TimeSpan.FromSeconds(5);
});

// The /demo page's data comes from the load generator service (not set: the demo is off).
var loadGenUrl = builder.Configuration["LoadGen:BaseUrl"];
builder.Services.AddHttpClient<LoadGenClient>(c =>
{
    if (!string.IsNullOrWhiteSpace(loadGenUrl))
        c.BaseAddress = new Uri(loadGenUrl.EndsWith('/') ? loadGenUrl : loadGenUrl + "/");
    c.Timeout = TimeSpan.FromSeconds(5);
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseDefaultFiles();
// Pages, scripts and styles: always revalidate (a cheap 304 when unchanged). Without this,
// Cloudflare caches .js and .css for hours and serves old scripts after a deploy.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var ext = Path.GetExtension(ctx.File.Name);
        if (ext is ".html" or ".js" or ".css")
            ctx.Context.Response.Headers.CacheControl = "no-cache";
    },
});

// Liveness: the process is up. Readiness: the database answers. (Used by k8s probes later.)
app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));
app.MapGet("/readyz", async (DbConnectionFactory db, CancellationToken ct) =>
{
    try
    {
        await using var conn = await db.OpenAsync(ct);
        return Results.Ok(new { status = "ready" });
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapGameEndpoints();
app.MapDemoEndpoints();
app.MapBotEndpoints();
app.MapGet("/api/stats", async (StatsClient stats, ILogger<StatsClient> logger, CancellationToken ct) =>
{
    try
    {
        return Results.Ok(await stats.GetAsync(ct));
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        logger.LogWarning(ex, "Stats service unavailable");
        return Results.Problem("The stats service is unavailable right now.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();

public partial class Program;
