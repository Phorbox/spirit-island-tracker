using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Configuration;
using SpiritTracker.Api.Demo;

namespace SpiritTracker.Api.Tests;

public class DemoPasswordFilterTests
{
    private static readonly object Started = new();

    private static async Task<object?> Run(string? configured, string? sent)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [DemoPasswordFilter.ConfigKey] = configured })
            .Build();
        var http = new DefaultHttpContext();
        if (sent is not null) http.Request.Headers[DemoPasswordFilter.HeaderName] = sent;

        return await new DemoPasswordFilter(config).InvokeAsync(
            new DefaultEndpointFilterInvocationContext(http), _ => ValueTask.FromResult<object?>(Started));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "anything")]
    public async Task Open_when_no_password_is_configured(string? configured, string? sent) =>
        Assert.Same(Started, await Run(configured, sent));

    [Fact]
    public async Task Right_password_starts_the_test() =>
        Assert.Same(Started, await Run("quiet-amber-heron", "quiet-amber-heron"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Quiet-Amber-Heron")]
    [InlineData("quiet-amber")]
    public async Task Missing_or_wrong_password_is_401(string? sent)
    {
        var result = await Run("quiet-amber-heron", sent);
        Assert.Equal(StatusCodes.Status401Unauthorized, Assert.IsType<ProblemHttpResult>(result).StatusCode);
    }
}
