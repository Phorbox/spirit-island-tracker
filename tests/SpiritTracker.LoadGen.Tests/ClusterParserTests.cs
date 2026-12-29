using System.Text.Json;
using SpiritTracker.LoadGen;
using SpiritTracker.LoadGen.Kubernetes;

namespace SpiritTracker.LoadGen.Tests;

public class ClusterParserTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    // Trimmed from `kubectl get pods -o json` on the homelab cluster during a scale-up.
    private const string Pods = """
        { "items": [
          { "metadata": { "name": "api-7d9-b", "creationTimestamp": "2026-12-29T22:01:30Z" },
            "spec": { "containers": [ { "name": "api", "resources": { "requests": { "cpu": "100m", "memory": "96Mi" } } } ] },
            "status": { "phase": "Pending",
              "conditions": [ { "type": "PodScheduled", "status": "True" } ],
              "containerStatuses": [ { "name": "api", "ready": false, "state": { "waiting": { "reason": "ContainerCreating" } } } ] } },
          { "metadata": { "name": "api-7d9-a", "creationTimestamp": "2026-12-29T21:00:00Z" },
            "spec": { "containers": [ { "name": "api", "resources": { "requests": { "cpu": "100m" } } } ] },
            "status": { "phase": "Running",
              "conditions": [ { "type": "Ready", "status": "True" }, { "type": "PodScheduled", "status": "True" } ],
              "containerStatuses": [ { "name": "api", "ready": true, "state": { "running": {} } } ] } },
          { "metadata": { "name": "api-7d9-c", "creationTimestamp": "2026-12-29T22:01:40Z" },
            "spec": { "containers": [ { "name": "api", "resources": { "requests": { "cpu": "0.1" } } } ] },
            "status": { "phase": "Running",
              "conditions": [ { "type": "Ready", "status": "False" } ],
              "containerStatuses": [ { "name": "api", "ready": false, "state": { "running": {} } } ] } },
          { "metadata": { "name": "api-7d9-d", "creationTimestamp": "2026-12-29T22:01:45Z" },
            "spec": { "containers": [ { "name": "api" } ] },
            "status": { "phase": "Pending", "conditions": [ { "type": "PodScheduled", "status": "False" } ] } },
          { "metadata": { "name": "api-6c1-z", "creationTimestamp": "2026-12-29T20:00:00Z", "deletionTimestamp": "2026-12-29T22:02:00Z" },
            "spec": { "containers": [ { "name": "api" } ] },
            "status": { "phase": "Running", "conditions": [ { "type": "Ready", "status": "True" } ] } }
        ] }
        """;

    [Fact]
    public void Pods_get_kubectl_style_statuses_oldest_first()
    {
        var pods = ClusterParser.ParsePods(Json(Pods));

        Assert.Equal(["api-6c1-z", "api-7d9-a", "api-7d9-b", "api-7d9-c", "api-7d9-d"], pods.Select(p => p.Name));
        Assert.Equal(["Terminating", "Ready", "ContainerCreating", "Starting", "Unschedulable"], pods.Select(p => p.Status));
        Assert.Equal([false, true, false, false, false], pods.Select(p => p.Ready));
        Assert.Equal(100, pods[1].CpuRequestMillicores);
        Assert.Equal(100, pods[3].CpuRequestMillicores);
        Assert.Null(pods[4].CpuRequestMillicores);
    }

    [Fact]
    public void Metrics_are_matched_to_pods_by_name()
    {
        var pods = ClusterParser.ParsePods(Json(Pods));
        var metrics = Json("""
            { "items": [ { "metadata": { "name": "api-7d9-a" },
                           "containers": [ { "name": "api", "usage": { "cpu": "84123456n", "memory": "90112Ki" } } ] } ] }
            """);

        var merged = ClusterParser.WithMetrics(pods, metrics);
        var a = merged.Single(p => p.Name == "api-7d9-a");
        Assert.Equal(84.1, a.CpuMillicores);
        Assert.Equal(88, a.MemoryMiB);
        Assert.Null(merged.Single(p => p.Name == "api-7d9-b").CpuMillicores);
        Assert.Equal(84, ClusterMonitor.AverageCpuPercent(merged));
    }

    [Fact]
    public void Autoscaler_reads_replicas_and_cpu()
    {
        var hpa = ClusterParser.ParseAutoscaler(Json("""
            { "spec": { "minReplicas": 1, "maxReplicas": 6,
                        "metrics": [ { "type": "Resource", "resource": { "name": "cpu", "target": { "type": "Utilization", "averageUtilization": 70 } } } ] },
              "status": { "currentReplicas": 2, "desiredReplicas": 4, "lastScaleTime": "2026-12-29T22:01:29Z",
                          "currentMetrics": [ { "type": "Resource", "resource": { "name": "cpu", "current": { "averageUtilization": 155, "averageValue": "155m" } } } ] } }
            """));

        Assert.Equal(new AutoscalerView(1, 6, 2, 4, 70, 155, DateTimeOffset.Parse("2026-12-29T22:01:29Z")), hpa);
    }

    [Fact]
    public void Autoscaler_without_status_yet_has_zero_replicas()
    {
        var hpa = ClusterParser.ParseAutoscaler(Json("""{ "spec": { "maxReplicas": 6 } }"""));
        Assert.Equal(new AutoscalerView(1, 6, 0, 0, null, null, null), hpa);
    }

    [Fact]
    public void Events_keep_scaling_activity_newest_first()
    {
        var events = ClusterParser.ParseEvents(Json("""
            { "items": [
              { "metadata": { "creationTimestamp": "2026-12-29T22:01:29Z" }, "involvedObject": { "kind": "HorizontalPodAutoscaler", "name": "api" },
                "type": "Normal", "reason": "SuccessfulRescale", "message": "New size: 3; reason: cpu resource utilization (percentage of request) above target",
                "lastTimestamp": "2026-12-29T22:01:29Z", "count": 1 },
              { "metadata": { "creationTimestamp": "2026-12-29T22:01:30Z" }, "involvedObject": { "kind": "Deployment", "name": "api" },
                "reason": "ScalingReplicaSet", "message": "Scaled up replica set api-7d9 from 1 to 3", "lastTimestamp": "2026-12-29T22:01:30Z" },
              { "metadata": { "creationTimestamp": "2026-12-29T22:01:31Z" }, "involvedObject": { "kind": "Pod", "name": "api-7d9-b" },
                "reason": "Pulled", "message": "Container image already present", "lastTimestamp": "2026-12-29T22:01:31Z" },
              { "metadata": { "creationTimestamp": "2026-12-29T22:01:32Z" }, "involvedObject": { "kind": "Pod", "name": "api-7d9-b" },
                "reason": "Started", "message": "Started container api", "lastTimestamp": "2026-12-29T22:01:32Z" },
              { "metadata": { "creationTimestamp": "2026-12-29T22:01:33Z" }, "involvedObject": { "kind": "Pod", "name": "stats-5f-x" },
                "reason": "Started", "message": "Started container stats", "lastTimestamp": "2026-12-29T22:01:33Z" },
              { "metadata": { "creationTimestamp": "2026-12-29T22:01:34Z" }, "involvedObject": { "kind": "Pod", "name": "api-7d9-c" },
                "reason": "Scheduled", "message": "Successfully assigned spirit-tracker/api-7d9-c to k3s-cp-1",
                "eventTime": "2026-12-29T22:01:34.123456Z" }
            ] }
            """), deployment: "api", autoscaler: "api");

        Assert.Equal(["Scheduled", "Started", "ScalingReplicaSet", "SuccessfulRescale"], events.Select(e => e.Reason));
        Assert.Equal("Normal", events[2].Type);
        Assert.Equal(1, events[2].Count);
    }

    [Theory]
    [InlineData("250m", 250)]
    [InlineData("1", 1000)]
    [InlineData("0.5", 500)]
    [InlineData("1500000n", 1.5)]
    [InlineData("2500u", 2.5)]
    public void Cpu_quantities(string quantity, double millicores) =>
        Assert.Equal(millicores, ClusterParser.ParseCpuMillicores(quantity), precision: 6);

    [Theory]
    [InlineData("96Mi", 96)]
    [InlineData("1Gi", 1024)]
    [InlineData("2048Ki", 2)]
    [InlineData("1048576", 1)]
    [InlineData("1M", 0.95367431640625)]
    public void Memory_quantities(string quantity, double mib) =>
        Assert.Equal(mib, ClusterParser.ParseMemoryMiB(quantity), precision: 6);

    [Theory]
    [InlineData(null, "v1.37.4+k3s1", "k3s v1.37.4")]
    [InlineData(null, "v1.33.5-eks-113cf36", "Amazon EKS v1.33.5")]
    [InlineData(null, "v1.33.2", "Kubernetes v1.33.2")]
    [InlineData("Proxmox homelab", "v1.37.4+k3s1", "Proxmox homelab (k3s v1.37.4)")]
    [InlineData("Proxmox homelab", null, "Proxmox homelab")]
    [InlineData(null, null, null)]
    public void Platform_description(string? configured, string? version, string? expected) =>
        Assert.Equal(expected, ClusterMonitor.DescribePlatform(configured, version));
}
