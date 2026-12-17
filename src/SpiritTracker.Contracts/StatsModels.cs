namespace SpiritTracker.Contracts;

// Response of the stats service's GET /stats, passed through unchanged by the API's GET /api/stats.

public sealed record StatsSummary(int TotalGames, int Victories, double WinRate, double? AverageScore,
    int SpiritsPlayed, DateOnly? LastPlayed);

public sealed record SpiritStat(int SpiritId, string Spirit, int Games, int Victories, double WinRate, double? AverageScore);

public sealed record AdversaryStat(string Adversary, int? Level, int Games, int Victories, double WinRate);

public sealed record PlayerCountStat(int PlayerCount, int Games, int Victories, double WinRate);

public sealed record StatsResponse(StatsSummary Summary, IReadOnlyList<SpiritStat> BySpirit,
    IReadOnlyList<AdversaryStat> ByAdversary, IReadOnlyList<PlayerCountStat> ByPlayerCount,
    DateTimeOffset? LastEventAt);
