namespace SpiritTracker.Api.Events;

/// <summary>Raised after a game is saved. In step 2 this goes to a Kafka topic
/// ("games.logged") that the stats service consumes.</summary>
public sealed record GameLogged(
    int GameId,
    DateOnly PlayedOn,
    int PlayerCount,
    IReadOnlyList<int> SpiritIds,
    int? AdversaryId,
    int? AdversaryLevel,
    int? ScenarioId,
    string Outcome,
    int? Score,
    DateTimeOffset OccurredAt);

public interface IGameEventPublisher
{
    Task PublishAsync(GameLogged evt, CancellationToken ct = default);
}

/// <summary>Placeholder publisher that only logs. Swapped for a Kafka producer later.</summary>
public sealed class LoggingGameEventPublisher(ILogger<LoggingGameEventPublisher> logger) : IGameEventPublisher
{
    public Task PublishAsync(GameLogged evt, CancellationToken ct = default)
    {
        logger.LogInformation("GameLogged {GameId}: {Outcome} with {SpiritCount} spirit(s)",
            evt.GameId, evt.Outcome, evt.SpiritIds.Count);
        return Task.CompletedTask;
    }
}
