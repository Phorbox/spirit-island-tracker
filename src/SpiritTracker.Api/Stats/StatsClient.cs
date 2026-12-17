using SpiritTracker.Contracts;

namespace SpiritTracker.Api.Stats;

/// <summary>Reads stats from the separate stats service (which builds them from Kafka events).</summary>
public sealed class StatsClient(HttpClient http)
{
    public async Task<StatsResponse?> GetAsync(CancellationToken ct) =>
        await http.GetFromJsonAsync<StatsResponse>("stats", ct);
}
