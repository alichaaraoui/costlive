using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using CostLive.Connector.Revit.Logging;

namespace CostLive.Connector.Revit.Config;

/// <summary>Connector settings from <c>%AppData%\CostLive\connector.json</c> (spec 06 §8).</summary>
public sealed record ConnectorConfig
{
    public const string DefaultServerUrl = "http://localhost:5080";
    public const string DefaultDashboardUrl = "http://localhost:5174";
    public static readonly Guid DefaultProjectId = Guid.Parse("00000000-0000-0000-0000-00000000b001");

    public string ServerUrl { get; init; } = DefaultServerUrl;
    public string DashboardUrl { get; init; } = DefaultDashboardUrl;
    public Guid ProjectId { get; init; } = DefaultProjectId;

    /// <summary>
    /// M11: device token from CostLive → Settings → Devices (<c>cld_…</c>), sent as the SignalR access token.
    /// Required by any server outside Development; a dev API (Auth:Mode=Dev) also accepts a dev sign-in token here.
    /// </summary>
    public string? DeviceToken { get; init; }

    /// <summary>Ask the server for a newer connector on startup (spec 06 §13).</summary>
    public bool CheckForUpdates { get; init; } = true;

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CostLive", "connector.json");

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>The embedded dashboard URL for the configured project (spec 06 §7).</summary>
    [JsonIgnore]
    public string PaneUrl => $"{DashboardUrl.TrimEnd('/')}/projects/{ProjectId}?embed=revit";

    /// <summary>The hub URL, e.g. <c>http://localhost:5080/hubs/live</c>.</summary>
    [JsonIgnore]
    public string HubUrl => ServerUrl.TrimEnd('/') + Contracts.HubNames.Path;

    /// <summary>Reads the config file, writing the defaults first if it doesn't exist. Never throws.</summary>
    public static ConnectorConfig Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                var defaults = new ConnectorConfig();
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(defaults, Json));
                FileLog.Info($"Wrote default config to {FilePath}");
                return defaults;
            }

            var loaded = JsonSerializer.Deserialize<ConnectorConfig>(File.ReadAllText(FilePath), Json) ?? new ConnectorConfig();
            return loaded with
            {
                ServerUrl = string.IsNullOrWhiteSpace(loaded.ServerUrl) ? DefaultServerUrl : loaded.ServerUrl.Trim(),
                DashboardUrl = string.IsNullOrWhiteSpace(loaded.DashboardUrl) ? DefaultDashboardUrl : loaded.DashboardUrl.Trim(),
                ProjectId = loaded.ProjectId == Guid.Empty ? DefaultProjectId : loaded.ProjectId,
                DeviceToken = string.IsNullOrWhiteSpace(loaded.DeviceToken) ? null : loaded.DeviceToken.Trim(),
            };
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, $"Reading {FilePath} failed; using defaults");
            return new ConnectorConfig();
        }
    }
}
