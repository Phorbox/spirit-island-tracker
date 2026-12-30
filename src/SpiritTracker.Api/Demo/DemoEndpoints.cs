using System.Diagnostics;
using System.Security.Cryptography;

namespace SpiritTracker.Api.Demo;

public sealed class DemoOptions
{
    public const string Section = "Demo";

    /// <summary>
    /// Port that serves /internal/work. The Kubernetes Service exposes it inside the cluster
    /// only (the tunnel and Ingress use 8080), and a NetworkPolicy limits it to the load generator.
    /// </summary>
    public int InternalPort { get; set; } = 8090;

    /// <summary>
    /// SHA-256 rounds per request: about 9 ms of CPU on the homelab's i5-8500. With the
    /// 30 requests/s peak that is ~0.3 core, which the autoscaler spreads over 4-5 replicas.
    /// </summary>
    public int WorkIterations { get; set; } = 2500;
}

public static class DemoEndpoints
{
    public static void MapDemoEndpoints(this WebApplication app)
    {
        var options = app.Configuration.GetSection(DemoOptions.Section).Get<DemoOptions>() ?? new DemoOptions();

        // The page: /demo is easier to hand out than /demo.html.
        app.MapGet("/demo", () => Results.Redirect("/demo.html"));

        // CPU-bound work for the load test. No database access, so only the API pods heat up.
        app.MapGet("/internal/work", () =>
            {
                var watch = Stopwatch.StartNew();
                var digest = CpuWork.Run(options.WorkIterations);
                return Results.Ok(new
                {
                    pod = Environment.MachineName,
                    cpuMs = Math.Round(watch.Elapsed.TotalMilliseconds, 2),
                    digest = Convert.ToHexString(digest, 0, 4),
                });
            })
            .AddEndpointFilter(async (context, next) =>
                context.HttpContext.Connection.LocalPort == options.InternalPort
                    ? await next(context)
                    : Results.NotFound())
            .ExcludeFromDescription();

        // The dashboard's data comes from the load generator service.
        var demo = app.MapGroup("/api/demo");
        demo.MapGet("/status", (LoadGenClient loadGen, CancellationToken ct) =>
            loadGen.ForwardAsync(HttpMethod.Get, "status", ct));
        demo.MapPost("/runs", (LoadGenClient loadGen, CancellationToken ct) =>
            loadGen.ForwardAsync(HttpMethod.Post, "runs", ct))
            .AddEndpointFilter<DemoPasswordFilter>();
    }
}

public static class CpuWork
{
    /// <summary>Hashes a 1 KB buffer repeatedly, feeding each digest back in.</summary>
    public static byte[] Run(int iterations)
    {
        Span<byte> buffer = stackalloc byte[1024];
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        for (var i = 0; i < buffer.Length; i++) buffer[i] = (byte)i;

        for (var i = 0; i < iterations; i++)
        {
            SHA256.HashData(buffer, digest);
            digest.CopyTo(buffer);
        }
        return digest.ToArray();
    }
}
