using Dapper;
using SpiritTracker.Api.Data;

namespace SpiritTracker.Api.Stats;

public sealed record StatsSummary(int TotalGames, int Victories, double WinRate, double? AverageScore,
    int SpiritsPlayed, DateOnly? LastPlayed);
public sealed record SpiritStat(int SpiritId, string Spirit, int Games, int Victories, double WinRate, double? AverageScore);
public sealed record AdversaryStat(string Adversary, int? Level, int Games, int Victories, double WinRate);
public sealed record PlayerCountStat(int PlayerCount, int Games, int Victories, double WinRate);
public sealed record StatsResponse(StatsSummary Summary, IReadOnlyList<SpiritStat> BySpirit,
    IReadOnlyList<AdversaryStat> ByAdversary, IReadOnlyList<PlayerCountStat> ByPlayerCount);

/// <summary>Computes stats on read. In step 2 this moves to a separate stats
/// service fed by Kafka events; the API will then call that service.</summary>
public interface IStatsService
{
    Task<StatsResponse> GetAsync(CancellationToken ct);
}

public sealed class SqlStatsService(DbConnectionFactory db) : IStatsService
{
    public async Task<StatsResponse> GetAsync(CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        const string sql = """
            SELECT COUNT(*) AS TotalGames,
                   COALESCE(SUM(outcome = 'Victory'), 0) AS Victories,
                   AVG(score) AS AverageScore,
                   MAX(played_on) AS LastPlayed,
                   (SELECT COUNT(DISTINCT spirit_id) FROM game_spirits) AS SpiritsPlayed
              FROM games;

            SELECT s.id AS SpiritId, s.name AS Spirit, COUNT(*) AS Games,
                   SUM(g.outcome = 'Victory') AS Victories, AVG(g.score) AS AverageScore
              FROM game_spirits gs
              JOIN games g ON g.id = gs.game_id
              JOIN spirits s ON s.id = gs.spirit_id
             GROUP BY s.id, s.name
             ORDER BY Games DESC, s.name;

            SELECT COALESCE(a.name, 'No adversary') AS Adversary, g.adversary_level AS Level,
                   COUNT(*) AS Games, SUM(g.outcome = 'Victory') AS Victories
              FROM games g LEFT JOIN adversaries a ON a.id = g.adversary_id
             GROUP BY a.name, g.adversary_level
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

        return new StatsResponse(summary, bySpirit, byAdversary, byPlayers);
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
