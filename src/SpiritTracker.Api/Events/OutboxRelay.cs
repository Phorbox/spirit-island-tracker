using Confluent.Kafka;
using Dapper;
using SpiritTracker.Api.Data;

namespace SpiritTracker.Api.Events;

public sealed class KafkaOptions
{
    public const string Section = "Kafka";

    /// <summary>e.g. "kafka:9092". When empty the relay is off and events wait in the outbox.</summary>
    public string? BootstrapServers { get; set; }
    public int BatchSize { get; set; } = 100;
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(500);
}

/// <summary>
/// Moves events from the outbox table to Kafka. Rows are claimed with
/// SELECT ... FOR UPDATE SKIP LOCKED, so several API replicas can run this safely.
/// Delivery is at-least-once; the stats service handles duplicates.
/// </summary>
public sealed class OutboxRelay(
    DbConnectionFactory db,
    Microsoft.Extensions.Options.IOptions<KafkaOptions> options,
    ILogger<OutboxRelay> logger) : BackgroundService
{
    private readonly KafkaOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(_options.BootstrapServers))
        {
            logger.LogWarning("Kafka:BootstrapServers is not set; events will stay in the outbox.");
            return;
        }

        using var producer = new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = _options.BootstrapServers,
            Acks = Acks.All,
            EnableIdempotence = true,
            ClientId = "spirit-tracker-api",
            MessageTimeoutMs = 10_000,
        }).Build();

        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var sent = await RelayBatchAsync(producer, stoppingToken);
                failures = 0;
                if (sent < _options.BatchSize)
                    await Task.Delay(_options.PollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                failures++;
                var delay = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, failures)));
                logger.LogWarning(ex, "Outbox relay failed (attempt {Failures}); retrying in {Delay}", failures, delay);
                await Task.Delay(delay, stoppingToken);
            }
        }
    }

    private async Task<int> RelayBatchAsync(IProducer<string, string> producer, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var rows = (await conn.QueryAsync<OutboxRow>(new CommandDefinition("""
            SELECT id AS Id, topic AS Topic, message_key AS MessageKey, event_type AS EventType, payload AS Payload
              FROM outbox WHERE published_at IS NULL ORDER BY id LIMIT @limit
               FOR UPDATE SKIP LOCKED
            """, new { limit = _options.BatchSize }, tx, cancellationToken: ct))).ToList();

        foreach (var row in rows)
        {
            try
            {
                await producer.ProduceAsync(row.Topic, new Message<string, string>
                {
                    Key = row.MessageKey,
                    Value = row.Payload,
                    Headers = new Headers { { "event-type", System.Text.Encoding.UTF8.GetBytes(row.EventType) } },
                }, ct);
            }
            catch (ProduceException<string, string> ex)
            {
                // Keep order: stop at the first failure and retry from here next time.
                await conn.ExecuteAsync(new CommandDefinition(
                    "UPDATE outbox SET attempts = attempts + 1, last_error = @error WHERE id = @id",
                    new { id = row.Id, error = Truncate(ex.Error.Reason, 500) }, tx, cancellationToken: ct));
                await tx.CommitAsync(ct);
                throw;
            }

            await conn.ExecuteAsync(new CommandDefinition(
                "UPDATE outbox SET published_at = CURRENT_TIMESTAMP(3), attempts = attempts + 1 WHERE id = @id",
                new { id = row.Id }, tx, cancellationToken: ct));
        }

        await tx.CommitAsync(ct);
        if (rows.Count > 0) logger.LogInformation("Relayed {Count} event(s) to Kafka", rows.Count);
        return rows.Count;
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private sealed class OutboxRow
    {
        public long Id { get; init; }
        public string Topic { get; init; } = "";
        public string MessageKey { get; init; } = "";
        public string EventType { get; init; } = "";
        public string Payload { get; init; } = "";
    }
}
