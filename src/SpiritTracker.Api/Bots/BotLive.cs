using System.Text.Json;
using System.Text.RegularExpressions;

namespace SpiritTracker.Api.Bots;

/// <summary>
/// A runner's latest report (PUT /api/bots/live/{runKey}). The state is free-form JSON drawn by
/// the page (progress, best game, last attempt, recent attempts), capped in size.
/// </summary>
public sealed record BotLiveReport(string? SessionKey, string? Label, string? Status, DateTime? StartedAt, JsonElement State);

public sealed record BotLiveRun(string RunKey, string SessionKey, string Label, string Status, DateTime StartedAt,
    DateTime UpdatedAt, double SecondsSinceUpdate, JsonElement State);

public static partial class BotLiveValidator
{
    public const int MaxStateBytes = 16_384;
    public static readonly string[] Statuses = ["running", "won", "stopped", "finished"];

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")]
    public static partial Regex Key();

    [GeneratedRegex(@"^[\p{L}\p{N} ._+#:()-]{1,64}$")]
    private static partial Regex Label();

    public static Dictionary<string, string[]> Validate(string runKey, BotLiveReport r)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Key().IsMatch(runKey)) errors["runKey"] = ["Letters, digits, '.', '_' or '-', up to 64 characters."];
        if (r.SessionKey is null || !Key().IsMatch(r.SessionKey)) errors["sessionKey"] = ["Letters, digits, '.', '_' or '-', up to 64 characters."];
        if (r.Label is null || !Label().IsMatch(r.Label)) errors["label"] = ["Up to 64 plain characters."];
        if (r.Status is null || !Statuses.Contains(r.Status)) errors["status"] = [$"One of: {string.Join(", ", Statuses)}."];
        if (r.StartedAt is null) errors["startedAt"] = ["Required."];
        if (r.State.ValueKind != JsonValueKind.Object || r.State.GetRawText().Length > MaxStateBytes)
            errors["state"] = [$"An object, at most {MaxStateBytes} bytes."];
        return errors;
    }
}
