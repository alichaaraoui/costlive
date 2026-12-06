using CostLive.Connector.Core.Rhino;

namespace CostLive.Connector.Core.Tests.Rhino;

public sealed class StableIdTests
{
    [Fact]
    public void Same_key_gives_same_id()
    {
        const string key = "3f2504e0-4f89-11d3-9a0c-0305e82c3301";
        Assert.Equal(StableId.From(key), StableId.From(key));
    }

    [Fact]
    public void Id_is_the_first_8_bytes_of_sha256_big_endian_without_sign_bit()
    {
        // SHA-256("abc") starts ba 78 16 bf 8f 01 cf ea; the top bit of 0xba is cleared → 0x3a7816bf8f01cfea.
        Assert.Equal(0x3a7816bf8f01cfeaL, StableId.From("abc"));
    }

    [Fact]
    public void Ids_are_positive_and_distinct_for_many_keys()
    {
        var ids = new HashSet<long>();
        for (var i = 0; i < 10_000; i++)
        {
            var id = StableId.From(Guid.NewGuid().ToString("D"));
            Assert.True(id > 0);
            ids.Add(id);
        }
        Assert.Equal(10_000, ids.Count);
    }

    [Fact]
    public void Derived_keys_differ_from_the_mass_key()
    {
        const string key = "3f2504e0-4f89-11d3-9a0c-0305e82c3301";
        Assert.NotEqual(StableId.From(key), StableId.From(MassDecomposer.FloorKey(key, 0)));
        Assert.NotEqual(StableId.From(MassDecomposer.FloorKey(key, 0)), StableId.From(MassDecomposer.FloorKey(key, 1)));
    }

    [Fact]
    public void Empty_key_throws() => Assert.Throws<ArgumentException>(() => StableId.From(""));
}
