using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace SpiritTracker.LoadGen.Kubernetes;

/// <summary>
/// Minimal read-only client for the Kubernetes API, using the pod's service account: its
/// token (re-read regularly, since Kubernetes rotates it) and the cluster CA. RBAC limits
/// this service to reading pods, events, the autoscaler and pod metrics in its namespace.
/// </summary>
public sealed class KubeApi : IDisposable
{
    private const string ServiceAccountDir = "/var/run/secrets/kubernetes.io/serviceaccount";
    private static readonly TimeSpan TokenRefresh = TimeSpan.FromMinutes(1);

    private readonly HttpClient _http;
    private readonly string _tokenPath;
    private string _token = "";
    private DateTime _tokenReadAt = DateTime.MinValue;

    private KubeApi(HttpClient http, string tokenPath, string ns)
    {
        _http = http;
        _tokenPath = tokenPath;
        Namespace = ns;
    }

    public string Namespace { get; }

    /// <summary>Null when not running inside a Kubernetes pod (e.g. under Docker Compose).</summary>
    public static KubeApi? TryCreateInCluster(string? namespaceOverride)
    {
        var tokenPath = Path.Combine(ServiceAccountDir, "token");
        var caPath = Path.Combine(ServiceAccountDir, "ca.crt");
        if (Environment.GetEnvironmentVariable("KUBERNETES_SERVICE_HOST") is null
            || !File.Exists(tokenPath) || !File.Exists(caPath))
        {
            return null;
        }

        var ns = namespaceOverride;
        if (string.IsNullOrWhiteSpace(ns))
            ns = File.ReadAllText(Path.Combine(ServiceAccountDir, "namespace")).Trim();

        var ca = X509Certificate2.CreateFromPem(File.ReadAllText(caPath));
        var handler = new SocketsHttpHandler
        {
            SslOptions = new SslClientAuthenticationOptions
            {
                RemoteCertificateValidationCallback = (_, cert, _, errors) => TrustedByClusterCa(ca, cert, errors),
            },
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://kubernetes.default.svc"),
            Timeout = TimeSpan.FromSeconds(5),
        };
        return new KubeApi(http, tokenPath, ns);
    }

    public async Task<JsonElement> GetAsync(string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CurrentToken());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new KubeApiException((int)response.StatusCode, path);

        await using var body = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(body, cancellationToken: ct);
        return doc.RootElement.Clone();
    }

    public void Dispose() => _http.Dispose();

    private string CurrentToken()
    {
        if (DateTime.UtcNow - _tokenReadAt > TokenRefresh)
        {
            _token = File.ReadAllText(_tokenPath).Trim();
            _tokenReadAt = DateTime.UtcNow;
        }
        return _token;
    }

    // The API server's certificate is signed by the cluster's own CA, which the OS doesn't trust.
    private static bool TrustedByClusterCa(X509Certificate2 ca, X509Certificate? cert, SslPolicyErrors errors)
    {
        if (errors == SslPolicyErrors.None) return true;
        if (cert is null || errors != SslPolicyErrors.RemoteCertificateChainErrors) return false;

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(ca);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        using var leaf = X509CertificateLoader.LoadCertificate(cert.GetRawCertData());
        return chain.Build(leaf);
    }
}

public sealed class KubeApiException(int statusCode, string path)
    : Exception($"Kubernetes API returned {statusCode} for {path}")
{
    public int StatusCode { get; } = statusCode;
}
