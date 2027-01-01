using System.Text.Json;
using SpiritTracker.Contracts;

namespace SpiritTracker.Api.Bots;

/// <summary>The run a bot game belongs to. Carried by every game event, so each event stands on
/// its own and the order events arrive in doesn't matter.</summary>
public sealed record BotRunHeader(
    string RunKey,
    string Bot,
    string BotVersion,
    IReadOnlyList<string> Spirits,
    string? Aspect,
    IReadOnlyList<string> Boards,
    string? Adversary,
    int? AdversaryLevel,
    int IncompleteGames,
    int GameCount,
    DateTimeOffset RecordedAt);

/// <summary>One finished bot game, on <see cref="Topics.BotEvents"/>.</summary>
public sealed record BotGameRecorded(
    Guid EventId,
    BotRunHeader Run,
    int GameIndex,
    BotGameUpload Game)
{
    public const string TypeName = "BotGameRecorded";
    public const int SchemaVersion = 1;
    public string Type { get; init; } = TypeName;
    public int Version { get; init; } = SchemaVersion;

    public string ToJson() => JsonSerializer.Serialize(this, EventJson.Options);

    public static BotGameRecorded? FromJson(string json) => JsonSerializer.Deserialize<BotGameRecorded>(json, EventJson.Options);

    /// <summary>The events for one upload: one per game, all with the same run header.</summary>
    public static IReadOnlyList<BotGameRecorded> ForUpload(BotRunUpload r, string runKey, DateTimeOffset at)
    {
        var header = new BotRunHeader(runKey, r.Bot!, r.BotVersion!, r.Spirits!, r.Aspect, r.Boards!,
            r.Adversary, r.AdversaryLevel, r.IncompleteGames, r.Games!.Count, at);
        return r.Games.Select((g, i) => new BotGameRecorded(Guid.NewGuid(), header, i, g)).ToList();
    }
}
