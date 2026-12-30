using MySqlConnector;

namespace SpiritTracker.Api.Games;

public static class GameEndpoints
{
    public static IEndpointRouteBuilder MapGameEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        // Lets the UI know whether to ask for a write key before saving, and for the demo
        // password before starting a load test.
        api.MapGet("/settings", (IConfiguration config) => new
        {
            writeKeyRequired = !string.IsNullOrEmpty(config["WriteProtection:Key"]),
            demoPasswordRequired = !string.IsNullOrEmpty(config[Demo.DemoPasswordFilter.ConfigKey]),
        });

        api.MapGet("/reference", (GameRepository repo, CancellationToken ct) => repo.GetReferenceDataAsync(ct));

        api.MapGet("/games", (GameRepository repo, CancellationToken ct, int limit = 50) =>
            repo.ListAsync(Math.Clamp(limit, 1, 500), ct));

        api.MapGet("/games/{id:int}", async (int id, GameRepository repo, CancellationToken ct) =>
            await repo.GetAsync(id, ct) is { } game ? Results.Ok(game) : Results.NotFound());

        api.MapPost("/games", async (CreateGameRequest request, GameRepository repo,
            TimeProvider clock, CancellationToken ct) =>
        {
            var errors = GameValidator.Validate(request, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            int id;
            try
            {
                id = await repo.CreateAsync(request, clock.GetUtcNow(), ct);
            }
            catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.NoReferencedRow2)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["reference"] = ["Unknown spirit, adversary or scenario."],
                });
            }

            return Results.Created($"/api/games/{id}", await repo.GetAsync(id, ct));
        }).AddEndpointFilter<WriteKeyFilter>();

        api.MapDelete("/games/{id:int}", async (int id, GameRepository repo, TimeProvider clock, CancellationToken ct) =>
            await repo.DeleteAsync(id, clock.GetUtcNow(), ct) ? Results.NoContent() : Results.NotFound())
            .AddEndpointFilter<WriteKeyFilter>();

        return app;
    }
}
