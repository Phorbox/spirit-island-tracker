using System.Text.Json;
using System.Text.RegularExpressions;

namespace SpiritTracker.Api.Bots;

/// <summary>Body of POST /api/bots/runs: one batch of games by one bot version.</summary>
public sealed record BotRunUpload(
    string? Bot,
    string? BotVersion,
    IReadOnlyList<string>? Spirits,
    IReadOnlyList<string>? Boards,
    string? Adversary,
    int? AdversaryLevel,
    int IncompleteGames,
    IReadOnlyList<BotGameUpload>? Games,
    string? Aspect = null);   // an aspect of the (single) spirit; null: the base spirit

public sealed record BotGameUpload(
    int Seed,
    string? Result,
    int Turns,
    int Decisions,
    int DurationMs,
    int? FearGenerated,
    int? FearCardsEarned,
    int? TerrorLevel,
    int? InvaderStage,
    int? BlightOnIsland,
    bool? BlightCardFlipped,
    int? Explorers,
    int? Towns,
    int? Cities,
    int? Dahan,
    JsonElement? Timeline);

public static partial class BotRunValidator
{
    public const int MaxGamesPerRun = 2000;
    public const int MaxTimelineBytes = 16_384;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")]
    private static partial Regex Name();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9]{0,47}$")]
    private static partial Regex Identifier();

    public static Dictionary<string, string[]> Validate(BotRunUpload r)
    {
        var errors = new Dictionary<string, string[]>();
        void Add(string field, string message) => errors[field] = [message];

        if (r.Bot is null || !Name().IsMatch(r.Bot)) Add("bot", "Letters, digits, '.', '_' or '-', up to 64 characters.");
        if (r.BotVersion is null || !Name().IsMatch(r.BotVersion)) Add("botVersion", "Letters, digits, '.', '_' or '-', up to 64 characters.");
        if (r.Spirits is not { Count: > 0 and <= 6 } || r.Spirits.Any(s => !Identifier().IsMatch(s)))
            Add("spirits", "1 to 6 spirit identifiers.");
        if (r.Boards is not { Count: > 0 and <= 6 } || r.Boards.Any(b => !Identifier().IsMatch(b)))
            Add("boards", "1 to 6 board identifiers.");
        if (r.Aspect is not null && !Identifier().IsMatch(r.Aspect)) Add("aspect", "An aspect identifier.");
        if (r.Aspect is not null && r.Spirits is { Count: > 1 }) Add("aspect", "Only for a run with one spirit.");
        if (r.Adversary is not null && !Identifier().IsMatch(r.Adversary)) Add("adversary", "An adversary identifier.");
        if (r.AdversaryLevel is < 0 or > 6) Add("adversaryLevel", "Between 0 and 6.");
        if (r.AdversaryLevel is not null && r.Adversary is null) Add("adversaryLevel", "Only with an adversary.");
        if (r.IncompleteGames < 0) Add("incompleteGames", "Can't be negative.");

        if (r.Games is not { Count: > 0 } || r.Games.Count > MaxGamesPerRun)
        {
            Add("games", $"1 to {MaxGamesPerRun} games per run.");
            return errors;
        }
        for (var i = 0; i < r.Games.Count; i++)
        {
            var g = r.Games[i];
            if (g.Result is null || !Identifier().IsMatch(g.Result)) Add($"games[{i}].result", "An engine result such as LoseTooMuchBlight.");
            if (g.Turns is < 0 or > 1000 || g.Decisions < 0 || g.DurationMs < 0) Add($"games[{i}]", "Turns, decisions and duration must be sensible.");
            if (g.Timeline is { } t && (t.ValueKind != JsonValueKind.Array || t.GetRawText().Length > MaxTimelineBytes))
                Add($"games[{i}].timeline", $"An array, at most {MaxTimelineBytes} bytes.");
            if (errors.Count >= 20) break;
        }
        return errors;
    }

    public static bool IsWin(string result) => result.StartsWith("Win", StringComparison.Ordinal);
}

public sealed record BotTotals(int Runs, int Games, int Wins, double? WinRate, double? AvgTurns, double? AvgFear, double? AvgBlight, int IncompleteGames);

public sealed record BotRunSummary(
    int Id, string Bot, string BotVersion, string Spirits, string Boards, string? Adversary, int? AdversaryLevel,
    DateTime CreatedAt, int Games, int Wins, double? WinRate, double? AvgTurns, double? AvgDecisions,
    double? AvgFear, double? AvgBlight, double? AvgMs, int IncompleteGames, string? Aspect = null);

public sealed record BotResultCount(string Result, int Games);

public sealed record BotGroupSummary(string Key, int Runs, int Games, int Wins, double? WinRate, double? AvgTurns);

public sealed record BotSummary(
    BotTotals Totals,
    IReadOnlyList<BotRunSummary> Runs,
    IReadOnlyList<BotResultCount> Results,
    IReadOnlyList<BotGroupSummary> ByBot,
    IReadOnlyList<BotGroupSummary> BySpirits,
    IReadOnlyList<BotGroupSummary> ByAdversary);

public sealed record BotGameDto(
    long Id, int Seed, string Result, bool Win, int Turns, int Decisions, int DurationMs,
    int? FearGenerated, int? FearCardsEarned, int? TerrorLevel, int? InvaderStage, int? BlightOnIsland,
    bool? BlightCardFlipped, int? Explorers, int? Towns, int? Cities, int? Dahan, JsonElement? Timeline);

public sealed record BotRunDetail(BotRunSummary Run, IReadOnlyList<BotResultCount> Results, IReadOnlyList<BotGameDto> Games);
