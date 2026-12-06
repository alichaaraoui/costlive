using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace CostLive.Connector.Core.Rhino;

/// <summary>
/// Element ids for Rhino objects (spec 11 §3). Rhino identifies objects by Guid; the contract needs a <c>long</c>.
/// </summary>
public static class StableId
{
    /// <summary>
    /// The first 8 bytes of SHA-256 over the UTF-8 key, read big-endian, kept to the low 53 bits so the id survives
    /// a JavaScript number in the dashboard (select, heatmap). Always &gt; 0 and the same on every machine and run. Use the object Guid as <c>"D"</c> string, or a derived key such as
    /// <c>{id}#floor-0</c>.
    /// </summary>
    /// <summary>2^53 − 1, JavaScript's <c>Number.MAX_SAFE_INTEGER</c>.</summary>
    public const long MaxSafeInteger = (1L << 53) - 1;

    public static long From(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(key), hash);
        var id = BinaryPrimitives.ReadInt64BigEndian(hash) & MaxSafeInteger;
        return id == 0 ? 1 : id;
    }
}
