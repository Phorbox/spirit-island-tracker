using System.Text.Json;
using Dapper;
using SpiritTracker.Api.Data;
using SpiritTracker.Api.Events;
using SpiritTracker.Contracts;

namespace SpiritTracker.Api.Bots;

/// <summary>Accepts bot runs (as events), applies the events to the Bot lab's tables, and answers the /bots page's questions from them.</summary>
public sealed class BotRepository(DbConnectionFactory db)
{
    /// <summary>
    /// Accepts an upload: one BotGameRecorded event per game goes to the outbox, in one
    /// transaction. The Bot lab's tables are filled from the topic by <see cref="BotEventConsumer"/>,
    /// so the run shows up a moment later. Returns the run's key.
    /// </summary>
    public async Task<string> EnqueueRunAsync(BotRunUpload r, DateTimeOffset at, CancellationToken ct)
    {
        var runKey = $"run-{Guid.NewGuid():N}";
        var events = BotGameRecorded.ForUpload(r, runKey, at);
        await using var conn = await db.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await Outbox.EnqueueManyAsync(conn, tx,
            events.Select(e => new Outbox.Entry(e.EventId, Topics.BotEvents, runKey, e.Type, e.ToJson())), ct);
        await tx.CommitAsync(ct);
        return runKey;
    }

