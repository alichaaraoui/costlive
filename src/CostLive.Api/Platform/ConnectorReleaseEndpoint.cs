using Microsoft.Extensions.Options;

namespace CostLive.Api.Platform;

/// <summary>Body of <c>GET /api/connector/latest</c> (spec 04 §2, spec 06 §13). Mirrored in CostLive.Connector.Core.</summary>
public sealed record ConnectorRelease(string Version, string? DownloadUrl, string? MinSupported);

public static class ConnectorReleaseEndpoint
{
    /// <summary>200 with the configured release; 204 when <c>Connector:LatestVersion</c> isn't set (no update channel).</summary>
    public static void MapConnectorReleaseEndpoint(this WebApplication app) =>
        app.MapGet("/api/connector/latest", (IOptionsSnapshot<ConnectorReleaseOptions> options) =>
        {
            var o = options.Value;
            return string.IsNullOrWhiteSpace(o.LatestVersion)
                ? Results.NoContent()
                : Results.Ok(new ConnectorRelease(o.LatestVersion.Trim(), o.DownloadUrl, o.MinSupported));
        }).AllowAnonymous();
}
