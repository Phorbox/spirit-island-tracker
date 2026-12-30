using SpiritTracker.Api.Games;

namespace SpiritTracker.Api.Demo;

/// <summary>
/// When Demo:Password is set, starting a load test needs the header <c>X-Demo-Password</c>.
/// Watching the dashboard stays open. This password is meant to be shared (it's printed on
/// a resume), so it's separate from the write key and unlocks nothing but the load test.
/// When it isn't set (local development, CI), anyone can start a test.
/// </summary>
public sealed class DemoPasswordFilter(IConfiguration configuration) : IEndpointFilter
{
    public const string HeaderName = "X-Demo-Password";
    public const string ConfigKey = "Demo:Password";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var expected = configuration[ConfigKey];
        if (string.IsNullOrEmpty(expected)) return await next(context);

        var provided = context.HttpContext.Request.Headers[HeaderName].ToString();
        if (!WriteKeyFilter.KeysMatch(expected, provided))
            return Results.Problem("That password isn't right. It's on the resume that brought you here.",
                statusCode: StatusCodes.Status401Unauthorized);

        return await next(context);
    }
}
