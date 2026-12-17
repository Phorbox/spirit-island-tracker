using System.Data.Common;
using MySqlConnector;

namespace SpiritTracker.Api.Data;

/// <summary>Creates MySQL connections from the "TrackerDb" connection string.</summary>
public sealed class DbConnectionFactory(IConfiguration configuration)
{
    private readonly string _connectionString = configuration.GetConnectionString("TrackerDb")
        ?? throw new InvalidOperationException("Connection string 'TrackerDb' is not configured.");

    public async Task<DbConnection> OpenAsync(CancellationToken ct = default)
    {
        var connection = new MySqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }
}
