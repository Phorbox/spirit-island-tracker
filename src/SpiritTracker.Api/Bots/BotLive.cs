using System.Text.Json;
using System.Text.RegularExpressions;
using Dapper;
using SpiritTracker.Api.Data;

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

public sealed class BotLiveRepository(DbConnectionFactory db)
{
    public async Task UpsertAsync(string runKey, BotLiveReport r, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition("""
            INSERT INTO bot_live_runs (run_key, session_key, label, status, started_at, updated_at, state)
            VALUES (@runKey, @SessionKey, @Label, @Status, @StartedAt, CURRENT_TIMESTAMP(3), @State)
            ON DUPLICATE KEY UPDATE session_key = VALUES(session_key), label = VALUES(label), status = VALUES(status),
                                    updated_at = CURRENT_TIMESTAMP(3), state = VALUES(state);
            """,
            new { runKey, r.SessionKey, r.Label, r.Status, StartedAt = r.StartedAt!.Value.ToUniversalTime(), State = r.State.GetRawText() },
            cancellationToken: ct));

        // Keep the table small: forget runs not heard from in a day (cheap, indexed).
        if (Random.Shared.Next(100) == 0)
            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM bot_live_runs WHERE updated_at < CURRENT_TIMESTAMP(3) - INTERVAL 1 DAY;", cancellationToken: ct));
    }

    /// <summary>Runs heard from in the last <paramref name="minutes"/> minutes, newest session first.</summary>
    public async Task<IReadOnlyList<BotLiveRun>> GetRecentAsync(int minutes, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        var rows = await conn.QueryAsync<Row>(new CommandDefinition("""
            SELECT run_key AS RunKey, session_key AS SessionKey, label AS Label, status AS Status,
                   started_at AS StartedAt, updated_at AS UpdatedAt,
                   TIMESTAMPDIFF(MICROSECOND, updated_at, CURRENT_TIMESTAMP(3)) / 1e6 AS SecondsSinceUpdate,
                   state AS State
              FROM bot_live_runs
             WHERE updated_at >= CURRENT_TIMESTAMP(3) - INTERVAL @minutes MINUTE
             ORDER BY session_key DESC, label;
            """, new { minutes }, cancellationToken: ct));
        return rows.Select(r => new BotLiveRun(r.RunKey, r.SessionKey, r.Label, r.Status,
            DateTime.SpecifyKind(r.StartedAt, DateTimeKind.Utc), DateTime.SpecifyKind(r.UpdatedAt, DateTimeKind.Utc),
            Math.Round(r.SecondsSinceUpdate, 1), JsonDocument.Parse(r.State).RootElement.Clone())).ToList();
    }

    private sealed class Row
    {
        public string RunKey { get; init; } = "";
        public string SessionKey { get; init; } = "";
        public string Label { get; init; } = "";
        public string Status { get; init; } = "";
        public DateTime StartedAt { get; init; }
        public DateTime UpdatedAt { get; init; }
        public double SecondsSinceUpdate { get; init; }
        public string State { get; init; } = "{}";
    }
}
