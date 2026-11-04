using System.Text.Json;
using CostLive.Contracts;
using CostLive.Engine;
using CostLive.FakeRevit;

namespace CostLive.FakeRevit.Tests;

public class ScriptTests
{
    private static readonly Guid Project = DriverOptions.DemoProjectId;

    private static decimal Total(ModelState state) =>
        EstimateAggregator.Estimate(state.Elements(), SampleLibrary.CreateContext()).TotalCost;

    private static string Serialize(IEnumerable<ElementDto> elements) =>
        JsonSerializer.Serialize(elements.OrderBy(e => e.ElementId), ContractJson.Options);

    [Fact]
    public void Steps_have_spec_descriptions_sequences_and_counts()
    {
        var session = new DriverSession(Project, Script.ForDemoBuilding());
        Assert.Equal(1, session.ConnectSnapshot().Sequence);

        var expected = new (string Description, int Upserts, int Removed)[]
        {
            ("Added interior partition on Level 2", 1, 0),
            ("Swapped Level 2 south facade to curtain wall", 1 + 44 + 26, 0),
            ("Deleted 6 windows on Level 4", 0, 6),
            ("Extended Level 3 slab by 1,200 SF", 1, 0),
            ("Added Level 5 (copy of Level 4)", 175, 0),
            ("Removed Level 5", 0, 175),
            ("Changed roof to standing seam metal", 1, 0),
            ("Added 4 SIP Panel walls on Level 1", 4, 0),
        };

        for (var i = 0; i < expected.Length; i++)
        {
            var (change, delta) = session.NextStep()!.Value;
            Assert.Equal((i + 1).ToString(), change.Label);
            Assert.Equal(i + 2, delta.Sequence);
            Assert.Equal(expected[i].Description, delta.Description);
            Assert.Equal(expected[i].Upserts, delta.Upserts.Count);
            Assert.Equal(expected[i].Removed, delta.Removed.Count);
            Assert.Equal(Project, delta.ProjectId);
            Assert.Equal(DriverSession.ModelKey, delta.ModelKey);
        }

        Assert.Null(session.NextStep());
        Assert.True(session.Script.IsFinished);
    }

    [Fact]
    public void Step_details_match_the_spec()
    {
        var script = Script.ForDemoBuilding();
        var s = script.State;

        var partition = Assert.Single(script.Next()!.Upserts);
        Assert.Equal(("Level 2", "Int - Gypsum Stud 4 7/8in", 300.0), (partition.Level, partition.TypeName, partition.Q.AreaSf));
        Assert.DoesNotContain(partition.Key, DemoBuilding.Generate().Select(e => e.Key));

        var swap = script.Next()!.Upserts;
        var wall = swap[0];
        Assert.Equal(DemoBuilding.SouthWallKey(2), wall.Key);
        Assert.Equal(("Curtain Wall", "Ext - Storefront Curtain Wall", "Curtain"), (wall.FamilyName, wall.TypeName, wall.Params![ParamKeys.WallKind]));
        Assert.Null(wall.Layers);
        Assert.Equal(44, swap.Count(e => e.Category == Categories.CurtainWallPanels && e.Level == "Level 2"));
        Assert.Equal(26, swap.Count(e => e.Category == Categories.CurtainWallMullions && e.Level == "Level 2"));
        Assert.Equal(1540.0, swap.Where(e => e.Category == Categories.CurtainWallPanels).Sum(e => e.Q.AreaSf));

        var removedWindows = script.Next()!.Removed;
        Assert.Equal(24, s.ByKey.Values.Count(e => e.Category == Categories.Windows && e.Level == "Level 4"));
        Assert.All(removedWindows, k => Assert.False(s.ByKey.ContainsKey(k)));

        var slab = Assert.Single(script.Next()!.Upserts);
        Assert.Equal(("Level 3", 12_200.0), (slab.Level, slab.Q.AreaSf));
        Assert.All(slab.Layers!, l => Assert.Equal(12_200.0, l.AreaSf));

        var level5 = script.Next()!.Upserts;
        Assert.All(level5, e => Assert.DoesNotContain(e.Key, DemoBuilding.Generate().Select(b => b.Key)));
        Assert.Equal(level5.Count, level5.Select(e => e.ElementId).Distinct().Count());
        Assert.Equal(30, level5.Count(e => e.Category == Categories.Windows));
        Assert.Equal(22, level5.Count(e => e.Category == Categories.Doors));
        Assert.Equal(36, level5.Count(e => e.Category == Categories.Walls));

        var removedL5 = script.Next()!.Removed;
        Assert.Equal(level5.Select(e => e.Key).Order(), removedL5.Order());

        var roof = Assert.Single(script.Next()!.Upserts);
        Assert.Equal(("Basic Roof", "Standing Seam Metal Roof"), (roof.FamilyName, roof.TypeName));
        Assert.Equal(DemoBuilding.Materials.StandingSeam, roof.Layers![0].Material);

        var sips = script.Next()!.Upserts;
        Assert.All(sips, e => Assert.Equal(("Level 1", "SIP Panel 6in", 200.0), (e.Level, e.TypeName, e.Q.AreaSf)));
        Assert.All(sips, e => Assert.Null(e.Params));
    }

