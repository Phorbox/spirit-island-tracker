using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace SpiritTracker.LoadGen;

public sealed record RunStatus(
    string State,                 // idle | running | cooldown
    string? Phase,
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndsAt,
    DateTimeOffset? NextStartAt,
    double ElapsedSeconds,
    double DurationSeconds,
    double TargetRps,
    double PeakRps,
    IReadOnlyList<LoadPhase> Phases);

public enum StartResult { Started, AlreadyRunning, CoolingDown }

/// <summary>
/// Runs one load test at a time against the API. Open-loop: requests are sent on a schedule
/// whatever the response times, like real users, so a saturated API shows up as rising
/// latency. At most <see cref="LoadTestOptions.MaxInFlight"/> are outstanding; the rest are
/// shed and counted, which keeps the generator from piling up work on a struggling cluster.
/// </summary>
public sealed class LoadGenerator(
    IHttpClientFactory httpClients,
    IOptions<LoadTestOptions> options,
    TrafficRecorder traffic,
    TimeProvider time,
    IHostApplicationLifetime lifetime,
    ILogger<LoadGenerator> logger)
{
    public const string HttpClientName = "load-target";

    private readonly LoadTestOptions _options = options.Value;
    private readonly Lock _gate = new();
    private DateTimeOffset? _startedAt;
    private DateTimeOffset? _endedAt;
    private bool _running;

    public LoadProfile Profile { get; } = new(options.Value);

    public StartResult TryStart()
    {
        lock (_gate)
        {
            if (_running) return StartResult.AlreadyRunning;
            if (_endedAt is { } ended && time.GetUtcNow() < ended.AddSeconds(_options.CooldownSeconds))
                return StartResult.CoolingDown;

            _running = true;
            _startedAt = time.GetUtcNow();
            _endedAt = null;
        }

        logger.LogInformation("Load test started: peak {Peak} requests/s for {Duration}s",
            Profile.PeakRps, Profile.DurationSeconds);
        _ = Task.Run(() => RunAsync(lifetime.ApplicationStopping));
        return StartResult.Started;
    }

    public RunStatus GetStatus()
    {
        lock (_gate)
        {
            var now = time.GetUtcNow();
            if (_running && _startedAt is { } started)
            {
                var elapsed = Math.Min((now - started).TotalSeconds, Profile.DurationSeconds);
                return new RunStatus("running", Profile.PhaseAt(elapsed)?.Name, started,
                    started.AddSeconds(Profile.DurationSeconds), null, Math.Round(elapsed, 1),
                    Profile.DurationSeconds, Math.Round(Profile.RateAt(elapsed), 1), Profile.PeakRps, Profile.Phases);
            }

            var next = _endedAt?.AddSeconds(_options.CooldownSeconds);
            var state = next is { } n && now < n ? "cooldown" : "idle";
            return new RunStatus(state, null, _startedAt, _endedAt, state == "cooldown" ? next : null,
                0, Profile.DurationSeconds, 0, Profile.PeakRps, Profile.Phases);
        }
    }

    private async Task RunAsync(CancellationToken stopping)
    {
        var client = httpClients.CreateClient(HttpClientName);
        var slots = new SemaphoreSlim(_options.MaxInFlight);
        var clock = Stopwatch.StartNew();
        double owed = 0, last = 0;

        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
            while (await timer.WaitForNextTickAsync(stopping))
            {
                var now = clock.Elapsed.TotalSeconds;
                if (now >= Profile.DurationSeconds) break;

                owed += Profile.RateAt(now) * (now - last);
                last = now;
                for (; owed >= 1; owed--)
                {
                    if (!slots.Wait(0))
                    {
                        traffic.Record(RequestOutcome.Shed);
                        continue;
                    }
                    _ = SendAsync(client, slots, stopping);
                }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Load test stopped unexpectedly");
        }
        finally
        {
            lock (_gate)
            {
                _running = false;
                _endedAt = time.GetUtcNow();
            }
            logger.LogInformation("Load test finished");
        }
    }

    private async Task SendAsync(HttpClient client, SemaphoreSlim slots, CancellationToken stopping)
    {
        traffic.RequestStarted();
        var watch = Stopwatch.StartNew();
        try
        {
            using var response = await client.GetAsync(_options.TargetUrl, stopping);
            if (!response.IsSuccessStatusCode)
            {
                traffic.Record(RequestOutcome.Error);
                return;
            }
            await using var body = await response.Content.ReadAsStreamAsync(stopping);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: stopping);
            var pod = json.RootElement.TryGetProperty("pod", out var p) ? p.GetString() : null;
            traffic.Record(RequestOutcome.Ok, watch.Elapsed.TotalMilliseconds, pod);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            if (!stopping.IsCancellationRequested) traffic.Record(RequestOutcome.Error);
        }
        finally
        {
            traffic.RequestFinished();
            slots.Release();
        }
    }
}
