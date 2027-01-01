using Confluent.Kafka;
using Microsoft.Extensions.Options;
using SpiritTracker.Api.Events;
using SpiritTracker.Contracts;

namespace SpiritTracker.Api.Bots;

/// <summary>
/// Fills the Bot lab's tables from bots.events. One consumer group across all API replicas, so
/// each event is applied by one of them. An offset is stored only after its event is applied
/// (at-least-once); applying is idempotent, so a redelivery changes nothing. Resetting the group
/// to the start of the topic rebuilds the tables.
/// </summary>
public sealed class BotEventConsumer(
    IServiceScopeFactory scopes,
    IOptions<KafkaOptions> options,
    ILogger<BotEventConsumer> logger) : BackgroundService
{
    public const string GroupId = "bot-projection";

    protected override Task ExecuteAsync(CancellationToken ct) =>
        // Consume() blocks, so the loop gets its own thread.
        Task.Factory.StartNew(() => RunAsync(ct), ct, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();

    private async Task RunAsync(CancellationToken ct)
    {
        var servers = options.Value.BootstrapServers;
        if (string.IsNullOrWhiteSpace(servers))
        {
            logger.LogWarning("Kafka:BootstrapServers is not set; bot runs won't reach the Bot lab.");
            return;
        }

        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = servers,
            GroupId = GroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = true,            // commits what's been stored...
            EnableAutoOffsetStore = false,      // ...and offsets are stored only after applying
            ClientId = "spirit-tracker-api-bots",
        })
            .SetErrorHandler((_, e) => logger.LogWarning("Kafka (bots.events): {Reason}", e.Reason))
            .Build();
        consumer.Subscribe(Topics.BotEvents);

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
                consumer.StoreOffset(result);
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
        BotGameRecorded? evt;
        try
        {
            evt = BotGameRecorded.FromJson(result.Message.Value);
        }
        catch (System.Text.Json.JsonException ex)
        {
            // A message that can never be read would block its partition: log it and move on.
            logger.LogError(ex, "Skipping unreadable bot event at {Offset}", result.TopicPartitionOffset);
            return;
        }
        if (evt is null || evt.Type != BotGameRecorded.TypeName || evt.Run is null || evt.Game is null)
        {
            logger.LogWarning("Skipping unknown bot event at {Offset}", result.TopicPartitionOffset);
            return;
        }

        // Transient failures (the database restarting) retry until they succeed.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<BotRepository>().ApplyAsync(evt, ct);
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                var delay = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, attempt)));
                logger.LogWarning(ex, "Applying bot event {EventId} failed (attempt {Attempt}); retrying in {Delay}",
                    evt.EventId, attempt, delay);
                await Task.Delay(delay, ct);
            }
        }
    }
}
