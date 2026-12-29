using SpiritTracker.LoadGen;

namespace SpiritTracker.LoadGen.Tests;

public class LoadProfileTests
{
    private static readonly LoadProfile Profile = new(new LoadTestOptions
    {
        BaselineRps = 4, PeakRps = 24, WarmupSeconds = 10, RampSeconds = 20, HoldSeconds = 30,
    });

    [Fact]
    public void Duration_is_the_sum_of_the_phases() => Assert.Equal(60, Profile.DurationSeconds);

    [Theory]
    [InlineData(0, 4)]
    [InlineData(9.9, 4)]
    [InlineData(10, 4)]      // ramp starts at the baseline
    [InlineData(20, 14)]     // halfway up the ramp
    [InlineData(30, 24)]     // peak
    [InlineData(59.9, 24)]
    public void Rate_follows_warmup_ramp_and_hold(double seconds, double expected) =>
        Assert.Equal(expected, Profile.RateAt(seconds), precision: 6);

    [Theory]
    [InlineData(-1)]
    [InlineData(60)]
    [InlineData(500)]
    public void Rate_is_zero_outside_the_run(double seconds) => Assert.Equal(0, Profile.RateAt(seconds));

    [Theory]
    [InlineData(5, "Warm-up")]
    [InlineData(15, "Ramp")]
    [InlineData(45, "Peak")]
    public void Phase_names_match_the_time(double seconds, string phase) =>
        Assert.Equal(phase, Profile.PhaseAt(seconds)?.Name);

    [Fact]
    public void Peak_below_baseline_is_raised_to_the_baseline()
    {
        var profile = new LoadProfile(new LoadTestOptions { BaselineRps = 10, PeakRps = 2, WarmupSeconds = 1, RampSeconds = 1, HoldSeconds = 1 });
        Assert.Equal(10, profile.PeakRps);
        Assert.Equal(10, profile.RateAt(2.5));
    }
}
