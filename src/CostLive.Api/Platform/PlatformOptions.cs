namespace CostLive.Api.Platform;

/// <summary>
/// <c>Redis:*</c> (spec 08 §7). Off unless <see cref="ConnectionString"/> is set: then SignalR uses Redis as its
/// backplane and every project's live state is owned by exactly one API instance through a Redis lease.
/// </summary>
public sealed class RedisOptions
{
    public const string Section = "Redis";

    public string? ConnectionString { get; set; }

    /// <summary>Prefix for backplane channels and lease keys, so several environments can share one Redis.</summary>
    public string KeyPrefix { get; set; } = "costlive";

    /// <summary>Project owner lease time to live. The owner renews it every third of this.</summary>
    public int OwnerLeaseSeconds { get; set; } = 30;

    /// <summary>An owned project with no live traffic for this long is released so another instance may take it.</summary>
    public int OwnerIdleSeconds { get; set; } = 600;

    public bool Enabled => !string.IsNullOrWhiteSpace(ConnectionString);
}

/// <summary><c>Telemetry:*</c>. Traces and metrics are exported only when an OTLP endpoint is configured.</summary>
public sealed class TelemetryOptions
{
    public const string Section = "Telemetry";

    /// <summary>OTLP endpoint, e.g. <c>http://otel-collector:4317</c>. The standard <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> also works.</summary>
    public string? OtlpEndpoint { get; set; }

    /// <summary><c>grpc</c> (default) or <c>http/protobuf</c>.</summary>
    public string OtlpProtocol { get; set; } = "grpc";

    public string ServiceName { get; set; } = "costlive-api";
}

/// <summary><c>RateLimiting:*</c>. Fixed windows per client IP. On by default outside Development.</summary>
public sealed class RateLimitingOptions
{
    public const string Section = "RateLimiting";

    /// <summary>Null = on outside Development, off in Development.</summary>
    public bool? Enabled { get; set; }

    /// <summary>REST requests per client IP per window (health endpoints are exempt).</summary>
    public int RestPermitsPerWindow { get; set; } = 600;

    /// <summary>Hub connection attempts (<c>/hubs/*/negotiate</c>) per client IP per window.</summary>
    public int HubConnectsPerWindow { get; set; } = 60;

    public int WindowSeconds { get; set; } = 60;
}

/// <summary><c>Limits:*</c>: request body caps.</summary>
public sealed class RequestLimitsOptions
{
    public const string Section = "Limits";

    /// <summary>Largest REST body (rate import spreadsheets included).</summary>
    public long MaxRestBodyBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>Largest hub transport body (long-polling sends); must exceed the 32 MB SignalR message cap.</summary>
    public long MaxHubBodyBytes { get; set; } = 33 * 1024 * 1024;
}

/// <summary><c>ForwardedHeaders:*</c>. Enable behind a TLS-terminating proxy (AWS Application Load Balancer, nginx).</summary>
public sealed class ForwardedHeadersSettings
{
    public const string Section = "ForwardedHeaders";

    public bool Enabled { get; set; }

    /// <summary>
    /// How many proxy hops to trust from the right of <c>X-Forwarded-For</c>. 1 on AWS: the Application Load Balancer
    /// routes <c>/api</c> and <c>/hubs</c> straight to the API and appends the client address it saw (spec 08 §10).
    /// </summary>
    public int ForwardLimit { get; set; } = 1;
}

/// <summary><c>Connector:*</c>: what <c>GET /api/connector/latest</c> returns (spec 06 §13).</summary>
public sealed class ConnectorReleaseOptions
{
    public const string Section = "Connector";

    public string? LatestVersion { get; set; }
    public string? DownloadUrl { get; set; }
    public string? MinSupported { get; set; }
}