    [Fact]
    public void Level_5_pushes_over_budget_and_removing_it_restores_the_total()
    {
        var script = Script.ForDemoBuilding();
        for (var i = 0; i < 4; i++) script.Next();
        var beforeLevel5 = Total(script.State);
        var stateBefore = Serialize(script.State.Elements());

        script.Next(); // step 5
        Assert.True(Total(script.State) > DemoBuildingTests.Budget);

        script.Next(); // step 6
        Assert.Equal(beforeLevel5, Total(script.State));
        Assert.Equal(stateBefore, Serialize(script.State.Elements()));
    }

    [Fact]
    public void Steps_5_and_6_alone_return_to_the_base_total()
    {
        // Steps 1–4 are applied first in the script, so check 5/6 directly on the base model too.
        var ids = new IdAllocator();
        var state = new ModelState(DemoBuilding.Generate(ids));
        var level5 = DemoBuilding.TypicalFloor(5, ids);

        state.Apply(level5, []);
        Assert.True(Total(state) > DemoBuildingTests.Budget);
        state.Apply([], level5.Select(e => e.Key));
        Assert.Equal(DemoBuildingTests.BaseTotal, Total(state));
    }

    [Fact]
    public void Loop_reset_returns_the_state_to_the_base_model()
    {
        var baseJson = Serialize(DemoBuilding.Generate());
        var session = new DriverSession(Project, Script.ForDemoBuilding(loop: true));
        session.ConnectSnapshot();

        for (var i = 0; i < 8; i++) session.NextStep();
        Assert.False(session.Script.IsFinished);

        var (reset, delta) = session.NextStep()!.Value;
        Assert.Equal(Script.ResetLabel, reset.Label);
        Assert.Equal("Reset to base model", delta.Description);
        Assert.Equal(10, delta.Sequence);
        Assert.Equal(9, delta.Upserts.Count);  // L2 south wall, 6 windows, L3 slab, roof
        Assert.Equal(1 + 70 + 4, delta.Removed.Count);  // step 1 partition, step 2 curtain grid, 4 SIP walls

        Assert.Equal(baseJson, Serialize(session.State.Elements()));
        Assert.Equal(DemoBuildingTests.BaseTotal, Total(session.State));

        // ...and the script starts again at step 1.
        var (again, againDelta) = session.NextStep()!.Value;
        Assert.Equal("1", again.Label);
        Assert.Equal(11, againDelta.Sequence);
    }

    [Fact]
    public void Drop_seq_skips_one_number_at_step_3_only()
    {
        var session = new DriverSession(Project, Script.ForDemoBuilding(loop: true), dropSeq: true);
        Assert.Equal(1, session.ConnectSnapshot().Sequence);

        var sequences = Enumerable.Range(0, 12).Select(_ => session.NextStep()!.Value.Delta.Sequence).ToArray();

        // steps 1,2 → 2,3; step 3 skips 4 → 5; then +1 each, including the second pass through step 3.
        Assert.Equal(new long[] { 2, 3, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 }, sequences);

        Assert.Equal(15, session.ResyncSnapshot().Sequence);
    }

    [Fact]
    public void Resync_snapshot_carries_current_state_with_next_sequence()
    {
        var session = new DriverSession(Project, Script.ForDemoBuilding(), dropSeq: true);
        session.ConnectSnapshot();
        session.NextStep();
        session.NextStep();
        var gap = session.NextStep()!.Value.Delta;
        Assert.Equal(5, gap.Sequence);

        var resync = session.ResyncSnapshot();
        Assert.Equal(6, resync.Sequence);
        Assert.Equal(DemoBuilding.ElementCount + 1 + 70 - 6, resync.Elements.Count);
        Assert.Equal(7, session.NextStep()!.Value.Delta.Sequence);
    }

    [Fact]
    public void Hello_matches_spec()
    {
        var hello = new DriverSession(Project, Script.ForDemoBuilding()).Hello();
        Assert.Equal(new ConnectorHello(Project, "fake-demo-building", "Demo Building.rvt", SchemaVersion.Current, "fake-0.1.0", "fake"), hello);
    }

    [Fact]
    public void Step_totals_and_budget_status_match_spec_07()
    {
        decimal[] expected = [9_908_528.40m, 9_987_712.48m, 9_978_425.05m, 10_011_494.54m, 12_426_668.77m, 10_011_494.54m, 10_118_764.32m, 10_118_764.32m];
        var script = Script.ForDemoBuilding();
        var ctx = SampleLibrary.CreateContext(budget: DemoBuildingTests.Budget);

        for (var step = 1; step <= 8; step++)
        {
            script.Next();
            var estimate = EstimateAggregator.Estimate(script.State.Elements(), ctx);
            Assert.Equal(expected[step - 1], estimate.TotalCost);
            Assert.Equal(step == 5 ? BudgetStatus.Over : BudgetStatus.Under, estimate.BudgetStatus);
        }
    }
}
