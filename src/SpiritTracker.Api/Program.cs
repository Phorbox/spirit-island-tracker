using SpiritTracker.Api.Data;
using SpiritTracker.Api.Events;
using SpiritTracker.Api.Games;
using SpiritTracker.Api.Stats;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<DbConnectionFactory>();
builder.Services.AddScoped<GameRepository>();
builder.Services.AddScoped<IStatsService, SqlStatsService>();
// Step 2 replaces this with a Kafka producer.
builder.Services.AddSingleton<IGameEventPublisher, LoggingGameEventPublisher>();
builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();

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
app.MapGet("/api/stats", (IStatsService stats, CancellationToken ct) => stats.GetAsync(ct));

app.Run();

public partial class Program;
