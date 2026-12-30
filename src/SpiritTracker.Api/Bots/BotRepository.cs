using System.Text;
using System.Text.Json;
using Dapper;
using SpiritTracker.Api.Data;

namespace SpiritTracker.Api.Bots;

/// <summary>Stores bot runs and answers the /bots page's questions straight from SQL.</summary>
public sealed class BotRepository(DbConnectionFactory db)
{
    private const int InsertChunk = 200;

    public async Task<int> CreateRunAsync(BotRunUpload r, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var runId = await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO bot_runs (bot, bot_version, spirits, aspect, boards, adversary, adversary_level, incomplete_games)
            VALUES (@Bot, @BotVersion, @Spirits, @Aspect, @Boards, @Adversary, @AdversaryLevel, @IncompleteGames);
            SELECT LAST_INSERT_ID();
            """,
            new
            {
                r.Bot, r.BotVersion,
                Spirits = string.Join(",", r.Spirits!), Boards = string.Join(",", r.Boards!),
                r.Aspect, r.Adversary, r.AdversaryLevel, r.IncompleteGames,
            }, tx, cancellationToken: ct));

        // Multi-row INSERTs in chunks: one round trip per 200 games instead of one per game.
        foreach (var chunk in r.Games!.Chunk(InsertChunk))
        {
            var sql = new StringBuilder("""
                INSERT INTO bot_games (run_id, seed, result, win, turns, decisions, duration_ms, fear_generated,
                  fear_cards_earned, terror_level, invader_stage, blight_on_island, blight_card_flipped,
                  explorers, towns, cities, dahan, timeline) VALUES
                """);
            var p = new DynamicParameters();
            p.Add("run", runId);
            for (var i = 0; i < chunk.Length; i++)
            {
                var g = chunk[i];
                if (i > 0) sql.Append(',');
                sql.Append($"(@run,@s{i},@r{i},@w{i},@t{i},@d{i},@ms{i},@f{i},@fc{i},@tl{i},@is{i},@b{i},@bf{i},@e{i},@to{i},@c{i},@dh{i},@tj{i})");
                p.Add($"s{i}", g.Seed); p.Add($"r{i}", g.Result); p.Add($"w{i}", BotRunValidator.IsWin(g.Result!));
                p.Add($"t{i}", g.Turns); p.Add($"d{i}", g.Decisions); p.Add($"ms{i}", g.DurationMs);
                p.Add($"f{i}", g.FearGenerated); p.Add($"fc{i}", g.FearCardsEarned); p.Add($"tl{i}", g.TerrorLevel);
                p.Add($"is{i}", g.InvaderStage); p.Add($"b{i}", g.BlightOnIsland); p.Add($"bf{i}", g.BlightCardFlipped);
                p.Add($"e{i}", g.Explorers); p.Add($"to{i}", g.Towns); p.Add($"c{i}", g.Cities); p.Add($"dh{i}", g.Dahan);
                p.Add($"tj{i}", g.Timeline?.GetRawText());
            }
            await conn.ExecuteAsync(new CommandDefinition(sql.ToString(), p, tx, cancellationToken: ct));
        }

        await tx.CommitAsync(ct);
        return runId;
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
