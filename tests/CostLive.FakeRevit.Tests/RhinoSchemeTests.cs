using CostLive.Contracts;
using CostLive.Engine;
using CostLive.FakeRevit;

namespace CostLive.FakeRevit.Tests;

public class RhinoSchemeTests
{
    private static readonly Guid Project = DriverOptions.DemoProjectId;
    private static readonly string Id = RhinoScheme.R1.Id;

    private static double Area(ModelState s, string key) => s.ByKey[key].Q.AreaSf;

    [Fact]
    public void Host_option_selects_the_rhino_scheme()
    {
        Assert.Equal(ConnectorHosts.Revit, DriverOptions.Parse([], out _)!.Host);
        Assert.Equal(ConnectorHosts.Rhino, DriverOptions.Parse(["--host", "rhino"], out _)!.Host);
        Assert.Equal(ConnectorHosts.Revit, DriverOptions.Parse(["--host", "Revit"], out _)!.Host);
        Assert.Null(DriverOptions.Parse(["--host", "sketchup"], out var error));
        Assert.Equal("--host needs revit or rhino", error);
    }

    [Fact]
    public void Hello_says_rhino()
    {
        var session = new DriverSession(Project, new RhinoScript(), identity: ConnectorIdentity.Rhino);
        Assert.Equal(new ConnectorHello(Project, "fake-rhino-massing", "Massing.3dm", SchemaVersion.Current, "fake-0.1.0", "rhino-8.22", ConnectorHosts.Rhino),
            session.Hello());
        Assert.Equal("fake-rhino-massing", session.ConnectSnapshot().ModelKey);
    }

    [Fact]
    public void Scheme_is_the_R1_mass_plus_two_unclassified_objects()
    {
        var elements = RhinoScheme.Generate();
        Assert.Equal(RhinoScheme.ElementCount, elements.Count);
        Assert.Equal(elements.Count, elements.Select(e => e.Key).Distinct().Count());
        Assert.Equal(elements.Count, elements.Select(e => e.ElementId).Distinct().Count());
        Assert.All(elements, e => Assert.Equal(RhinoIds.From(e.Key), e.ElementId));
        Assert.All(elements, e => Assert.True(e.ElementId > 0));

        var mass = Assert.Single(elements, e => e.Category == Categories.Mass);
        Assert.Equal(Id, mass.Key);
        Assert.Equal((18_000.0, 234_000.0), (mass.Q.AreaSf, mass.Q.VolumeCf));
        Assert.Equal("13", mass.Params![ParamKeys.FloorToFloorFt]);
        Assert.Equal("0.4", mass.Params[ParamKeys.GlazingRatio]);

        var floors = elements.Where(e => e.Category == Categories.Floors).ToArray();
        Assert.Equal([$"{Id}#floor-0", $"{Id}#floor-1", $"{Id}#floor-2"], floors.Select(f => f.Key));
        Assert.Equal(["Level 1", "Level 2", "Level 3"], floors.Select(f => f.Level));
        Assert.All(floors, f => Assert.Equal(("Mass slab", 6_000.0), (f.TypeName, f.Q.AreaSf)));

        var facade = Assert.Single(elements, e => e.Key == $"{Id}#facade");
        Assert.Equal((Categories.Walls, "Mass facade", 7_488.0, "Exterior"), (facade.Category, facade.TypeName, facade.Q.AreaSf, facade.Params![ParamKeys.Function]));
        var glazing = Assert.Single(elements, e => e.Key == $"{Id}#glazing");
        Assert.Equal((Categories.CurtainWallPanels, "Mass glazing", 4_992.0), (glazing.Category, glazing.TypeName, glazing.Q.AreaSf));
        var roof = Assert.Single(elements, e => e.Key == $"{Id}#roof");
        Assert.Equal((Categories.Roofs, "Mass roof", 6_000.0), (roof.Category, roof.TypeName, roof.Q.AreaSf));

        var site = elements.Where(e => e.Category == Categories.GenericModel).Select(e => (e.FamilyName, e.TypeName)).ToArray();
        Assert.Equal([("Site", "Paving"), ("Site::Planting", "Lawn")], site);
    }

