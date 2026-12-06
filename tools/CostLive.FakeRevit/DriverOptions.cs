using System.Globalization;
using CostLive.Contracts;

namespace CostLive.FakeRevit;

/// <summary>Command line of spec 07 §1.</summary>
public sealed record DriverOptions(
    string Server,
    Guid ProjectId,
    double IntervalSeconds,
    bool Loop,
    int? Burst,
    bool DropSeq,
    bool Once,
    string? Token = null,
    string DevEmail = DriverOptions.DefaultDevEmail,
    string Host = ConnectorHosts.Revit)
{
    /// <summary>M11: dev sign-in user when no --token is given (the seeded Demo Firm architect).</summary>
    public const string DefaultDevEmail = "architect@costlive.local";

    public static readonly Guid DemoProjectId = Guid.Parse("00000000-0000-0000-0000-00000000b001");
    public const string DefaultServer = "http://localhost:5080";

    public static DriverOptions Default { get; } =
        new(DefaultServer, DemoProjectId, 4, Loop: false, Burst: null, DropSeq: false, Once: false);

    public const string Usage = """
        Usage: dotnet run --project tools/CostLive.FakeRevit -- [options]
          --server <url>      default http://localhost:5080
          --project <guid>    default 00000000-0000-0000-0000-00000000b001 (seeded Demo Building)
          --interval <sec>    seconds between scripted steps, default 4
          --loop              repeat the script forever (steps 5/6 keep the model from growing)
          --burst <n>         after the snapshot, send n random small deltas as fast as acks return, then exit
          --drop-seq          skip one sequence number at step 3 to exercise resync
          --once              snapshot only, then exit
          --token <token>     access token: a device token (cld_…) from Settings → Devices, or a JWT;
                              default: dev sign-in (Development API only)
          --as <email>        dev sign-in user, default architect@costlive.local
          --host <revit|rhino>  default revit; rhino streams the Massing.3dm scheme (a mass that grows a floor)
          --help              show this text
        """;

    /// <summary>Parses arguments. Returns null with <paramref name="error"/> set on bad input, or with error null for --help.</summary>
    public static DriverOptions? Parse(IReadOnlyList<string> args, out string? error)
    {
        var o = Default;
        error = null;

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            string? Value()
            {
                if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) return args[++i];
                return null;
            }

            switch (arg)
            {
                case "--help" or "-h":
                    return null;
                case "--server":
                    var server = Value();
                    if (server is null || !Uri.TryCreate(server, UriKind.Absolute, out var uri) ||
                        (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    { error = "--server needs an http(s) URL"; return null; }
                    o = o with { Server = server.TrimEnd('/') };
                    break;
                case "--project":
                    if (!Guid.TryParse(Value(), out var project)) { error = "--project needs a GUID"; return null; }
                    o = o with { ProjectId = project };
                    break;
                case "--interval":
                    if (!double.TryParse(Value(), NumberStyles.Float, CultureInfo.InvariantCulture, out var interval) ||
                        interval < 0 || !double.IsFinite(interval))
                    { error = "--interval needs a number of seconds >= 0"; return null; }
                    o = o with { IntervalSeconds = interval };
                    break;
                case "--burst":
                    if (!int.TryParse(Value(), NumberStyles.None, CultureInfo.InvariantCulture, out var burst) || burst < 1)
                    { error = "--burst needs a positive whole number"; return null; }
                    o = o with { Burst = burst };
                    break;
                case "--token":
                    var token = Value();
                    if (string.IsNullOrWhiteSpace(token)) { error = "--token needs a token"; return null; }
                    o = o with { Token = token };
                    break;
                case "--as":
                    var email = Value();
                    if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) { error = "--as needs an email address"; return null; }
                    o = o with { DevEmail = email };
                    break;
                case "--host":
                    var host = Value()?.ToLowerInvariant();
                    if (host is not ("revit" or "rhino")) { error = "--host needs revit or rhino"; return null; }
                    o = o with { Host = host == "rhino" ? ConnectorHosts.Rhino : ConnectorHosts.Revit };
                    break;
                case "--loop": o = o with { Loop = true }; break;
                case "--drop-seq": o = o with { DropSeq = true }; break;
                case "--once": o = o with { Once = true }; break;
                default:
                    error = $"Unknown option {arg}";
                    return null;
            }
        }

        if (o.Once && o.Burst is not null) { error = "--once and --burst cannot be combined"; return null; }
        return o;
    }
}
