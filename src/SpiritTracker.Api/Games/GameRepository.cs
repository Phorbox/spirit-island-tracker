using System.Data.Common;
using Dapper;
using SpiritTracker.Api.Data;
using SpiritTracker.Api.Events;
using SpiritTracker.Contracts;

namespace SpiritTracker.Api.Games;

public sealed class GameRepository(DbConnectionFactory db)
{
    public async Task<ReferenceData> GetReferenceDataAsync(CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        const string sql = """
            SELECT s.id AS Id, s.name AS Name, e.name AS Expansion FROM spirits s
              JOIN expansions e ON e.id = s.expansion_id ORDER BY e.sort_order, s.name;
            SELECT a.id AS Id, a.name AS Name, e.name AS Expansion FROM adversaries a
              JOIN expansions e ON e.id = a.expansion_id ORDER BY e.sort_order, a.name;
            SELECT c.id AS Id, c.name AS Name, e.name AS Expansion FROM scenarios c
              JOIN expansions e ON e.id = c.expansion_id ORDER BY e.sort_order, c.name;
            """;
        await using var multi = await conn.QueryMultipleAsync(new CommandDefinition(sql, cancellationToken: ct));
        var spirits = (await multi.ReadAsync<ReferenceRow>()).Select(r => r.ToItem()).ToList();
        var adversaries = (await multi.ReadAsync<ReferenceRow>()).Select(r => r.ToItem()).ToList();
        var scenarios = (await multi.ReadAsync<ReferenceRow>()).Select(r => r.ToItem()).ToList();
        return new ReferenceData(spirits, adversaries, scenarios);
    }

    public async Task<IReadOnlyList<GameDto>> ListAsync(int limit, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        var games = (await conn.QueryAsync<GameRow>(new CommandDefinition(
            GameSelect + " ORDER BY g.played_on DESC, g.id DESC LIMIT @limit",
            new { limit }, cancellationToken: ct))).ToList();
        return await AttachSpiritsAsync(conn, games, ct);
    }

    public async Task<GameDto?> GetAsync(int id, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        var games = (await conn.QueryAsync<GameRow>(new CommandDefinition(
            GameSelect + " WHERE g.id = @id", new { id }, cancellationToken: ct))).ToList();
        return (await AttachSpiritsAsync(conn, games, ct)).SingleOrDefault();
    }

