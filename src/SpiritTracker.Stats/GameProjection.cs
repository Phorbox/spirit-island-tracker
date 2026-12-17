using Dapper;
using SpiritTracker.Contracts;

namespace SpiritTracker.Stats;

/// <summary>
/// Applies game events to the stats database. Each apply is an upsert or delete keyed by
/// game id, so replaying or receiving an event twice leaves the same result (idempotent).
/// </summary>
public sealed class GameProjection(StatsDb db)
{
    public async Task ApplyAsync(GameEvent evt, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        switch (evt.Type)
        {
            case GameEventTypes.GameLogged:
                var g = evt.Game;
                await conn.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO games (game_id, played_on, player_count, adversary_id, adversary_name, adversary_level,
                                       scenario_id, scenario_name, outcome, score)
                    VALUES (@GameId, @PlayedOn, @PlayerCount, @AdversaryId, @AdversaryName, @AdversaryLevel,
                            @ScenarioId, @ScenarioName, @Outcome, @Score)
                    ON DUPLICATE KEY UPDATE
                        played_on = VALUES(played_on), player_count = VALUES(player_count),
                        adversary_id = VALUES(adversary_id), adversary_name = VALUES(adversary_name),
                        adversary_level = VALUES(adversary_level), scenario_id = VALUES(scenario_id),
                        scenario_name = VALUES(scenario_name), outcome = VALUES(outcome), score = VALUES(score);
                    DELETE FROM game_spirits WHERE game_id = @GameId;
                    """,
                    new
                    {
                        g.GameId, PlayedOn = g.PlayedOn.ToDateTime(TimeOnly.MinValue), g.PlayerCount,
                        AdversaryId = g.Adversary?.Id, AdversaryName = g.Adversary?.Name, g.AdversaryLevel,
                        ScenarioId = g.Scenario?.Id, ScenarioName = g.Scenario?.Name, g.Outcome, g.Score,
                    }, tx, cancellationToken: ct));
                await conn.ExecuteAsync(new CommandDefinition(
                    "INSERT INTO game_spirits (game_id, spirit_id, spirit_name) VALUES (@GameId, @Id, @Name)",
                    g.Spirits.Select(s => new { g.GameId, s.Id, s.Name }), tx, cancellationToken: ct));
                break;

            case GameEventTypes.GameDeleted:
                await conn.ExecuteAsync(new CommandDefinition(
                    "DELETE FROM games WHERE game_id = @GameId", new { evt.GameId }, tx, cancellationToken: ct));
                break;

            default:
                throw new UnknownEventTypeException(evt.Type);
        }

        await conn.ExecuteAsync(new CommandDefinition("""
            UPDATE projection_state
               SET last_event_at = GREATEST(COALESCE(last_event_at, @At), @At), events_applied = events_applied + 1
             WHERE id = 1
            """, new { At = evt.OccurredAt.UtcDateTime }, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);
    }
}

public sealed class UnknownEventTypeException(string type) : Exception($"Unknown event type '{type}'.");
