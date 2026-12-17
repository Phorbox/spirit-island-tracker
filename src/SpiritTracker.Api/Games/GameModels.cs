namespace SpiritTracker.Api.Games;

public static class Outcomes
{
    public const string Victory = "Victory";
    public const string Defeat = "Defeat";
    public static readonly string[] All = [Victory, Defeat];
}

/// <summary>Body of POST /api/games.</summary>
public sealed record CreateGameRequest(
    DateOnly? PlayedOn,
    int PlayerCount,
    IReadOnlyList<int>? SpiritIds,
    int? AdversaryId,
    int? AdversaryLevel,
    int? ScenarioId,
    string? Outcome,
    int? Score,
    string? Notes);

public sealed record GameDto(
    int Id,
    DateOnly PlayedOn,
    int PlayerCount,
    IReadOnlyList<NamedItem> Spirits,
    NamedItem? Adversary,
    int? AdversaryLevel,
    NamedItem? Scenario,
    string Outcome,
    int? Score,
    string? Notes,
    DateTime CreatedAt);

public sealed record NamedItem(int Id, string Name);

public sealed record ReferenceItem(int Id, string Name, string Expansion);

public sealed record ReferenceData(
    IReadOnlyList<ReferenceItem> Spirits,
    IReadOnlyList<ReferenceItem> Adversaries,
    IReadOnlyList<ReferenceItem> Scenarios);
