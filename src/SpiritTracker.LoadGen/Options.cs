namespace SpiritTracker.LoadGen;

/// <summary>Shape of a load test run. Defaults suit the 2-core homelab node.</summary>
public sealed class LoadTestOptions
{
    public const string Section = "LoadTest";

    /// <summary>The API's internal-only work endpoint, reached through its Kubernetes Service.</summary>
    public string TargetUrl { get; set; } = "http://localhost:8090/internal/work";

    public double BaselineRps { get; set; } = 3;
    public double PeakRps { get; set; } = 30;
    public int WarmupSeconds { get; set; } = 20;
    public int RampSeconds { get; set; } = 60;
    public int HoldSeconds { get; set; } = 100;

    /// <summary>Requests allowed in flight at once. Beyond this, requests are shed (counted, not sent).</summary>
    public int MaxInFlight { get; set; } = 48;

    /// <summary>Pause after a run before another can start, so the scale-down is visible.</summary>
    public int CooldownSeconds { get; set; } = 30;

    public int RequestTimeoutSeconds { get; set; } = 5;
}

/// <summary>What to watch in the cluster.</summary>
public sealed class ClusterOptions
{
    public const string Section = "Cluster";

    /// <summary>Defaults to the namespace this pod runs in.</summary>
    public string? Namespace { get; set; }
    public string Deployment { get; set; } = "api";
    public string Autoscaler { get; set; } = "api";
    public string PodSelector { get; set; } = "app.kubernetes.io/name=api";

    /// <summary>Optional label for the dashboard, e.g. "k3s on a Proxmox server at home".</summary>
    public string? Platform { get; set; }

    public int SampleSeconds { get; set; } = 2;
    public int HistoryMinutes { get; set; } = 6;
}
