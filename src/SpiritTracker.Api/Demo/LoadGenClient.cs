namespace SpiritTracker.Api.Demo;

/// <summary>Passes /api/demo requests through to the load generator service.</summary>
public sealed class LoadGenClient(HttpClient http, ILogger<LoadGenClient> logger)
{
    public async Task<IResult> ForwardAsync(HttpMethod method, string path, CancellationToken ct)
    {
        if (http.BaseAddress is null)
            return Results.Problem("The load demo isn't set up on this deployment.",
                statusCode: StatusCodes.Status503ServiceUnavailable);

        try
        {
            using var response = await http.SendAsync(new HttpRequestMessage(method, path), ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/json";
            return Results.Content(body, contentType, statusCode: (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Load generator unavailable");
            return Results.Problem("The load generator is unavailable right now.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}
