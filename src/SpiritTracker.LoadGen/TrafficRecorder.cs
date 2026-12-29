namespace SpiritTracker.LoadGen;

public enum RequestOutcome { Ok, Error, Shed }

public sealed record PodTraffic(string Pod, double Rps);

public sealed record TrafficSnapshot(
    double Rps,
    double ErrorsPerSecond,
    double ShedPerSecond,
    double? P50Ms,
    double? P95Ms,
    int InFlight,
    IReadOnlyList<PodTraffic> ByPod)
{
    public static readonly TrafficSnapshot Empty = new(0, 0, 0, null, null, 0, []);
}

/// <summary>Keeps the last few seconds of request results and summarises them.</summary>
public sealed class TrafficRecorder(TimeProvider time)
{
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(5);

    private readonly Lock _gate = new();
    private readonly Queue<Entry> _entries = new();
    private int _inFlight;

    public int InFlight => Volatile.Read(ref _inFlight);

    public void RequestStarted() => Interlocked.Increment(ref _inFlight);
    public void RequestFinished() => Interlocked.Decrement(ref _inFlight);

    public void Record(RequestOutcome outcome, double latencyMs = 0, string? pod = null)
    {
        lock (_gate)
        {
            _entries.Enqueue(new Entry(time.GetUtcNow(), outcome, latencyMs, pod));
            Prune(time.GetUtcNow());
        }
    }

    public TrafficSnapshot Snapshot()
    {
        Entry[] recent;
        var now = time.GetUtcNow();
        lock (_gate)
        {
            Prune(now);
            recent = _entries.Where(e => now - e.At <= Window).ToArray();
        }

        var seconds = Window.TotalSeconds;
        var ok = recent.Where(e => e.Outcome == RequestOutcome.Ok).ToArray();
        var latencies = ok.Select(e => e.LatencyMs).Order().ToArray();
        var byPod = ok
            .Where(e => e.Pod is not null)
            .GroupBy(e => e.Pod!)
            .Select(g => new PodTraffic(g.Key, Math.Round(g.Count() / seconds, 1)))
            .OrderBy(p => p.Pod, StringComparer.Ordinal)
            .ToArray();

        return new TrafficSnapshot(
            Rps: Math.Round(ok.Length / seconds, 1),
            ErrorsPerSecond: Math.Round(recent.Count(e => e.Outcome == RequestOutcome.Error) / seconds, 1),
            ShedPerSecond: Math.Round(recent.Count(e => e.Outcome == RequestOutcome.Shed) / seconds, 1),
            P50Ms: Percentile(latencies, 50),
            P95Ms: Percentile(latencies, 95),
            InFlight: InFlight,
            ByPod: byPod);
    }

    /// <summary>Nearest-rank percentile of an ascending list; null when it's empty.</summary>
    public static double? Percentile(IReadOnlyList<double> sorted, double percentile)
    {
        if (sorted.Count == 0) return null;
        var rank = (int)Math.Ceiling(percentile / 100 * sorted.Count);
        return Math.Round(sorted[Math.Clamp(rank, 1, sorted.Count) - 1], 1);
    }

    // Keep twice the window so a snapshot never sees a half-pruned edge.
    private void Prune(DateTimeOffset now)
    {
        while (_entries.Count > 0 && now - _entries.Peek().At > Window * 2) _entries.Dequeue();
    }

    private readonly record struct Entry(DateTimeOffset At, RequestOutcome Outcome, double LatencyMs, string? Pod);
}
