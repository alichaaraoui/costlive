using System.Text.Json;
using System.Text.Json.Serialization;
using CostLive.Connector.Core.Rhino;

namespace CostLive.Connector.Rhino.Config;

/// <summary>
/// Connector settings (spec 11 §2): <c>connector.json</c> in <c>~/Library/Application Support/CostLive</c> on macOS,
/// <c>%AppData%\CostLive</c> on Windows (the same file as the Revit connector there; the Rhino keys are extra).
/// </summary>
public sealed record ConnectorConfig
{
    public const string DefaultServerUrl = "http://localhost:5080";
    public const string DefaultDashboardUrl = "http://localhost:8080";
    public static readonly Guid DefaultProjectId = Guid.Parse("00000000-0000-0000-0000-00000000b001");

    public string ServerUrl { get; init; } = DefaultServerUrl;
    public string DashboardUrl { get; init; } = DefaultDashboardUrl;
    public Guid ProjectId { get; init; } = DefaultProjectId;

    /// <summary>Device token from CostLive → Settings → Devices (<c>cld_…</c>), sent as the SignalR access token.</summary>
    public string? DeviceToken { get; init; }

    /// <summary>Built-in layer table name (spec 11 §4.2): "CostLive default" or "Revit DWG export (AIA)".</summary>
    public string LayerPreset { get; init; } = LayerPresets.DefaultName;

    /// <summary>Optional path to a firm's own layer table JSON (spec 11 §4.2); wins over <see cref="LayerPreset"/>.</summary>
    public string? LayerPresetFile { get; init; }

    /// <summary>Send objects on layers that are off (spec 11 §4.1). Default false.</summary>
    public bool IncludeHiddenLayers { get; init; }

    public static string Folder { get; } = OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "CostLive")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CostLive");

    public static string FilePath { get; } = Path.Combine(Folder, "connector.json");

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>The hub URL, e.g. <c>http://localhost:5080/hubs/live</c>.</summary>
    [JsonIgnore]
    public string HubUrl => ServerUrl.TrimEnd('/') + Contracts.HubNames.Path;

    /// <summary>The docked dashboard for the configured project (spec 05 §3, compact layout).</summary>
    [JsonIgnore]
    public string PaneUrl => $"{DashboardUrl.TrimEnd('/')}/projects/{ProjectId}?embed=rhino";

    /// <summary>The layer table to classify with: the firm's JSON file when set and valid, else the named preset.</summary>
    public LayerPreset ResolvePreset(Action<string> warn)
    {
        if (!string.IsNullOrWhiteSpace(LayerPresetFile))
        {
            try { return LayerPresets.FromJson(File.ReadAllText(LayerPresetFile)); }
            catch (Exception ex) when (ex is IOException or FormatException or UnauthorizedAccessException)
            {
                warn($"Layer table {LayerPresetFile} could not be read ({ex.Message}); using '{LayerPreset}'.");
            }
        }
        return LayerPresets.Find(LayerPreset) ?? LayerPresets.Default;
    }

    /// <summary>Reads the config file, writing the defaults first if it doesn't exist. Never throws.</summary>
    public static ConnectorConfig Load(Action<string> warn)
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                var defaults = new ConnectorConfig();
                Directory.CreateDirectory(Folder);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(defaults, Json));
                warn($"Wrote default settings to {FilePath}. Paste your device token there (CostLive → Settings → Devices).");
                return defaults;
            }

            var loaded = JsonSerializer.Deserialize<ConnectorConfig>(File.ReadAllText(FilePath), Json) ?? new ConnectorConfig();
            return loaded with
            {
                ServerUrl = string.IsNullOrWhiteSpace(loaded.ServerUrl) ? DefaultServerUrl : loaded.ServerUrl.Trim(),
                DashboardUrl = string.IsNullOrWhiteSpace(loaded.DashboardUrl) ? DefaultDashboardUrl : loaded.DashboardUrl.Trim(),
                ProjectId = loaded.ProjectId == Guid.Empty ? DefaultProjectId : loaded.ProjectId,
                DeviceToken = string.IsNullOrWhiteSpace(loaded.DeviceToken) ? null : loaded.DeviceToken.Trim(),
                LayerPreset = string.IsNullOrWhiteSpace(loaded.LayerPreset) ? LayerPresets.DefaultName : loaded.LayerPreset.Trim(),
            };
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            warn($"Reading {FilePath} failed ({ex.Message}); using defaults.");
            return new ConnectorConfig();
        }
    }
}
