namespace CostLive.Connector.Core;

/// <summary>
/// Thread-safe push sequence (spec 01 §4). A snapshot uses sequence 1; each following delta is previous + 1.
/// </summary>
public sealed class SequenceCounter
{
    private long _current;

    /// <summary>The last sequence handed out (0 before the first snapshot).</summary>
    public long Current => Interlocked.Read(ref _current);

    /// <summary>Resets for a new snapshot and returns its sequence, always 1.</summary>
    public long ResetForSnapshot()
    {
        Interlocked.Exchange(ref _current, 1);
        return 1;
    }

    /// <summary>Returns the sequence for the next delta.</summary>
    public long Next() => Interlocked.Increment(ref _current);
}
