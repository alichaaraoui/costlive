using CostLive.Contracts;
using CostLive.FakeRevit;

namespace CostLive.FakeRevit.Tests;

public class DriverPartsTests
{
    [Fact]
    public void Defaults_match_spec()
    {
        var o = DriverOptions.Parse([], out var error);
        Assert.Null(error);
        Assert.Equal(new DriverOptions("http://localhost:5080", Guid.Parse("00000000-0000-0000-0000-00000000b001"),
            4, false, null, false, false), o);
    }

    [Fact]
    public void Parses_every_option()
    {
        var o = DriverOptions.Parse(
            ["--server", "http://example.test:9000/", "--project", "11111111-2222-3333-4444-555555555555",
             "--interval", "0.5", "--loop", "--burst", "500", "--drop-seq"], out var error);

        Assert.Null(error);
        Assert.Equal(new DriverOptions("http://example.test:9000", Guid.Parse("11111111-2222-3333-4444-555555555555"),
            0.5, true, 500, true, false), o);
        Assert.True(DriverOptions.Parse(["--once"], out _)!.Once);
        Assert.Equal("cld_abc", DriverOptions.Parse(["--token", "cld_abc"], out _)!.Token);
        Assert.Equal("owner@firm.test", DriverOptions.Parse(["--as", "owner@firm.test"], out _)!.DevEmail);
        Assert.Equal((null, "architect@costlive.local"), (DriverOptions.Parse([], out _)!.Token, DriverOptions.Parse([], out _)!.DevEmail));
    }

