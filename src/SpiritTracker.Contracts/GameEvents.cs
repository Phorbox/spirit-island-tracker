using System.Text.Json;

namespace SpiritTracker.Contracts;

/// <summary>Kafka topic names shared by producers and consumers.</summary>
public static class Topics
{
    /// <summary>All game lifecycle events, keyed by game id so a game's events stay in order.</summary>
    public const string GameEvents = "games.events";

    /// <summary>Bot games (one event per game), keyed by run. Kept forever: the Bot lab's tables
    /// can be rebuilt from it. Never read by the stats service, so bots can't mix into player stats.</summary>
    public const string BotEvents = "bots.events";

    /// <summary>Latest progress report of each bot run in progress, keyed by run. Compacted, and
    /// reports older than a day are deleted.</summary>
    public const string BotLive = "bots.live";
}

public static class GameEventTypes
{
    public const string GameLogged = "GameLogged";
    public const string GameDeleted = "GameDeleted";
}

public sealed record NamedRef(int Id, string Name);

/// <summary>Everything a consumer needs to know about a game, including display names,
/// so consumers never have to call back into the API.</summary>
public sealed record GameSnapshot(
    int GameId,
    DateOnly PlayedOn,
    int PlayerCount,
    IReadOnlyList<NamedRef> Spirits,
    NamedRef? Adversary,
    int? AdversaryLevel,
    NamedRef? Scenario,
    string Outcome,
    int? Score);

/// <summary>Envelope for every message on <see cref="Topics.GameEvents"/>.</summary>
public sealed record GameEvent(
    Guid EventId,
    string Type,
    DateTimeOffset OccurredAt,
    int GameId,
    GameSnapshot Game)
{
    public const int SchemaVersion = 1;
    public int Version { get; init; } = SchemaVersion;

    public static GameEvent Logged(GameSnapshot game, DateTimeOffset at) =>
        new(Guid.NewGuid(), GameEventTypes.GameLogged, at, game.GameId, game);

    public static GameEvent Deleted(GameSnapshot game, DateTimeOffset at) =>
        new(Guid.NewGuid(), GameEventTypes.GameDeleted, at, game.GameId, game);

    public string ToJson() => JsonSerializer.Serialize(this, EventJson.Options);

    public static GameEvent? FromJson(string json) => JsonSerializer.Deserialize<GameEvent>(json, EventJson.Options);
}

public static class EventJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
