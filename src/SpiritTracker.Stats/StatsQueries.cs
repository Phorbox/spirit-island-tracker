using Dapper;
using SpiritTracker.Contracts;

namespace SpiritTracker.Stats;

/// <summary>Stats computed from the service's own copy of the games, built from Kafka events.</summary>
public sealed class StatsQueries(StatsDb db)
{
    public async Task<StatsResponse> GetAsync(CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        const string sql = """
            SELECT COUNT(*) AS TotalGames,
                   COALESCE(SUM(outcome = 'Victory'), 0) AS Victories,
                   AVG(score) AS AverageScore,
                   MAX(played_on) AS LastPlayed,
                   (SELECT COUNT(DISTINCT spirit_id) FROM game_spirits) AS SpiritsPlayed,
                   (SELECT last_event_at FROM projection_state WHERE id = 1) AS LastEventAt
              FROM games;

            SELECT gs.spirit_id AS SpiritId, MAX(gs.spirit_name) AS Spirit, COUNT(*) AS Games,
                   SUM(g.outcome = 'Victory') AS Victories, AVG(g.score) AS AverageScore
              FROM game_spirits gs
              JOIN games g ON g.game_id = gs.game_id
             GROUP BY gs.spirit_id
             ORDER BY Games DESC, Spirit;

            SELECT COALESCE(adversary_name, 'No adversary') AS Adversary, adversary_level AS Level,
                   COUNT(*) AS Games, SUM(outcome = 'Victory') AS Victories
              FROM games
             GROUP BY adversary_name, adversary_level
             ORDER BY Adversary, Level;

            SELECT player_count AS PlayerCount, COUNT(*) AS Games, SUM(outcome = 'Victory') AS Victories
              FROM games GROUP BY player_count ORDER BY player_count;
            """;
        await using var multi = await conn.QueryMultipleAsync(new CommandDefinition(sql, cancellationToken: ct));

        var s = await multi.ReadSingleAsync<SummaryRow>();
        var summary = new StatsSummary(s.TotalGames, (int)s.Victories, Rate(s.Victories, s.TotalGames),
            Round(s.AverageScore), (int)s.SpiritsPlayed, s.LastPlayed is { } d ? DateOnly.FromDateTime(d) : null);

        var bySpirit = (await multi.ReadAsync<SpiritRow>())
            .Select(r => new SpiritStat(r.SpiritId, r.Spirit, (int)r.Games, (int)r.Victories,
                Rate(r.Victories, r.Games), Round(r.AverageScore))).ToList();
        var byAdversary = (await multi.ReadAsync<AdversaryRow>())
            .Select(r => new AdversaryStat(r.Adversary, r.Level, (int)r.Games, (int)r.Victories,
                Rate(r.Victories, r.Games))).ToList();
        var byPlayers = (await multi.ReadAsync<PlayerCountRow>())
            .Select(r => new PlayerCountStat(r.PlayerCount, (int)r.Games, (int)r.Victories,
                Rate(r.Victories, r.Games))).ToList();

        return new StatsResponse(summary, bySpirit, byAdversary, byPlayers,
            s.LastEventAt is { } at ? new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)) : null);
    }

    private static double Rate(decimal wins, long games) => games == 0 ? 0 : Math.Round((double)wins / games, 3);
    private static double? Round(decimal? value) => value is null ? null : Math.Round((double)value.Value, 1);

    private sealed class SummaryRow
    {
        public int TotalGames { get; init; }
        public decimal Victories { get; init; }
        public decimal? AverageScore { get; init; }
        public DateTime? LastPlayed { get; init; }
        public long SpiritsPlayed { get; init; }
        public DateTime? LastEventAt { get; init; }
    }
    private sealed class SpiritRow
    {
        public int SpiritId { get; init; }
        public string Spirit { get; init; } = "";
        public long Games { get; init; }
        public decimal Victories { get; init; }
        public decimal? AverageScore { get; init; }
    }
    private sealed class AdversaryRow
    {
        public string Adversary { get; init; } = "";
        public int? Level { get; init; }
        public long Games { get; init; }
        public decimal Victories { get; init; }
    }
    private sealed class PlayerCountRow
    {
        public int PlayerCount { get; init; }
        public long Games { get; init; }
        public decimal Victories { get; init; }
    }
}
