using System.Text.Json;
using SpiritTracker.Api.Games;
using SpiritTracker.Contracts;

namespace SpiritTracker.Api.Bots;

/// <summary>
/// Bot games, separate from real plays: anyone can read them (the /bots page), and uploading
/// a run or reporting progress needs the write key, like logging a game.
/// </summary>
public static class BotEndpoints
{
    public static IEndpointRouteBuilder MapBotEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/bots", () => Results.Redirect("/bots.html")).ExcludeFromDescription();

        var bots = app.MapGroup("/api/bots");

        bots.MapGet("/summary", (BotRepository repo, CancellationToken ct, int runs = 100) =>
            repo.GetSummaryAsync(Math.Clamp(runs, 1, 500), ct));

        bots.MapGet("/runs/{id:int}", async (int id, BotRepository repo, CancellationToken ct, int games = 200) =>
            await repo.GetRunAsync(id, Math.Clamp(games, 1, BotRunValidator.MaxGamesPerRun), ct) is { } run
                ? Results.Ok(run)
                : Results.NotFound());

        // A run by the key its upload returned: 404 until its first game has been applied.
        bots.MapGet("/runs/key/{runKey}", async (string runKey, BotRepository repo, CancellationToken ct, int games = 200) =>
            BotLiveValidator.Key().IsMatch(runKey) && await repo.FindRunIdAsync(runKey, ct) is { } id
                && await repo.GetRunAsync(id, Math.Clamp(games, 1, BotRunValidator.MaxGamesPerRun), ct) is { } run
                ? Results.Ok(run)
                : Results.NotFound());

        // Accepted, not created: the games go to bots.events through the outbox and reach the
        // Bot lab's tables a moment later (even if Kafka is down now).
        bots.MapPost("/runs", async (BotRunUpload upload, BotRepository repo, TimeProvider time, CancellationToken ct) =>
            {
                var errors = BotRunValidator.Validate(upload);
                if (errors.Count > 0) return Results.ValidationProblem(errors);
                var runKey = await repo.EnqueueRunAsync(upload, time.GetUtcNow(), ct);
                return Results.Accepted($"/api/bots/runs/key/{runKey}", new { runKey, games = upload.Games!.Count });
            })
            .AddEndpointFilter<WriteKeyFilter>();

        // Runs in progress, from this replica's copy of bots.live.
        bots.MapGet("/live", (BotLiveStore store, int minutes = 15) => store.GetRecent(Math.Clamp(minutes, 1, 24 * 60)));

        // The same list, pushed as server-sent events: on every change (at most 4 a second), and
        // every 10 seconds anyway so "seconds since update" stays fresh and proxies keep the
        // connection open.
        bots.MapGet("/live/stream", async (HttpContext http, BotLiveStore store, CancellationToken ct, int minutes = 15) =>
        {
            minutes = Math.Clamp(minutes, 1, 24 * 60);
            http.Response.ContentType = "text/event-stream";
            http.Response.Headers.CacheControl = "no-cache";
            http.Response.Headers["X-Accel-Buffering"] = "no";
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var changed = store.Changed;
                    var json = JsonSerializer.Serialize(store.GetRecent(minutes), EventJson.Options);
                    await http.Response.WriteAsync($"data: {json}\n\n", ct);
                    await http.Response.Body.FlushAsync(ct);
                    await Task.WhenAny(changed, Task.Delay(TimeSpan.FromSeconds(10), ct));
                    await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
                }
            }
            catch (OperationCanceledException)
            {
                // The page closed the stream.
            }
        });

        bots.MapPut("/live/{runKey}", async (string runKey, BotLiveReport report, BotLivePublisher publisher, CancellationToken ct) =>
            {
                var errors = BotLiveValidator.Validate(runKey, report);
                if (errors.Count > 0) return Results.ValidationProblem(errors);
                return await publisher.PublishAsync(runKey, report, ct)
                    ? Results.NoContent()
                    : Results.Problem("The live feed is unavailable right now.", statusCode: StatusCodes.Status503ServiceUnavailable);
            })
            .AddEndpointFilter<WriteKeyFilter>();

        return app;
    }
}
