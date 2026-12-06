using CostLive.Connector.Core.Live;
using CostLive.Contracts;

namespace CostLive.Connector.Core.Tests.Live;

public sealed class LiveSessionOptionsTests
{
    [Fact]
    public void Hello_carries_host_and_host_version()
    {
        var project = Guid.NewGuid();
        var options = new LiveSessionOptions("http://localhost:5080/hubs/live", project, "model-key", "Massing.3dm",
            "0.1.0", ConnectorHosts.Rhino, "rhino-8.22");

        Assert.Equal(
            new ConnectorHello(project, "model-key", "Massing.3dm", SchemaVersion.Current, "0.1.0", "rhino-8.22", ConnectorHosts.Rhino),
            options.ToHello());
    }

    [Fact]
    public void Revit_hello_is_unchanged_apart_from_explicit_host()
    {
        var project = Guid.NewGuid();
        var hello = new LiveSessionOptions("u", project, "uid", "A.rvt", "0.1.0", ConnectorHosts.Revit, "2025").ToHello();

        Assert.Equal(new ConnectorHello(project, "uid", "A.rvt", SchemaVersion.Current, "0.1.0", "2025"), hello);
    }
}