    [Fact]
    public async Task Auth_uses_the_given_token_or_signs_in_as_the_dev_user()
    {
        var given = DriverOptions.Default with { Token = "cld_given" };
        Assert.Equal("cld_given", await new DriverAuth(given).GetTokenAsync());

        var stub = new StubHandler();
        var auth = new DriverAuth(DriverOptions.Default with { DevEmail = "owner@firm.test" }, stub);
        Assert.Equal("dev-jwt", await auth.GetTokenAsync());
        Assert.Equal("dev-jwt", await auth.GetTokenAsync());
        Assert.Equal(1, stub.Calls);
        Assert.Equal("http://localhost:5080/api/dev/sign-in", stub.LastUri);
        Assert.Contains("owner@firm.test", stub.LastBody);

        var refused = new DriverAuth(DriverOptions.Default, new StubHandler(System.Net.HttpStatusCode.NotFound));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => refused.GetTokenAsync());
        Assert.Contains("--token", ex.Message);
    }

    private sealed class StubHandler(System.Net.HttpStatusCode status = System.Net.HttpStatusCode.OK) : HttpMessageHandler
    {
        public int Calls;
        public string? LastUri;
        public string LastBody = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            LastUri = request.RequestUri?.ToString();
            LastBody = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status)
            {
                Content = new StringContent("""{"accessToken":"dev-jwt","expiresAt":"2026-11-04T00:00:00Z"}""", System.Text.Encoding.UTF8, "application/json"),
            };
        }
    }

    [Theory]
    [InlineData("--interval", "-1")]
    [InlineData("--burst", "0")]
    [InlineData("--burst")]
    [InlineData("--project", "nope")]
    [InlineData("--server", "localhost")]
    [InlineData("--bogus")]
    [InlineData("--once", "--burst", "5")]
    public void Rejects_bad_input(params string[] args)
    {
        Assert.Null(DriverOptions.Parse(args, out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void Help_returns_null_without_error()
    {
        Assert.Null(DriverOptions.Parse(["--help"], out var error));
        Assert.Null(error);
    }

    [Fact]
    public void Formats_step_and_select_lines()
    {
        Assert.Equal("step 3  rev 7  total $9,512,340  (−$46,344)  Deleted 6 windows on Level 4",
            ConsoleFormat.StepLine("3", 7, 9_512_340.40m, -46_344.49m, "Deleted 6 windows on Level 4"));
        Assert.Equal("step 1  rev 2  total $9,558,684  (+$4,500)  x",
            ConsoleFormat.StepLine("1", 2, 9_558_684.20m, 4_500m, "x"));

        var ids = Enumerable.Range(0, 12).Select(i => 100204L + i).ToArray();
        Assert.Equal("SELECT 12 elements: 100204, 100205, 100206, 100207, 100208, 100209, 100210, 100211, 100212, 100213, …",
            ConsoleFormat.SelectLine(ids));
        Assert.Equal("SELECT 1 element: 5", ConsoleFormat.SelectLine([5L]));
    }

    [Fact]
    public void Percentiles_use_nearest_rank()
    {
        var values = Enumerable.Range(1, 100).Select(i => (double)i).Reverse().ToArray();
        Assert.Equal(50, ConsoleFormat.Percentile(values, 50));
        Assert.Equal(95, ConsoleFormat.Percentile(values, 95));
        Assert.Equal(7, ConsoleFormat.Percentile([7], 95));
    }

    [Fact]
    public void Burst_changes_1_to_20_existing_walls_within_10_percent()
    {
        var session = new DriverSession(DriverOptions.DemoProjectId, Script.ForDemoBuilding());
        session.ConnectSnapshot();
        var burst = new BurstGenerator(session.State);

        for (var i = 0; i < 200; i++)
        {
            var before = session.State.ByKey.ToDictionary(kv => kv.Key, kv => kv.Value);
            var delta = session.ToDelta(burst.Next());

            Assert.Equal(i + 2, delta.Sequence);
            Assert.InRange(delta.Upserts.Count, 1, 20);
            Assert.Empty(delta.Removed);
            Assert.Equal(delta.Upserts.Count, delta.Upserts.Select(u => u.Key).Distinct().Count());
            foreach (var u in delta.Upserts)
            {
                var old = before[u.Key];
                Assert.Equal(Categories.Walls, u.Category);
                Assert.True(ElementEquality.AreEqual(DemoBuilding.WithArea(old, u.Q.AreaSf), u));
                Assert.InRange(u.Q.AreaSf, old.Q.AreaSf * 0.9 - 0.01, old.Q.AreaSf * 1.1 + 0.01);
                Assert.All(u.Layers ?? [], l => Assert.Equal(u.Q.AreaSf, l.AreaSf));
            }
        }
        Assert.Equal(DemoBuilding.ElementCount, session.State.Count);
    }

    [Fact]
    public void Formats_heatmap_and_budget_alert_lines()
    {
        var heatmap = new HeatmapDto(Guid.Empty, "cost",
        [
            new HeatmapBucketDto("#FFFFB2", 0m, 1_850m, [1, 2]),
            new HeatmapBucketDto("#BD0026", 50_000m, 96_522.54m, [3]),
        ]);
        Assert.Equal("HEATMAP cost: 3 elements in 2 buckets  #FFFFB2 $0–$1,850 (2)  #BD0026 $50,000–$96,523 (1)",
            ConsoleFormat.HeatmapLine(heatmap));
        Assert.Equal("HEATMAP costPerSf: 1 elements in 1 bucket  #FFFFB2 $1.50/SF–$1.50/SF (1)",
            ConsoleFormat.HeatmapLine(new HeatmapDto(Guid.Empty, "costPerSf", [new HeatmapBucketDto("#FFFFB2", 1.5m, 1.5m, [9])])));

        var alert = new BudgetAlertDto(Guid.Empty, 12, BudgetStatus.Over, 12_426_668.77m, 10_500_000m, 1_926_668.77m, DateTimeOffset.UnixEpoch);
        Assert.Equal("BUDGET Over at rev 12: total $12,426,669 vs budget $10,500,000 (+$1,926,669)", ConsoleFormat.BudgetAlertLine(alert));
    }

    [Fact]
    public async Task Tracker_waits_for_revision()
    {
        var tracker = new EstimateTracker();
        var wait = tracker.WaitForRevisionAsync(3, TimeSpan.FromSeconds(5), CancellationToken.None);
        tracker.Update(EstimateDto.Empty(Guid.Empty, DateTimeOffset.UnixEpoch, true, null) with { Revision = 2 });
        Assert.False(wait.IsCompleted);
        tracker.Update(EstimateDto.Empty(Guid.Empty, DateTimeOffset.UnixEpoch, true, null) with { Revision = 3 });
        Assert.Equal(3, (await wait)!.Revision);

        Assert.Null(await tracker.WaitForRevisionAsync(9, TimeSpan.FromMilliseconds(20), CancellationToken.None));
    }
}
