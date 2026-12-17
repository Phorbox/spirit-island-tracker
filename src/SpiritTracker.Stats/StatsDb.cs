using System.Data.Common;
using Dapper;
using MySqlConnector;

namespace SpiritTracker.Stats;

/// <summary>The stats service's own database (spirit_stats). It owns this schema and creates it on startup.</summary>
public sealed class StatsDb(IConfiguration configuration)
{
    private readonly string _connectionString = configuration.GetConnectionString("StatsDb")
        ?? throw new InvalidOperationException("Connection string 'StatsDb' is not configured.");

    public async Task<DbConnection> OpenAsync(CancellationToken ct = default)
    {
        var connection = new MySqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    public async Task EnsureSchemaAsync(CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition("""
            CREATE TABLE IF NOT EXISTS games (
                game_id          INT UNSIGNED PRIMARY KEY,
                played_on        DATE             NOT NULL,
                player_count     TINYINT UNSIGNED NOT NULL,
                adversary_id     SMALLINT UNSIGNED NULL,
                adversary_name   VARCHAR(100)     NULL,
                adversary_level  TINYINT UNSIGNED NULL,
                scenario_id      SMALLINT UNSIGNED NULL,
                scenario_name    VARCHAR(100)     NULL,
                outcome          VARCHAR(10)      NOT NULL,
                score            SMALLINT         NULL,
                updated_at       TIMESTAMP(3)     NOT NULL DEFAULT CURRENT_TIMESTAMP(3) ON UPDATE CURRENT_TIMESTAMP(3)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

            CREATE TABLE IF NOT EXISTS game_spirits (
                game_id      INT UNSIGNED      NOT NULL,
                spirit_id    SMALLINT UNSIGNED NOT NULL,
                spirit_name  VARCHAR(100)      NOT NULL,
                PRIMARY KEY (game_id, spirit_id),
                INDEX ix_gs_spirit (spirit_id),
                CONSTRAINT fk_gs_game FOREIGN KEY (game_id) REFERENCES games (game_id) ON DELETE CASCADE
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

            CREATE TABLE IF NOT EXISTS projection_state (
                id             TINYINT UNSIGNED PRIMARY KEY,
                last_event_at  TIMESTAMP(3) NULL,
                events_applied BIGINT UNSIGNED NOT NULL DEFAULT 0
            ) ENGINE=InnoDB;

            INSERT IGNORE INTO projection_state (id) VALUES (1);
            """, cancellationToken: ct));
    }
}
