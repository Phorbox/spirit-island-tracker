using System.Data.Common;
using Dapper;
using SpiritTracker.Contracts;

namespace SpiritTracker.Api.Events;

/// <summary>Writes events to the outbox table inside the caller's transaction.</summary>
public static class Outbox
{
    public static Task EnqueueAsync(DbConnection conn, DbTransaction tx, GameEvent evt, CancellationToken ct) =>
        conn.ExecuteAsync(new CommandDefinition("""
            INSERT INTO outbox (event_id, topic, message_key, event_type, payload)
            VALUES (@EventId, @Topic, @Key, @Type, @Payload)
            """,
            new
            {
                EventId = evt.EventId.ToString(),
                Topic = Topics.GameEvents,
                Key = evt.GameId.ToString(),
                evt.Type,
                Payload = evt.ToJson(),
            },
            tx, cancellationToken: ct));
}