    /// <summary>
    /// Applies one game event. Idempotent, so redelivered events are harmless: the run is
    /// upserted by its key, the game is inserted once per (run, index).
    /// </summary>
    public async Task ApplyAsync(BotGameRecorded e, CancellationToken ct)
    {
        var g = e.Game;
        var r = e.Run;
        await using var conn = await db.OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition("""
            INSERT INTO bot_runs (run_key, bot, bot_version, spirits, aspect, boards, adversary, adversary_level,
                                  incomplete_games, created_at)
            VALUES (@RunKey, @Bot, @BotVersion, @Spirits, @Aspect, @Boards, @Adversary, @AdversaryLevel,
                    @IncompleteGames, @CreatedAt)
            ON DUPLICATE KEY UPDATE run_key = run_key;
            INSERT IGNORE INTO bot_games (run_id, game_index, seed, result, win, turns, decisions, duration_ms,
                fear_generated, fear_cards_earned, terror_level, invader_stage, blight_on_island, blight_card_flipped,
                explorers, towns, cities, dahan, timeline)
            SELECT id, @GameIndex, @Seed, @Result, @Win, @Turns, @Decisions, @DurationMs, @FearGenerated,
                   @FearCardsEarned, @TerrorLevel, @InvaderStage, @BlightOnIsland, @BlightCardFlipped,
                   @Explorers, @Towns, @Cities, @Dahan, @Timeline
              FROM bot_runs WHERE run_key = @RunKey;
            """,
            new
            {
                r.RunKey, r.Bot, r.BotVersion, Spirits = string.Join(",", r.Spirits), r.Aspect,
                Boards = string.Join(",", r.Boards), r.Adversary, r.AdversaryLevel, r.IncompleteGames,
                CreatedAt = r.RecordedAt.UtcDateTime,
                e.GameIndex, g.Seed, g.Result, Win = BotRunValidator.IsWin(g.Result!), g.Turns, g.Decisions, g.DurationMs,
                g.FearGenerated, g.FearCardsEarned, g.TerrorLevel, g.InvaderStage, g.BlightOnIsland, g.BlightCardFlipped,
                g.Explorers, g.Towns, g.Cities, g.Dahan, Timeline = g.Timeline?.GetRawText(),
            }, cancellationToken: ct));
    }

    /// <summary>The run's id once its first game has been applied; null before.</summary>
    public async Task<int?> FindRunIdAsync(string runKey, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        return await conn.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT id FROM bot_runs WHERE run_key = @runKey", new { runKey }, cancellationToken: ct));
    }

    public async Task<BotSummary> GetSummaryAsync(int runLimit, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        var sql = $"""
            SELECT COUNT(DISTINCT r.id) AS Runs, COUNT(g.id) AS Games, CAST(COALESCE(SUM(g.win), 0) AS SIGNED) AS Wins,
                   CAST(AVG(g.turns) AS DOUBLE) AS AvgTurns, CAST(AVG(g.fear_generated) AS DOUBLE) AS AvgFear,
                   CAST(AVG(g.blight_on_island) AS DOUBLE) AS AvgBlight,
                   (SELECT CAST(COALESCE(SUM(incomplete_games), 0) AS SIGNED) FROM bot_runs) AS Incomplete
              FROM bot_runs r LEFT JOIN bot_games g ON g.run_id = r.id;

            SELECT * FROM ({RunSelect} GROUP BY r.id ORDER BY r.id DESC LIMIT @runLimit) latest ORDER BY Id;

            SELECT result AS Result, COUNT(*) AS Games FROM bot_games GROUP BY result ORDER BY Games DESC;

            {GroupSelect("CONCAT(r.bot, ' ', r.bot_version)")}
            {GroupSelect("CONCAT(r.spirits, COALESCE(CONCAT(':', r.aspect), ''))")}
            {GroupSelect("COALESCE(CONCAT(r.adversary, ' ', COALESCE(r.adversary_level, 0)), 'No adversary')")}
            """;
        await using var multi = await conn.QueryMultipleAsync(new CommandDefinition(sql, new { runLimit }, cancellationToken: ct));

        var t = await multi.ReadSingleAsync<TotalsRow>();
        var runs = (await multi.ReadAsync<RunRow>()).Select(r => r.ToSummary()).ToList();
        var results = (await multi.ReadAsync<ResultRow>()).Select(r => new BotResultCount(r.Result, (int)r.Games)).ToList();
        var byBot = (await multi.ReadAsync<GroupRow>()).Select(g => g.ToSummary()).ToList();
        var bySpirits = (await multi.ReadAsync<GroupRow>()).Select(g => g.ToSummary()).ToList();
        var byAdversary = (await multi.ReadAsync<GroupRow>()).Select(g => g.ToSummary()).ToList();

        return new BotSummary(
            new BotTotals((int)t.Runs, (int)t.Games, (int)t.Wins, Rate(t.Wins, t.Games), Round(t.AvgTurns),
                Round(t.AvgFear), Round(t.AvgBlight), (int)t.Incomplete),
            runs, results, byBot, bySpirits, byAdversary);
    }

    public async Task<BotRunDetail?> GetRunAsync(int id, int gameLimit, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        var sql = $"""
            {RunSelect} WHERE r.id = @id GROUP BY r.id;
            SELECT result AS Result, COUNT(*) AS Games FROM bot_games WHERE run_id = @id GROUP BY result ORDER BY Games DESC;
            SELECT id AS Id, seed AS Seed, result AS Result, win AS Win, turns AS Turns, decisions AS Decisions,
                   duration_ms AS DurationMs, fear_generated AS FearGenerated, fear_cards_earned AS FearCardsEarned,
                   terror_level AS TerrorLevel, invader_stage AS InvaderStage, blight_on_island AS BlightOnIsland,
                   blight_card_flipped AS BlightCardFlipped, explorers AS Explorers, towns AS Towns, cities AS Cities,
                   dahan AS Dahan, timeline AS Timeline
              FROM bot_games WHERE run_id = @id ORDER BY id LIMIT @gameLimit;
            """;
        await using var multi = await conn.QueryMultipleAsync(new CommandDefinition(sql, new { id, gameLimit }, cancellationToken: ct));
        var run = (await multi.ReadAsync<RunRow>()).SingleOrDefault();
        if (run is null) return null;
        var results = (await multi.ReadAsync<ResultRow>()).Select(r => new BotResultCount(r.Result, (int)r.Games)).ToList();
        var games = (await multi.ReadAsync<GameRow>()).Select(g => g.ToDto()).ToList();
        return new BotRunDetail(run.ToSummary(), results, games);
    }

    private const string RunSelect = """
        SELECT r.id AS Id, r.bot AS Bot, r.bot_version AS BotVersion, r.spirits AS Spirits, r.aspect AS Aspect, r.boards AS Boards,
               r.adversary AS Adversary, r.adversary_level AS AdversaryLevel, r.created_at AS CreatedAt,
               r.incomplete_games AS IncompleteGames,
               COUNT(g.id) AS Games, CAST(COALESCE(SUM(g.win), 0) AS SIGNED) AS Wins,
               CAST(AVG(g.turns) AS DOUBLE) AS AvgTurns, CAST(AVG(g.decisions) AS DOUBLE) AS AvgDecisions,
               CAST(AVG(g.fear_generated) AS DOUBLE) AS AvgFear, CAST(AVG(g.blight_on_island) AS DOUBLE) AS AvgBlight,
               CAST(AVG(g.duration_ms) AS DOUBLE) AS AvgMs
          FROM bot_runs r LEFT JOIN bot_games g ON g.run_id = r.id
        """;

    private static string GroupSelect(string key) => $"""
        SELECT {key} AS `Key`, COUNT(DISTINCT r.id) AS Runs, COUNT(g.id) AS Games,
               CAST(COALESCE(SUM(g.win), 0) AS SIGNED) AS Wins, CAST(AVG(g.turns) AS DOUBLE) AS AvgTurns
          FROM bot_runs r JOIN bot_games g ON g.run_id = r.id
         GROUP BY `Key` ORDER BY Games DESC LIMIT 50;
        """;

    public static double? Rate(long wins, long games) => games == 0 ? null : Math.Round((double)wins / games, 4);
    private static double? Round(double? v) => v is { } x ? Math.Round(x, 2) : null;

    private sealed class TotalsRow
    {
        public long Runs { get; init; }
        public long Games { get; init; }
        public long Wins { get; init; }
        public double? AvgTurns { get; init; }
        public double? AvgFear { get; init; }
        public double? AvgBlight { get; init; }
        public long Incomplete { get; init; }
    }

    private sealed class RunRow
    {
        public int Id { get; init; }
        public string Bot { get; init; } = "";
        public string BotVersion { get; init; } = "";
        public string Spirits { get; init; } = "";
        public string? Aspect { get; init; }
        public string Boards { get; init; } = "";
        public string? Adversary { get; init; }
        public int? AdversaryLevel { get; init; }
        public DateTime CreatedAt { get; init; }
        public long IncompleteGames { get; init; }
        public long Games { get; init; }
        public long Wins { get; init; }
        public double? AvgTurns { get; init; }
        public double? AvgDecisions { get; init; }
        public double? AvgFear { get; init; }
        public double? AvgBlight { get; init; }
        public double? AvgMs { get; init; }

        public BotRunSummary ToSummary() => new(Id, Bot, BotVersion, Spirits, Boards, Adversary, AdversaryLevel,
            DateTime.SpecifyKind(CreatedAt, DateTimeKind.Utc), (int)Games, (int)Wins, Rate(Wins, Games),
            Round(AvgTurns), Round(AvgDecisions), Round(AvgFear), Round(AvgBlight), Round(AvgMs), (int)IncompleteGames, Aspect);
    }

    private sealed class ResultRow
    {
        public string Result { get; init; } = "";
        public long Games { get; init; }
    }

    private sealed class GroupRow
    {
        public string Key { get; init; } = "";
        public long Runs { get; init; }
        public long Games { get; init; }
        public long Wins { get; init; }
        public double? AvgTurns { get; init; }
        public BotGroupSummary ToSummary() => new(Key, (int)Runs, (int)Games, (int)Wins, Rate(Wins, Games), Round(AvgTurns));
    }

    private sealed class GameRow
    {
        public long Id { get; init; }
        public int Seed { get; init; }
        public string Result { get; init; } = "";
        public bool Win { get; init; }
        public int Turns { get; init; }
        public int Decisions { get; init; }
        public int DurationMs { get; init; }
        public int? FearGenerated { get; init; }
        public int? FearCardsEarned { get; init; }
        public int? TerrorLevel { get; init; }
        public int? InvaderStage { get; init; }
        public int? BlightOnIsland { get; init; }
        public bool? BlightCardFlipped { get; init; }
        public int? Explorers { get; init; }
        public int? Towns { get; init; }
        public int? Cities { get; init; }
        public int? Dahan { get; init; }
        public string? Timeline { get; init; }

        public BotGameDto ToDto() => new(Id, Seed, Result, Win, Turns, Decisions, DurationMs, FearGenerated,
            FearCardsEarned, TerrorLevel, InvaderStage, BlightOnIsland, BlightCardFlipped, Explorers, Towns, Cities,
            Dahan, Timeline is null ? null : JsonDocument.Parse(Timeline).RootElement.Clone());
    }
}
