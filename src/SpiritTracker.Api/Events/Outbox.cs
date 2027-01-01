using System.Data.Common;
using System.Text;
using Dapper;
using SpiritTracker.Contracts;

namespace SpiritTracker.Api.Events;

/// <summary>Writes events to the outbox table inside the caller's transaction.</summary>
public static class Outbox
{
    public sealed record Entry(Guid EventId, string Topic, string Key, string Type, string Payload);

    public static Task EnqueueAsync(DbConnection conn, DbTransaction tx, GameEvent evt, CancellationToken ct) =>
        EnqueueManyAsync(conn, tx, [new Entry(evt.EventId, Topics.GameEvents, evt.GameId.ToString(), evt.Type, evt.ToJson())], ct);

    /// <summary>Many events in multi-row INSERTs (one round trip per 200), in order.</summary>
    public static async Task EnqueueManyAsync(DbConnection conn, DbTransaction tx, IEnumerable<Entry> entries, CancellationToken ct)
    {
        foreach (var chunk in entries.Chunk(200))
        {
            var sql = new StringBuilder("INSERT INTO outbox (event_id, topic, message_key, event_type, payload) VALUES ");
            var p = new DynamicParameters();
            for (var i = 0; i < chunk.Length; i++)
            {
                if (i > 0) sql.Append(',');
                sql.Append($"(@id{i},@topic{i},@key{i},@type{i},@payload{i})");
                p.Add($"id{i}", chunk[i].EventId.ToString());
                p.Add($"topic{i}", chunk[i].Topic);
                p.Add($"key{i}", chunk[i].Key);
                p.Add($"type{i}", chunk[i].Type);
                p.Add($"payload{i}", chunk[i].Payload);
            }
            await conn.ExecuteAsync(new CommandDefinition(sql.ToString(), p, tx, cancellationToken: ct));
        }
    }
}
