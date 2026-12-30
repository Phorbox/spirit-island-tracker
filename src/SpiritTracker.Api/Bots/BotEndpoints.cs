using SpiritTracker.Api.Games;

namespace SpiritTracker.Api.Bots;

/// <summary>
/// Bot games, separate from real plays: anyone can read them (the /bots page), and uploading
/// a run needs the write key, like logging a game.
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

        bots.MapPost("/runs", async (BotRunUpload upload, BotRepository repo, CancellationToken ct) =>
            {
                var errors = BotRunValidator.Validate(upload);
                if (errors.Count > 0) return Results.ValidationProblem(errors);
                var id = await repo.CreateRunAsync(upload, ct);
                return Results.Created($"/api/bots/runs/{id}", new { id, games = upload.Games!.Count });
            })
            .AddEndpointFilter<WriteKeyFilter>();

        // Runs in progress: runners report every few seconds; the page polls this.
        bots.MapGet("/live", (BotLiveRepository repo, CancellationToken ct, int minutes = 15) =>
            repo.GetRecentAsync(Math.Clamp(minutes, 1, 24 * 60), ct));

        bots.MapPut("/live/{runKey}", async (string runKey, BotLiveReport report, BotLiveRepository repo, CancellationToken ct) =>
            {
                var errors = BotLiveValidator.Validate(runKey, report);
                if (errors.Count > 0) return Results.ValidationProblem(errors);
                await repo.UpsertAsync(runKey, report, ct);
                return Results.NoContent();
            })
            .AddEndpointFilter<WriteKeyFilter>();

        return app;
    }
}
