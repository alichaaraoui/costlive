using CostLive.Contracts;

namespace CostLive.Connector.Core;

public enum ChangeKind { Modified, Added, Removed }

/// <summary>Number of changes of one kind in one category, for <see cref="DeltaDescriber"/>.</summary>
public sealed record ChangeCount(ChangeKind Kind, string Category, int Count);

/// <summary>A swapped-out set of coalesced changes. Each key appears at most once across both lists.</summary>
public sealed record ChangeBatch(
    IReadOnlyList<ElementDto> Upserts,
    IReadOnlyList<string> Removed,
    IReadOnlyList<ChangeCount> Counts)
{
    public static ChangeBatch Empty { get; } = new([], [], []);

    public bool IsEmpty => Upserts.Count == 0 && Removed.Count == 0;
}

/// <summary>
/// Thread-safe coalescing buffer between the Revit-thread change tracker and the background flusher
/// (spec 06 §5). One entry per element key; the latest change for a key wins.
/// </summary>
public sealed class ChangeBuffer
{
    private readonly object _lock = new();
    private Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    private readonly record struct Entry(ChangeKind Kind, string Category, ElementDto? Element);

    /// <summary>Number of distinct keys currently buffered (compare against the snapshot threshold).</summary>
    public int Count
    {
        get { lock (_lock) return _entries.Count; }
    }

    public bool IsEmpty => Count == 0;

    /// <summary>Records an added or modified element. Replaces any earlier change for the same key, including a removal (undo).</summary>
    public void Upsert(ElementDto element, ChangeKind kind)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (kind == ChangeKind.Removed)
            throw new ArgumentException("Use Remove for removals.", nameof(kind));

        lock (_lock)
        {
            // An element added and then modified before a flush is still "added" for the description.
            if (kind == ChangeKind.Modified
                && _entries.TryGetValue(element.Key, out var existing)
                && existing.Kind == ChangeKind.Added)
            {
                kind = ChangeKind.Added;
            }

            _entries[element.Key] = new Entry(kind, element.Category, element);
        }
    }

    /// <summary>Records a removal. Replaces any earlier upsert for the same key.</summary>
    public void Remove(string key, string category)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(category);
        lock (_lock)
        {
            _entries[key] = new Entry(ChangeKind.Removed, category, null);
        }
    }

    /// <summary>Drops everything (a snapshot supersedes buffered changes).</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        }
    }

    /// <summary>Atomically takes everything buffered so far and leaves the buffer empty.</summary>
    public ChangeBatch SwapOut()
    {
        Dictionary<string, Entry> taken;
        lock (_lock)
        {
            if (_entries.Count == 0) return ChangeBatch.Empty;
            taken = _entries;
            _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        }

        var upserts = new List<ElementDto>();
        var removed = new List<string>();
        var counts = new Dictionary<(ChangeKind, string), int>();
        foreach (var (key, entry) in taken)
        {
            if (entry.Kind == ChangeKind.Removed) removed.Add(key);
            else upserts.Add(entry.Element!);

            var countKey = (entry.Kind, entry.Category);
            counts[countKey] = counts.GetValueOrDefault(countKey) + 1;
        }

        var countList = counts.Select(c => new ChangeCount(c.Key.Item1, c.Key.Item2, c.Value)).ToList();
        return new ChangeBatch(upserts, removed, countList);
    }
}
