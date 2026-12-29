namespace SpiritTracker.LoadGen;

public sealed record LoadPhase(string Name, double StartsAt, double EndsAt, string Description);

/// <summary>
/// Target request rate over a run: a steady warm-up, a linear ramp to the peak, then a hold.
/// Times are seconds from the start of the run.
/// </summary>
public sealed class LoadProfile
{
    private readonly double _baseline;
    private readonly double _peak;

    public LoadProfile(LoadTestOptions options)
    {
        _baseline = Math.Max(0, options.BaselineRps);
        _peak = Math.Max(_baseline, options.PeakRps);

        double warmup = Math.Max(0, options.WarmupSeconds);
        double ramp = Math.Max(0, options.RampSeconds);
        double hold = Math.Max(0, options.HoldSeconds);

        Phases =
        [
            new("Warm-up", 0, warmup, $"A steady {_baseline:0} requests/s. One replica handles this easily."),
            new("Ramp", warmup, warmup + ramp, $"Traffic climbs to {_peak:0} requests/s. CPU rises past the autoscaler's target."),
            new("Peak", warmup + ramp, warmup + ramp + hold, $"{_peak:0} requests/s, held. More than one replica can serve."),
        ];
        DurationSeconds = warmup + ramp + hold;
    }

    public IReadOnlyList<LoadPhase> Phases { get; }
    public double DurationSeconds { get; }
    public double PeakRps => _peak;

    public double RateAt(double seconds)
    {
        if (seconds < 0 || seconds >= DurationSeconds) return 0;
        var ramp = Phases[1];
        if (seconds < ramp.StartsAt) return _baseline;
        if (seconds < ramp.EndsAt)
        {
            var progress = (seconds - ramp.StartsAt) / (ramp.EndsAt - ramp.StartsAt);
            return _baseline + (_peak - _baseline) * progress;
        }
        return _peak;
    }

    public LoadPhase? PhaseAt(double seconds) =>
        Phases.FirstOrDefault(p => seconds >= p.StartsAt && seconds < p.EndsAt);
}
