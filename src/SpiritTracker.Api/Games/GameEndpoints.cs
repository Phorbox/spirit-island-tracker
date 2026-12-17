using MySqlConnector;
using SpiritTracker.Api.Events;

namespace SpiritTracker.Api.Games;

public static class GameEndpoints
{
    public static IEndpointRouteBuilder MapGameEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/reference", (GameRepository repo, CancellationToken ct) => repo.GetReferenceDataAsync(ct));

        api.MapGet("/games", (GameRepository repo, CancellationToken ct, int limit = 50) =>
            repo.ListAsync(Math.Clamp(limit, 1, 500), ct));

        api.MapGet("/games/{id:int}", async (int id, GameRepository repo, CancellationToken ct) =>
            await repo.GetAsync(id, ct) is { } game ? Results.Ok(game) : Results.NotFound());

        api.MapPost("/games", async (CreateGameRequest request, GameRepository repo,
            IGameEventPublisher events, TimeProvider clock, CancellationToken ct) =>
        {
            var errors = GameValidator.Validate(request, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            int id;
            try
            {
                id = await repo.CreateAsync(request, ct);
            }
            catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.NoReferencedRow2)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["reference"] = ["Unknown spirit, adversary or scenario."],
                });
            }

            await events.PublishAsync(new GameLogged(id, request.PlayedOn!.Value, request.PlayerCount,
                request.SpiritIds!, request.AdversaryId, request.AdversaryLevel, request.ScenarioId,
                request.Outcome!, request.Score, clock.GetUtcNow()), ct);

            return Results.Created($"/api/games/{id}", await repo.GetAsync(id, ct));
        });

        api.MapDelete("/games/{id:int}", async (int id, GameRepository repo, CancellationToken ct) =>
            await repo.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound());

        return app;
    }
}
