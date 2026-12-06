using CostLive.Contracts;

namespace CostLive.FakeRevit;

/// <summary>What the driver says it is in <c>Hello</c>: the Revit Demo Building or the Rhino massing file.</summary>
public sealed record ConnectorIdentity(string ModelKey, string ModelTitle, string RevitVersion, string Host)
{
    public static ConnectorIdentity Revit { get; } =
        new(DriverSession.ModelKey, DriverSession.ModelTitle, DriverSession.RevitVersion, ConnectorHosts.Revit);

    public static ConnectorIdentity Rhino { get; } =
        new(RhinoScheme.ModelKey, RhinoScheme.ModelTitle, RhinoScheme.RhinoVersion, ConnectorHosts.Rhino);
}

/// <summary>
/// Turns model state and script changes into contract messages with correct sequence numbers
/// (spec 01 §4). No I/O: the SignalR layer only sends what this produces.
/// </summary>
public sealed class DriverSession
{
    public const string ModelKey = "fake-demo-building";
    public const string ModelTitle = "Demo Building.rvt";
    public const string ConnectorVersion = "fake-0.1.0";
    public const string RevitVersion = "fake";

    private readonly TimeProvider _clock;
    private bool _dropPending;

    public DriverSession(Guid projectId, IDriverScript script, bool dropSeq = false, TimeProvider? clock = null,
        ConnectorIdentity? identity = null)
    {
        ProjectId = projectId;
        Identity = identity ?? ConnectorIdentity.Revit;
        Script = script;
        _dropPending = dropSeq;
        _clock = clock ?? TimeProvider.System;
    }

    public Guid ProjectId { get; }
    public ConnectorIdentity Identity { get; }
    public IDriverScript Script { get; }
    public ModelState State => Script.State;

    /// <summary>Sequence of the last message produced (0 before the first snapshot).</summary>
    public long LastSequence { get; private set; }

    public ConnectorHello Hello() =>
        new(ProjectId, Identity.ModelKey, Identity.ModelTitle, SchemaVersion.Current, ConnectorVersion, Identity.RevitVersion, Identity.Host);

    /// <summary>Full snapshot at the start of a connection: <c>Sequence = 1</c>.</summary>
    public ModelSnapshot ConnectSnapshot()
    {
        LastSequence = 1;
        return new ModelSnapshot(ProjectId, Identity.ModelKey, LastSequence, State.Elements());
    }

    /// <summary>Full snapshot answering a resync request: next sequence.</summary>
    public ModelSnapshot ResyncSnapshot()
    {
        LastSequence++;
        return new ModelSnapshot(ProjectId, Identity.ModelKey, LastSequence, State.Elements());
    }

    /// <summary>The next scripted step as a delta, or null when the script is finished.</summary>
    public (ScriptChange Change, ModelDelta Delta)? NextStep()
    {
        var change = Script.Next();
        if (change is null) return null;

        // --drop-seq: skip one number at step 3 (first pass only) so the server sees a gap.
        if (_dropPending && change.Label == "3")
        {
            _dropPending = false;
            LastSequence++;
        }
        return (change, ToDelta(change));
    }

    public ModelDelta ToDelta(ScriptChange change)
    {
        LastSequence++;
        return new ModelDelta(ProjectId, Identity.ModelKey, LastSequence, change.Upserts, change.Removed,
            change.Description, _clock.GetUtcNow());
    }
}
