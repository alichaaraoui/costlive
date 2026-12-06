using System.Text.Json;
using CostLive.Contracts;

namespace CostLive.Connector.Core.Tests;

/// <summary>Additive contract changes must not break connectors already in the field (skill change-contracts §2).</summary>
public sealed class ContractCompatibilityTests
{
    [Fact]
    public void Hello_from_an_older_connector_without_host_reads_as_revit()
    {
        const string json = """
            {"projectId":"00000000-0000-0000-0000-00000000b001","modelKey":"m","modelTitle":"A.rvt",
             "schemaVersion":1,"connectorVersion":"0.1.0","revitVersion":"2025"}
            """;

        var hello = JsonSerializer.Deserialize<ConnectorHello>(json, ContractJson.Options)!;

        Assert.Equal(ConnectorHosts.Revit, hello.Host);
    }

    [Fact]
    public void Hello_from_rhino_round_trips_its_host()
    {
        var hello = new ConnectorHello(Guid.NewGuid(), "k", "Massing.3dm", SchemaVersion.Current, "0.1.0", "rhino-8.22", ConnectorHosts.Rhino);

        var json = JsonSerializer.Serialize(hello, ContractJson.Options);

        Assert.Contains("\"host\":\"Rhino\"", json);
        Assert.Equal(hello, JsonSerializer.Deserialize<ConnectorHello>(json, ContractJson.Options));
    }

    [Fact]
    public void Status_without_host_still_deserializes()
    {
        const string json = """{"projectId":"00000000-0000-0000-0000-00000000b001","connected":true}""";

        var status = JsonSerializer.Deserialize<ConnectorStatus>(json, ContractJson.Options)!;

        Assert.True(status.Connected);
        Assert.Null(status.Host);
    }

    [Fact]
    public void Mass_is_a_supported_category()
    {
        Assert.Contains(Categories.Mass, Categories.Supported);
        Assert.Equal("OST_Mass", Categories.Mass);
    }
}