    [Fact]
    public void Engine_counts_mass_floors_as_GFA_and_leaves_layers_unpriced()
    {
        var estimate = EstimateAggregator.Estimate(RhinoScheme.Generate(), SampleLibrary.CreateContext());
        Assert.Equal(18_000, estimate.GrossFloorAreaSf);
        var generic = estimate.Unpriced.Where(u => u.Category == Categories.GenericModel).ToArray();
        Assert.Equal([("Site", "Paving"), ("Site::Planting", "Lawn")], generic.Select(u => (u.FamilyName, u.TypeName)).Order());
    }

    [Fact]
    public void Script_grows_a_floor_raises_glazing_and_removes_the_floor_again()
    {
        var session = new DriverSession(Project, new RhinoScript(), identity: ConnectorIdentity.Rhino);
        var s = session.State;
        session.ConnectSnapshot();

        // 1: 52 ft → 4 floors; perimeter 320 × 52 = 16,640 SF of vertical face.
        var (c1, d1) = session.NextStep()!.Value;
        Assert.Equal(("1", "Raised the mass to 4 floors (52 ft)", 2L), (c1.Label, d1.Description, d1.Sequence));
        Assert.Equal(1 + 4 + 3, d1.Upserts.Count);
        Assert.Empty(d1.Removed);
        Assert.Contains($"{Id}#floor-3", d1.Upserts.Select(u => u.Key));
        Assert.Equal(("Level 4", 6_000.0), (s.ByKey[$"{Id}#floor-3"].Level, Area(s, $"{Id}#floor-3")));
        Assert.Equal((24_000.0, 312_000.0), (Area(s, Id), s.ByKey[Id].Q.VolumeCf));
        Assert.Equal((9_984.0, 6_656.0), (Area(s, $"{Id}#facade"), Area(s, $"{Id}#glazing")));
        Assert.Equal(RhinoScheme.ElementCount + 1, s.Count);

        // 2: glazing 0.5 → half of 16,640 each.
        var (_, d2) = session.NextStep()!.Value;
        Assert.Equal("Changed glazing ratio to 50%", d2.Description);
        Assert.Empty(d2.Removed);
        Assert.Equal((8_320.0, 8_320.0), (Area(s, $"{Id}#facade"), Area(s, $"{Id}#glazing")));
        Assert.Equal("0.5", s.ByKey[Id].Params![ParamKeys.GlazingRatio]);

        // 3: back to 39 ft: the fourth floor's key is removed; glazing stays 0.5.
        var (_, d3) = session.NextStep()!.Value;
        Assert.Equal("Lowered the mass to 3 floors (39 ft)", d3.Description);
        Assert.Equal([$"{Id}#floor-3"], d3.Removed);
        Assert.Equal(1 + 3 + 3, d3.Upserts.Count);
        Assert.False(s.ByKey.ContainsKey($"{Id}#floor-3"));
        Assert.Equal((18_000.0, 234_000.0), (Area(s, Id), s.ByKey[Id].Q.VolumeCf));
        Assert.Equal((6_240.0, 6_240.0), (Area(s, $"{Id}#facade"), Area(s, $"{Id}#glazing")));
        Assert.Equal(RhinoScheme.ElementCount, s.Count);

        Assert.Null(session.NextStep());
        Assert.True(session.Script.IsFinished);
    }

    [Fact]
    public void Loop_resets_to_the_base_scheme()
    {
        var script = new RhinoScript(loop: true);
        var base0 = RhinoScheme.Generate().ToDictionary(e => e.Key);
        for (var i = 0; i < RhinoScript.StepCount; i++) script.Next();

        var reset = script.Next()!;
        Assert.Equal(Script.ResetLabel, reset.Label);
        Assert.Empty(reset.Removed);
        Assert.Equal([Id, $"{Id}#facade", $"{Id}#glazing"], reset.Upserts.Select(u => u.Key).Order(StringComparer.Ordinal));
        Assert.All(script.State.ByKey.Values, e => Assert.True(ElementEquality.AreEqual(base0[e.Key], e)));
        Assert.Equal("1", script.Next()!.Label);
    }
}
