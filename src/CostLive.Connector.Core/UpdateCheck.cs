using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace CostLive.Connector.Core;

/// <summary>Body of the server's <c>GET /api/connector/latest</c> (spec 04 §2, spec 06 §13). Mirrors the API's record.</summary>
public sealed record ConnectorRelease(string Version, string? DownloadUrl, string? MinSupported);

public enum UpdateUrgency
{
    /// <summary>A newer connector exists; this one keeps working.</summary>
    Available,

    /// <summary>This connector is older than the server's minimum; it may stop working.</summary>
    Required,
}

public sealed record UpdateNotice(UpdateUrgency Urgency, string CurrentVersion, string LatestVersion, string? DownloadUrl, string Message);

/// <summary>Startup update check (spec 06 §13). Never throws: a failed check just means no notice.</summary>
public static class UpdateCheck
{
    public const string Path = "/api/connector/latest";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The notice to show for <paramref name="currentVersion"/>, or null when it's current (or the release is unusable).</summary>
    public static UpdateNotice? Evaluate(string currentVersion, ConnectorRelease? release)
    {
        if (release is null || !TryParse(currentVersion, out var current) || !TryParse(release.Version, out var latest)) return null;

        if (release.MinSupported is { } min && TryParse(min, out var minimum) && current < minimum)
        {
            return new UpdateNotice(UpdateUrgency.Required, currentVersion, release.Version, release.DownloadUrl,
                $"CostLive connector {currentVersion} is no longer supported by the server (minimum {min}). Install {release.Version} to keep live costs working.");
        }

        return latest > current
            ? new UpdateNotice(UpdateUrgency.Available, currentVersion, release.Version, release.DownloadUrl,
                $"CostLive connector {release.Version} is available (you have {currentVersion}).")
            : null;
    }

    /// <summary>Asks the server for the latest release and evaluates it. Returns null on 204, errors or timeouts.</summary>
    public static async Task<UpdateNotice?> CheckAsync(HttpClient http, string serverUrl, string currentVersion, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(serverUrl.TrimEnd('/') + Path, ct).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK) return null;
            var release = await response.Content.ReadFromJsonAsync<ConnectorRelease>(Json, ct).ConfigureAwait(false);
            return Evaluate(currentVersion, release);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Parses <c>1.2.3</c>, <c>1.2</c> or <c>1.2.3-beta.1</c> (the suffix is ignored).</summary>
    public static bool TryParse(string? text, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;
        var core = text.Trim().TrimStart('v', 'V').Split('-', '+')[0];
        if (!Version.TryParse(core.Contains('.') ? core : core + ".0", out var parsed)) return false;
        version = parsed;
        return true;
    }
}
