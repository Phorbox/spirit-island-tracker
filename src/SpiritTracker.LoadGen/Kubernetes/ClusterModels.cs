using System.Globalization;
using System.Text.Json;

namespace SpiritTracker.LoadGen.Kubernetes;

public sealed record PodView(
    string Name,
    string Status,        // Ready | Starting | ContainerCreating | Pending | Terminating | ...
    bool Ready,
    DateTimeOffset? CreatedAt,
    double? CpuRequestMillicores,
    double? CpuMillicores,
    double? MemoryMiB);

public sealed record AutoscalerView(
    int MinReplicas,
    int MaxReplicas,
    int CurrentReplicas,
    int DesiredReplicas,
    int? TargetCpuPercent,
    int? CurrentCpuPercent,
    DateTimeOffset? LastScaleTime);

public sealed record EventView(DateTimeOffset Time, string Kind, string Name, string Type, string Reason, string Message, int Count);

public sealed record ClusterView(
    bool Available,
    string? Message,
    string? Namespace,
    string? Platform,
    AutoscalerView? Autoscaler,
    IReadOnlyList<PodView> Pods,
    IReadOnlyList<EventView> Events)
{
    public static ClusterView Unavailable(string message, string? platform = null) =>
        new(false, message, null, platform, null, [], []);
}