    /// <summary>Saves the game and its GameLogged event in one transaction (transactional outbox).</summary>
    public async Task<int> CreateAsync(CreateGameRequest r, DateTimeOffset now, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var id = await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO games (played_on, player_count, adversary_id, adversary_level, scenario_id, outcome, score, notes)
            VALUES (@PlayedOn, @PlayerCount, @AdversaryId, @AdversaryLevel, @ScenarioId, @Outcome, @Score, @Notes);
            SELECT LAST_INSERT_ID();
            """,
            new
            {
                PlayedOn = r.PlayedOn!.Value.ToDateTime(TimeOnly.MinValue),
                r.PlayerCount, r.AdversaryId, r.AdversaryLevel, r.ScenarioId, r.Outcome, r.Score,
                Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim(),
            },
            tx, cancellationToken: ct));

        await conn.ExecuteAsync(new CommandDefinition(
            "INSERT INTO game_spirits (game_id, spirit_id) VALUES (@GameId, @SpiritId)",
            r.SpiritIds!.Select(s => new { GameId = id, SpiritId = s }), tx, cancellationToken: ct));

        var snapshot = await LoadSnapshotAsync(conn, tx, id, ct)
            ?? throw new InvalidOperationException($"Game {id} vanished inside its own transaction.");
        await Outbox.EnqueueAsync(conn, tx, GameEvent.Logged(snapshot, now), ct);

        await tx.CommitAsync(ct);
        return id;
    }

    /// <summary>Deletes the game and records a GameDeleted event in the same transaction.</summary>
    public async Task<bool> DeleteAsync(int id, DateTimeOffset now, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var snapshot = await LoadSnapshotAsync(conn, tx, id, ct);
        if (snapshot is null) return false;

        await conn.ExecuteAsync(new CommandDefinition(
            "DELETE FROM games WHERE id = @id", new { id }, tx, cancellationToken: ct));
        await Outbox.EnqueueAsync(conn, tx, GameEvent.Deleted(snapshot, now), ct);

        await tx.CommitAsync(ct);
        return true;
    }

    private static async Task<GameSnapshot?> LoadSnapshotAsync(
        DbConnection conn, DbTransaction tx, int id, CancellationToken ct)
    {
        var game = await conn.QuerySingleOrDefaultAsync<GameRow>(new CommandDefinition(
            GameSelect + " WHERE g.id = @id FOR UPDATE", new { id }, tx, cancellationToken: ct));
        if (game is null) return null;

        var spirits = await conn.QueryAsync<GameSpiritRow>(new CommandDefinition("""
            SELECT gs.game_id AS GameId, s.id AS Id, s.name AS Name
              FROM game_spirits gs JOIN spirits s ON s.id = gs.spirit_id
             WHERE gs.game_id = @id ORDER BY s.name
            """, new { id }, tx, cancellationToken: ct));

        return new GameSnapshot(game.Id, DateOnly.FromDateTime(game.PlayedOn), game.PlayerCount,
            spirits.Select(s => new NamedRef(s.Id, s.Name)).ToList(),
            game.AdversaryId is { } aid ? new NamedRef(aid, game.AdversaryName!) : null, game.AdversaryLevel,
            game.ScenarioId is { } sid ? new NamedRef(sid, game.ScenarioName!) : null,
            game.Outcome, game.Score);
    }

    private const string GameSelect = """
        SELECT g.id AS Id, g.played_on AS PlayedOn, g.player_count AS PlayerCount,
               g.adversary_id AS AdversaryId, a.name AS AdversaryName, g.adversary_level AS AdversaryLevel,
               g.scenario_id AS ScenarioId, c.name AS ScenarioName,
               g.outcome AS Outcome, g.score AS Score, g.notes AS Notes, g.created_at AS CreatedAt
          FROM games g
          LEFT JOIN adversaries a ON a.id = g.adversary_id
          LEFT JOIN scenarios c ON c.id = g.scenario_id
        """;

    private static async Task<IReadOnlyList<GameDto>> AttachSpiritsAsync(
        DbConnection conn, List<GameRow> games, CancellationToken ct)
    {
        if (games.Count == 0) return [];
        var spirits = (await conn.QueryAsync<GameSpiritRow>(new CommandDefinition("""
            SELECT gs.game_id AS GameId, s.id AS Id, s.name AS Name
              FROM game_spirits gs JOIN spirits s ON s.id = gs.spirit_id
             WHERE gs.game_id IN @ids ORDER BY s.name
            """, new { ids = games.Select(g => g.Id) }, cancellationToken: ct)))
            .ToLookup(s => s.GameId, s => new NamedItem(s.Id, s.Name));

        return games.Select(g => new GameDto(
            g.Id, DateOnly.FromDateTime(g.PlayedOn), g.PlayerCount, spirits[g.Id].ToList(),
            g.AdversaryId is { } aid ? new NamedItem(aid, g.AdversaryName!) : null, g.AdversaryLevel,
            g.ScenarioId is { } sid ? new NamedItem(sid, g.ScenarioName!) : null,
            g.Outcome, g.Score, g.Notes, g.CreatedAt)).ToList();
    }

    private sealed class ReferenceRow
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
        public string Expansion { get; init; } = "";
        public ReferenceItem ToItem() => new(Id, Name, Expansion);
    }

    private sealed class GameRow
    {
        public int Id { get; init; }
        public DateTime PlayedOn { get; init; }
        public int PlayerCount { get; init; }
        public int? AdversaryId { get; init; }
        public string? AdversaryName { get; init; }
        public int? AdversaryLevel { get; init; }
        public int? ScenarioId { get; init; }
        public string? ScenarioName { get; init; }
        public string Outcome { get; init; } = "";
        public int? Score { get; init; }
        public string? Notes { get; init; }
        public DateTime CreatedAt { get; init; }
    }

    private sealed class GameSpiritRow
    {
        public int GameId { get; init; }
        public int Id { get; init; }
        public string Name { get; init; } = "";
    }
}
