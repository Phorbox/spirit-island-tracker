using SpiritTracker.LoadGen;

namespace SpiritTracker.LoadGen.Tests;

public class TrafficRecorderTests
{
    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void Summarises_the_last_five_seconds()
    {
        var clock = new ManualClock();
        var recorder = new TrafficRecorder(clock);

        for (var i = 1; i <= 20; i++)
            recorder.Record(RequestOutcome.Ok, latencyMs: i * 10, pod: i % 2 == 0 ? "api-b" : "api-a");
        recorder.Record(RequestOutcome.Error);
        recorder.Record(RequestOutcome.Shed);
        recorder.Record(RequestOutcome.Shed);

        var s = recorder.Snapshot();
        Assert.Equal(4, s.Rps);                // 20 ok / 5 s
        Assert.Equal(0.2, s.ErrorsPerSecond);
        Assert.Equal(0.4, s.ShedPerSecond);
        Assert.Equal(100, s.P50Ms);
        Assert.Equal(190, s.P95Ms);
        Assert.Equal(["api-a", "api-b"], s.ByPod.Select(p => p.Pod));
        Assert.All(s.ByPod, p => Assert.Equal(2, p.Rps));
    }

    [Fact]
    public void Old_results_drop_out_of_the_window()
    {
        var clock = new ManualClock();
        var recorder = new TrafficRecorder(clock);
        recorder.Record(RequestOutcome.Ok, 50, "api-a");

        clock.Now = clock.Now.AddSeconds(6);
        recorder.Record(RequestOutcome.Ok, 70, "api-b");

        var s = recorder.Snapshot();
        Assert.Equal(0.2, s.Rps);
        Assert.Equal("api-b", Assert.Single(s.ByPod).Pod);
    }

    [Fact]
    public void Empty_window_has_no_latency() => Assert.Null(new TrafficRecorder(new ManualClock()).Snapshot().P95Ms);

    [Theory]
    [InlineData(50, 3)]
    [InlineData(95, 5)]
    [InlineData(100, 5)]
    [InlineData(1, 1)]
    public void Percentile_uses_nearest_rank(double percentile, double expected) =>
        Assert.Equal(expected, TrafficRecorder.Percentile([1, 2, 3, 4, 5], percentile));

    [Fact]
    public void In_flight_counts_started_minus_finished()
    {
        var recorder = new TrafficRecorder(new ManualClock());
        recorder.RequestStarted();
        recorder.RequestStarted();
        recorder.RequestFinished();
        Assert.Equal(1, recorder.Snapshot().InFlight);
    }
}
