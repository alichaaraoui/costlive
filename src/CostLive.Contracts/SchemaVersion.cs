namespace CostLive.Contracts;

/// <summary>Version of the connector ↔ server message contract. See docs/specs/01-contracts.md §2.</summary>
public static class SchemaVersion
{
    public const int Current = 1;
    public const int MinSupported = 1;

    public static bool IsSupported(int version) => version >= MinSupported && version <= Current;
}
