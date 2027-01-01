using System.Collections.Concurrent;
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Options;
using SpiritTracker.Api.Events;
using SpiritTracker.Contracts;

namespace SpiritTracker.Api.Bots;

/// <summary>One message on bots.live: a run's latest report, stamped with when it arrived.</summary>
public sealed record BotLiveMessage(string RunKey, string SessionKey, string Label, string Status,
    DateTime StartedAt, DateTime UpdatedAt, JsonElement State)
{
    public string ToJson() => JsonSerializer.Serialize(this, EventJson.Options);
    public static BotLiveMessage? FromJson(string json) => JsonSerializer.Deserialize<BotLiveMessage>(json, EventJson.Options);
}

/// <summary>
/// The latest report of every run, in memory. Each API replica keeps its own copy, filled from
/// bots.live by <see cref="BotLiveFeed"/>. Waiters are woken on every change (for the stream).
/// </summary>
public sealed class BotLiveStore(TimeProvider time)
{
    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(1);
    private readonly ConcurrentDictionary<string, BotLiveMessage> _runs = new();
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Apply(string runKey, BotLiveMessage? message)
    {
        if (message is null) _runs.TryRemove(runKey, out _);           // a tombstone
        else _runs[runKey] = message;
        var cutoff = time.GetUtcNow().UtcDateTime - KeepFor;
        foreach (var (key, run) in _runs)
            if (run.UpdatedAt < cutoff) _runs.TryRemove(key, out _);
        Interlocked.Exchange(ref _changed, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
    }

    /// <summary>Completes on the next change.</summary>
    public Task Changed => Volatile.Read(ref _changed).Task;

    /// <summary>Runs heard from in the last <paramref name="minutes"/> minutes, newest session first.</summary>
    public IReadOnlyList<BotLiveRun> GetRecent(int minutes)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var cutoff = now.AddMinutes(-minutes);
        return _runs.Values
            .Where(r => r.UpdatedAt >= cutoff)
            .OrderByDescending(r => r.SessionKey, StringComparer.Ordinal)
            .ThenBy(r => r.Label, StringComparer.Ordinal)
            .Select(r => new BotLiveRun(r.RunKey, r.SessionKey, r.Label, r.Status, r.StartedAt, r.UpdatedAt,
                Math.Round(Math.Max(0, (now - r.UpdatedAt).TotalSeconds), 1), r.State))
            .ToList();
    }
}

/// <summary>Publishes reports to bots.live, keyed by run (so compaction keeps the latest).</summary>
public sealed class BotLivePublisher(IOptions<KafkaOptions> options, TimeProvider time) : IDisposable
{
    private readonly Lazy<IProducer<string, string>?> _producer = new(() =>
        string.IsNullOrWhiteSpace(options.Value.BootstrapServers)
            ? null
            : new ProducerBuilder<string, string>(new ProducerConfig
            {
                BootstrapServers = options.Value.BootstrapServers,
                Acks = Acks.All,
                EnableIdempotence = true,
                ClientId = "spirit-tracker-api-live",
                MessageTimeoutMs = 5_000,
            }).Build());

    /// <summary>False when Kafka isn't configured or didn't take the report.</summary>
    public async Task<bool> PublishAsync(string runKey, BotLiveReport r, CancellationToken ct)
    {
        var producer = _producer.Value;
        if (producer is null) return false;
        var message = new BotLiveMessage(runKey, r.SessionKey!, r.Label!, r.Status!,
            r.StartedAt!.Value.ToUniversalTime(), time.GetUtcNow().UtcDateTime, r.State);
        try
        {
            await producer.ProduceAsync(Topics.BotLive, new Message<string, string> { Key = runKey, Value = message.ToJson() }, ct);
            return true;
        }
        catch (ProduceException<string, string>)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_producer.IsValueCreated) _producer.Value?.Dispose();
    }
}

/// <summary>
/// Reads bots.live from the start into the <see cref="BotLiveStore"/>, then follows it. Each
/// replica uses its own consumer group and commits nothing: every replica sees every report.
/// </summary>
public sealed class BotLiveFeed(BotLiveStore store, IOptions<KafkaOptions> options, ILogger<BotLiveFeed> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken ct) =>
        Task.Factory.StartNew(() => Run(ct), ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private void Run(CancellationToken ct)
    {
        var servers = options.Value.BootstrapServers;
        if (string.IsNullOrWhiteSpace(servers))
        {
            logger.LogWarning("Kafka:BootstrapServers is not set; Live now stays empty.");
            return;
        }

        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = servers,
            GroupId = $"bot-live-{Environment.MachineName}-{Guid.NewGuid():N}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            ClientId = "spirit-tracker-api-live-feed",
        })
            .SetErrorHandler((_, e) => logger.LogWarning("Kafka (bots.live): {Reason}", e.Reason))
            .Build();
        consumer.Subscribe(Topics.BotLive);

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
                    ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(2));
                    continue;
                }
                if (result?.Message?.Key is null) continue;

                BotLiveMessage? message = null;
                if (result.Message.Value is not null)
                {
                    try { message = BotLiveMessage.FromJson(result.Message.Value); }
                    catch (JsonException ex)
                    {
                        logger.LogError(ex, "Skipping unreadable live report at {Offset}", result.TopicPartitionOffset);
                        continue;
                    }
                }
                store.Apply(result.Message.Key, message);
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
}
