using System.Text.Json;
using Microsoft.Extensions.Options;
using SpiritTracker.LoadGen.Kubernetes;

namespace SpiritTracker.LoadGen;

/// <summary>One point on the dashboard's timeline.</summary>
public sealed record HistoryPoint(
    long T,               // Unix milliseconds
    double Rps,
    double TargetRps,
    double? P95Ms,
    double Failed,        // errors + shed requests per second
    int Ready,
    int Desired,
    int? CpuPercent);     // average CPU as a % of the pods' request, as the autoscaler sees it

public sealed record DemoStatus(
    DateTimeOffset Now,
    RunStatus Run,
    TrafficSnapshot Traffic,
    ClusterView Cluster,
    IReadOnlyList<HistoryPoint> History);

/// <summary>
/// Samples the cluster and the traffic every few seconds and keeps a short history. The
/// dashboard reads this cached view, so the number of people watching doesn't change how
/// often the Kubernetes API is called.
/// </summary>
public sealed class ClusterMonitor(
    IOptions<ClusterOptions> options,
    LoadGenerator generator,
    TrafficRecorder traffic,
    TimeProvider time,
    ILogger<ClusterMonitor> logger) : BackgroundService
{
    private readonly ClusterOptions _options = options.Value;
    private readonly Lock _gate = new();
    private readonly Queue<HistoryPoint> _history = new();
    private TrafficSnapshot _traffic = TrafficSnapshot.Empty;
    private ClusterView _cluster = ClusterView.Unavailable("Starting up…");
    private string? _lastProblem;

    public DemoStatus GetStatus()
    {
        lock (_gate)
            return new DemoStatus(time.GetUtcNow(), generator.GetStatus(), _traffic, _cluster, _history.ToArray());
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var kube = KubeApi.TryCreateInCluster(_options.Namespace);
        var platform = kube is null ? _options.Platform : await DescribePlatformAsync(kube, stoppingToken);
        if (kube is null)
            logger.LogInformation("Not running in Kubernetes; the dashboard will show traffic only");

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, _options.SampleSeconds)));
        do
        {
            try
            {
                var cluster = kube is null
                    ? ClusterView.Unavailable(
                        "Not running on Kubernetes here (this is Docker Compose), so there is no autoscaler to watch. The load test still runs.",
                        platform)
                    : await ReadClusterAsync(kube, platform, stoppingToken);
                Record(cluster);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Sampling failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    private void Record(ClusterView cluster)
    {
        var snapshot = traffic.Snapshot();
        var run = generator.GetStatus();
        var live = cluster.Pods.Where(p => p.Status != "Terminating").ToList();
        var point = new HistoryPoint(
            T: time.GetUtcNow().ToUnixTimeMilliseconds(),
            Rps: snapshot.Rps,
            TargetRps: run.TargetRps,
            P95Ms: snapshot.P95Ms,
            Failed: Math.Round(snapshot.ErrorsPerSecond + snapshot.ShedPerSecond, 1),
            Ready: live.Count(p => p.Ready),
            Desired: cluster.Autoscaler?.DesiredReplicas ?? live.Count,
            CpuPercent: cluster.Autoscaler?.CurrentCpuPercent ?? AverageCpuPercent(live));

        var keep = (int)(TimeSpan.FromMinutes(_options.HistoryMinutes) / TimeSpan.FromSeconds(Math.Max(1, _options.SampleSeconds)));
        lock (_gate)
        {
            _traffic = snapshot;
            _cluster = cluster;
            _history.Enqueue(point);
            while (_history.Count > keep) _history.Dequeue();
        }
    }

    public static int? AverageCpuPercent(IEnumerable<PodView> pods)
    {
        var measured = pods
            .Where(p => p.Ready && p.CpuMillicores is not null && p.CpuRequestMillicores is > 0)
            .Select(p => p.CpuMillicores!.Value / p.CpuRequestMillicores!.Value * 100)
            .ToList();
        return measured.Count == 0 ? null : (int)Math.Round(measured.Average());
    }

    private async Task<ClusterView> ReadClusterAsync(KubeApi kube, string? platform, CancellationToken ct)
    {
        var ns = kube.Namespace;
        var selector = Uri.EscapeDataString(_options.PodSelector);

        var podsTask = TryGetAsync(kube, $"/api/v1/namespaces/{ns}/pods?labelSelector={selector}", ct);
        var hpaTask = TryGetAsync(kube, $"/apis/autoscaling/v2/namespaces/{ns}/horizontalpodautoscalers/{_options.Autoscaler}", ct);
        var metricsTask = TryGetAsync(kube, $"/apis/metrics.k8s.io/v1beta1/namespaces/{ns}/pods?labelSelector={selector}", ct);
        var eventsTask = TryGetAsync(kube, $"/api/v1/namespaces/{ns}/events", ct);
        await Task.WhenAll(podsTask, hpaTask, metricsTask, eventsTask);

        var (pods, podsError) = podsTask.Result;
        if (pods is null)
            return ClusterView.Unavailable($"Can't read the cluster right now ({podsError}).", platform);

        var podViews = ClusterParser.ParsePods(pods.Value);
        if (metricsTask.Result.Json is { } metrics) podViews = ClusterParser.WithMetrics(podViews, metrics);

        var autoscaler = hpaTask.Result.Json is { } hpa ? ClusterParser.ParseAutoscaler(hpa) : null;
        var events = eventsTask.Result.Json is { } ev
            ? ClusterParser.ParseEvents(ev, _options.Deployment, _options.Autoscaler)
            : [];

        var problem = hpaTask.Result.Error ?? metricsTask.Result.Error ?? eventsTask.Result.Error;
        if (problem != _lastProblem)
        {
            if (problem is not null) logger.LogWarning("Partial cluster data: {Problem}", problem);
            _lastProblem = problem;
        }

        return new ClusterView(true, null, ns, platform, autoscaler, podViews, events);
    }

    private static async Task<(JsonElement? Json, string? Error)> TryGetAsync(KubeApi kube, string path, CancellationToken ct)
    {
        try
        {
            return (await kube.GetAsync(path, ct), null);
        }
        catch (KubeApiException ex)
        {
            return (null, ex.Message);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return (null, ex.Message);
        }
    }

    // "v1.37.4+k3s1" -> "k3s v1.37.4"; "v1.33.1-eks-..." -> "Amazon EKS v1.33.1".
    private async Task<string?> DescribePlatformAsync(KubeApi kube, CancellationToken ct)
    {
        string? version = null;
        try
        {
            var info = await kube.GetAsync("/version", ct);
            version = info.GetProperty("gitVersion").GetString();
        }
        catch (Exception ex) when (ex is KubeApiException or HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Couldn't read the Kubernetes version");
        }
        return DescribePlatform(_options.Platform, version);
    }

    public static string? DescribePlatform(string? configured, string? gitVersion)
    {
        string? detected = null;
        if (gitVersion is not null)
        {
            var plain = gitVersion.Split('+', '-')[0];
            detected = gitVersion.Contains("k3s", StringComparison.OrdinalIgnoreCase) ? $"k3s {plain}"
                : gitVersion.Contains("-eks-", StringComparison.OrdinalIgnoreCase) ? $"Amazon EKS {plain}"
                : $"Kubernetes {plain}";
        }
        if (string.IsNullOrWhiteSpace(configured)) return detected;
        return detected is null ? configured : $"{configured} ({detected})";
    }
}