/// <summary>Turns Kubernetes API JSON into the small views the dashboard needs.</summary>
public static class ClusterParser
{
    public static IReadOnlyList<PodView> ParsePods(JsonElement podList)
    {
        var pods = new List<PodView>();
        foreach (var pod in Items(podList))
        {
            var meta = pod.GetProperty("metadata");
            var (status, ready) = PodStatus(pod);
            double? cpuRequest = null;
            if (pod.TryGetProperty("spec", out var spec) && spec.TryGetProperty("containers", out var containers))
            {
                foreach (var c in containers.EnumerateArray())
                {
                    var request = Path(c, "resources", "requests", "cpu");
                    if (request is { ValueKind: JsonValueKind.String } r)
                        cpuRequest = (cpuRequest ?? 0) + ParseCpuMillicores(r.GetString()!);
                }
            }
            pods.Add(new PodView(
                meta.GetProperty("name").GetString()!, status, ready,
                Timestamp(meta, "creationTimestamp"), cpuRequest, null, null));
        }
        return pods.OrderBy(p => p.CreatedAt).ThenBy(p => p.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>A short, human status like the STATUS column of <c>kubectl get pods</c>.</summary>
    public static (string Status, bool Ready) PodStatus(JsonElement pod)
    {
        var meta = pod.GetProperty("metadata");
        if (meta.TryGetProperty("deletionTimestamp", out var deleting) && deleting.ValueKind == JsonValueKind.String)
            return ("Terminating", false);

        if (!pod.TryGetProperty("status", out var status)) return ("Pending", false);
        var phase = status.TryGetProperty("phase", out var p) ? p.GetString() ?? "Unknown" : "Unknown";

        var ready = false;
        var scheduled = true;
        if (status.TryGetProperty("conditions", out var conditions))
        {
            foreach (var c in conditions.EnumerateArray())
            {
                var type = c.GetProperty("type").GetString();
                var isTrue = c.GetProperty("status").GetString() == "True";
                if (type == "Ready") ready = isTrue;
                if (type == "PodScheduled") scheduled = isTrue;
            }
        }

        if (status.TryGetProperty("containerStatuses", out var containers))
        {
            foreach (var c in containers.EnumerateArray())
            {
                if (Path(c, "state", "waiting", "reason") is { ValueKind: JsonValueKind.String } waiting)
                    return (waiting.GetString()!, false);
            }
        }

        return phase switch
        {
            "Running" => ready ? ("Ready", true) : ("Starting", false),
            "Pending" => (scheduled ? "ContainerCreating" : "Unschedulable", false),
            _ => (phase, false),
        };
    }

    /// <summary>Adds CPU and memory from the metrics API (<c>metrics.k8s.io</c> PodMetricsList).</summary>
    public static IReadOnlyList<PodView> WithMetrics(IReadOnlyList<PodView> pods, JsonElement podMetricsList)
    {
        var usage = new Dictionary<string, (double Cpu, double Mem)>(StringComparer.Ordinal);
        foreach (var item in Items(podMetricsList))
        {
            double cpu = 0, mem = 0;
            foreach (var c in item.GetProperty("containers").EnumerateArray())
            {
                var u = c.GetProperty("usage");
                if (u.TryGetProperty("cpu", out var cv)) cpu += ParseCpuMillicores(cv.GetString()!);
                if (u.TryGetProperty("memory", out var mv)) mem += ParseMemoryMiB(mv.GetString()!);
            }
            usage[item.GetProperty("metadata").GetProperty("name").GetString()!] = (cpu, mem);
        }

        return pods.Select(p => usage.TryGetValue(p.Name, out var u)
            ? p with { CpuMillicores = Math.Round(u.Cpu, 1), MemoryMiB = Math.Round(u.Mem, 1) }
            : p).ToList();
    }

    public static AutoscalerView ParseAutoscaler(JsonElement hpa)
    {
        var spec = hpa.GetProperty("spec");
        var status = hpa.TryGetProperty("status", out var s) ? s : default;

        int? targetCpu = null, currentCpu = null;
        if (spec.TryGetProperty("metrics", out var metrics))
        {
            foreach (var m in metrics.EnumerateArray())
            {
                if (Path(m, "resource", "name")?.GetString() == "cpu"
                    && Path(m, "resource", "target", "averageUtilization") is { ValueKind: JsonValueKind.Number } t)
                    targetCpu = t.GetInt32();
            }
        }
        if (status.ValueKind == JsonValueKind.Object && status.TryGetProperty("currentMetrics", out var current))
        {
            foreach (var m in current.EnumerateArray())
            {
                if (Path(m, "resource", "name")?.GetString() == "cpu"
                    && Path(m, "resource", "current", "averageUtilization") is { ValueKind: JsonValueKind.Number } c)
                    currentCpu = c.GetInt32();
            }
        }

        return new AutoscalerView(
            MinReplicas: spec.TryGetProperty("minReplicas", out var min) ? min.GetInt32() : 1,
            MaxReplicas: spec.GetProperty("maxReplicas").GetInt32(),
            CurrentReplicas: Int(status, "currentReplicas"),
            DesiredReplicas: Int(status, "desiredReplicas"),
            TargetCpuPercent: targetCpu,
            CurrentCpuPercent: currentCpu,
            LastScaleTime: status.ValueKind == JsonValueKind.Object ? Timestamp(status, "lastScaleTime") : null);
    }

    // Pod events worth showing; the rest (Pulling, Pulled, Created...) is noise on a dashboard.
    private static readonly HashSet<string> PodReasons =
        ["Scheduled", "Started", "Killing", "Unhealthy", "FailedScheduling", "BackOff", "Failed"];

    /// <summary>Scaling-related events for the deployment, newest first.</summary>
    public static IReadOnlyList<EventView> ParseEvents(JsonElement eventList, string deployment, string autoscaler, int max = 20)
    {
        var events = new List<EventView>();
        foreach (var e in Items(eventList))
        {
            var involved = e.GetProperty("involvedObject");
            var kind = involved.TryGetProperty("kind", out var k) ? k.GetString() ?? "" : "";
            var name = involved.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            var reason = e.TryGetProperty("reason", out var r) ? r.GetString() ?? "" : "";

            var relevant = kind switch
            {
                "HorizontalPodAutoscaler" => name == autoscaler,
                "Deployment" => name == deployment,
                "ReplicaSet" => name.StartsWith(deployment + "-", StringComparison.Ordinal),
                "Pod" => name.StartsWith(deployment + "-", StringComparison.Ordinal) && PodReasons.Contains(reason),
                _ => false,
            };
            if (!relevant) continue;

            var at = Timestamp(e, "lastTimestamp") ?? Timestamp(e, "eventTime") ?? Timestamp(e, "firstTimestamp")
                     ?? Timestamp(e.GetProperty("metadata"), "creationTimestamp");
            if (at is null) continue;

            events.Add(new EventView(at.Value, kind, name,
                e.TryGetProperty("type", out var t) ? t.GetString() ?? "Normal" : "Normal",
                reason,
                e.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "",
                e.TryGetProperty("count", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : 1));
        }
        return events.OrderByDescending(e => e.Time).Take(max).ToList();
    }

    /// <summary>Kubernetes CPU quantity to millicores: "250m", "1", "0.5", "1234567n", "1500u".</summary>
    public static double ParseCpuMillicores(string quantity)
    {
        var q = quantity.Trim();
        return q[^1] switch
        {
            'n' => Number(q[..^1]) / 1_000_000,
            'u' => Number(q[..^1]) / 1_000,
            'm' => Number(q[..^1]),
            _ => Number(q) * 1000,
        };
    }

    /// <summary>Kubernetes memory quantity to MiB: "83456Ki", "96Mi", "1Gi", "100000000".</summary>
    public static double ParseMemoryMiB(string quantity)
    {
        var q = quantity.Trim();
        string[] suffixes = ["Ki", "Mi", "Gi", "k", "M", "G"];
        double[] bytes = [1024, 1024 * 1024, 1024 * 1024 * 1024, 1e3, 1e6, 1e9];
        for (var i = 0; i < suffixes.Length; i++)
        {
            if (q.EndsWith(suffixes[i], StringComparison.Ordinal))
                return Number(q[..^suffixes[i].Length]) * bytes[i] / (1024 * 1024);
        }
        return Number(q) / (1024 * 1024);
    }

    private static double Number(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static IEnumerable<JsonElement> Items(JsonElement list) =>
        list.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray()
            : [];

    private static JsonElement? Path(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element)) return null;
        }
        return element;
    }

    private static int Int(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetInt32()
            : 0;

    private static DateTimeOffset? Timestamp(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t)
            ? t
            : null;
}
