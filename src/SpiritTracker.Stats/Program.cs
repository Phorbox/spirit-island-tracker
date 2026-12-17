using SpiritTracker.Stats;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<StatsDb>();
builder.Services.AddSingleton<GameProjection>();
builder.Services.AddSingleton<StatsQueries>();
builder.Services.Configure<KafkaOptions>(builder.Configuration.GetSection(KafkaOptions.Section));
builder.Services.AddHostedService<GameEventConsumer>();
builder.Services.AddProblemDetails();

var app = builder.Build();
app.UseExceptionHandler();

// The service owns its schema: create it before the consumer starts writing.
await app.Services.GetRequiredService<StatsDb>().EnsureSchemaAsync(CancellationToken.None);

app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));
app.MapGet("/readyz", async (StatsDb db, CancellationToken ct) =>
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

app.MapGet("/stats", (StatsQueries stats, CancellationToken ct) => stats.GetAsync(ct));

app.Run();
