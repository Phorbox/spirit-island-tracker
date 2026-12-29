using Microsoft.Extensions.Options;
using SpiritTracker.LoadGen;

// The load generator behind the /demo page: runs a short load test against the API on
// request, and watches the API's autoscaler, pods and events through the Kubernetes API.
// It runs as a single replica outside the deployment it loads, so scaling never moves it.
var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<LoadTestOptions>(builder.Configuration.GetSection(LoadTestOptions.Section));
builder.Services.Configure<ClusterOptions>(builder.Configuration.GetSection(ClusterOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<TrafficRecorder>();
builder.Services.AddSingleton<LoadGenerator>();
builder.Services.AddSingleton<ClusterMonitor>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ClusterMonitor>());
builder.Services.AddProblemDetails();

// A Kubernetes Service balances connections, not requests. Kept-alive connections would
// stay pinned to the pods that existed when they opened, and new replicas would sit idle.
// Recycling connections every second spreads the load onto new pods as they become ready.
builder.Services.AddHttpClient(LoadGenerator.HttpClientName, (sp, c) =>
        c.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<LoadTestOptions>>().Value.RequestTimeoutSeconds))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromSeconds(1),
        ConnectTimeout = TimeSpan.FromSeconds(2),
    });

var app = builder.Build();
app.UseExceptionHandler();

app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));
app.MapGet("/readyz", () => Results.Ok(new { status = "ready" }));

app.MapGet("/status", (ClusterMonitor monitor) => monitor.GetStatus());

app.MapPost("/runs", (LoadGenerator generator, ClusterMonitor monitor) => generator.TryStart() switch
{
    StartResult.Started => Results.Accepted("/status", monitor.GetStatus()),
    StartResult.AlreadyRunning => Results.Problem("A load test is already running. Watch it below.",
        statusCode: StatusCodes.Status409Conflict),
    _ => Results.Problem("The last test just finished. The next one can start in a few seconds.",
        statusCode: StatusCodes.Status409Conflict),
});

app.Run();

public partial class Program;
