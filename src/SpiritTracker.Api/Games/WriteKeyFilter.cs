using System.Security.Cryptography;
using System.Text;

namespace SpiritTracker.Api.Games;

/// <summary>
/// Optional protection for a public deployment: when WriteProtection:Key is set, adding or
/// deleting games needs the header <c>X-Write-Key</c> with that value. Reading stays open.
/// When the key is not set (local development, CI), writes are open.
/// </summary>
public sealed class WriteKeyFilter(IConfiguration configuration) : IEndpointFilter
{
    public const string HeaderName = "X-Write-Key";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var expected = configuration["WriteProtection:Key"];
        if (string.IsNullOrEmpty(expected)) return await next(context);

        var provided = context.HttpContext.Request.Headers[HeaderName].ToString();
        if (!KeysMatch(expected, provided))
            return Results.Problem("This tracker is read-only without the write key.",
                statusCode: StatusCodes.Status401Unauthorized);

        return await next(context);
    }

    public static bool KeysMatch(string expected, string? provided) =>
        !string.IsNullOrEmpty(provided) &&
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)),
            SHA256.HashData(Encoding.UTF8.GetBytes(provided)));
}
