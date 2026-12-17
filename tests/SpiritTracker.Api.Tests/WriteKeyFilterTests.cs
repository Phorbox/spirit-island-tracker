using SpiritTracker.Api.Games;

namespace SpiritTracker.Api.Tests;

public class WriteKeyFilterTests
{
    [Theory]
    [InlineData("secret", "secret", true)]
    [InlineData("secret", "Secret", false)]
    [InlineData("secret", "secret ", false)]
    [InlineData("secret", "", false)]
    [InlineData("secret", null, false)]
    public void Keys_must_match_exactly(string expected, string? provided, bool matches) =>
        Assert.Equal(matches, WriteKeyFilter.KeysMatch(expected, provided));
}
