using Confluent.Kafka;
using SpiritTracker.Contracts;

namespace SpiritTracker.Stats;

public sealed class KafkaOptions
{
    public const string Section = "Kafka";
    public string BootstrapServers { get; set; } = "localhost:29092";
    public string GroupId { get; set; } = "stats-service";
}

/// <summary>
/// Consumes games.events and feeds the projection. Offsets are committed only after an
/// event is applied, so a crash replays (at-least-once) rather than skips events.
/// </summary>
public sealed class GameEventConsumer(
    GameProjection projection,
    Microsoft.Extensions.Options.IOptions<KafkaOptions> options,
    ILogger<GameEventConsumer> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        // Consume() blocks, so give the loop its own thread instead of a thread-pool one.
        Task.Factory.StartNew(() => RunAsync(stoppingToken), stoppingToken,
            TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();

    private async Task RunAsync(CancellationToken ct)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = options.Value.BootstrapServers,
            GroupId = options.Value.GroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest, // a fresh stats DB rebuilds from the whole topic
            EnableAutoCommit = false,
            ClientId = "spirit-tracker-stats",
        };

        using var consumer = new ConsumerBuilder<string, string>(config)
            .SetErrorHandler((_, e) => logger.LogWarning("Kafka: {Reason}", e.Reason))
            .Build();
        consumer.Subscribe(Topics.GameEvents);
        logger.LogInformation("Consuming {Topic} as group {Group}", Topics.GameEvents, config.GroupId);

        try
        {
            while (!ct.IsCancellationRequested)
            {
                ConsumeResult<string, string>? result;
                try
                {
                    result = consumer.Consume(ct);
                }
                catch (ConsumeException ex)
                {
                    logger.LogWarning(ex, "Consume failed: {Reason}", ex.Error.Reason);
                    await Task.Delay(TimeSpan.FromSeconds(2), ct);
                    continue;
                }
                if (result?.Message is null) continue;

                await HandleAsync(result, ct);
                consumer.Commit(result);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        finally
        {
            consumer.Close();
        }
    }

    private async Task HandleAsync(ConsumeResult<string, string> result, CancellationToken ct)
    {
        GameEvent? evt;
        try
        {
            evt = GameEvent.FromJson(result.Message.Value);
        }
        catch (System.Text.Json.JsonException ex)
        {
            // A message we can never parse would block the partition forever; log it and move on.
            logger.LogError(ex, "Skipping unreadable message at {TopicPartitionOffset}", result.TopicPartitionOffset);
            return;
        }
        if (evt is null) return;

        // Transient failures (e.g. the database is restarting) retry until they succeed.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await projection.ApplyAsync(evt, ct);
                logger.LogInformation("Applied {Type} for game {GameId} ({Offset})",
                    evt.Type, evt.GameId, result.TopicPartitionOffset);
                return;
            }
            catch (UnknownEventTypeException ex)
            {
                logger.LogWarning(ex, "Skipping event {EventId}", evt.EventId);
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                var delay = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, attempt)));
                logger.LogWarning(ex, "Applying {EventId} failed (attempt {Attempt}); retrying in {Delay}",
                    evt.EventId, attempt, delay);
                await Task.Delay(delay, ct);
            }
        }
    }
}
