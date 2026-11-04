using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;
using CostLive.Api.Data;
using CostLive.Api.Features;
using CostLive.Contracts;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using ModelSnapshot = CostLive.Contracts.ModelSnapshot;

namespace CostLive.Api.Tests;

/// <summary>M10 (spec 04 §7–9): versioned libraries, rate import, escalation, milestones, export, benchmarks, migration.</summary>
[Collection(ApiCollection.Name)]
public sealed class RatesAndReportingApiTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();

    // --- versions and escalation ---------------------------------------------------------------------------------

    [Fact]
    public async Task Sample_library_is_version_1_and_the_project_pins_it()
    {
        var projectId = await CreateProjectAsync();
        var detail = await GetProjectAsync(projectId);
        Assert.Equal((DbSeeder.SampleLibraryV1Id, 1, true, true), (detail.LibraryVersion!.Id, detail.LibraryVersion.Version, detail.LibraryVersion.IsPinned, detail.LibraryVersion.IsSample));
        Assert.Equal(new DateOnly(2026, 1, 1), detail.LibraryVersion.CostIndexDate);

        var versions = await _http.GetFromJsonAsync<List<LibraryVersionDto>>($"/api/cost-libraries/{DbSeeder.SampleLibraryId}/versions?projectId={projectId}", ContractJson.Options);
        var v1 = Assert.Single(versions!);
        Assert.Equal(("Sample Library 2026 · v1", true, true), (v1.Label, v1.IsPinned, v1.IsLatest));
        Assert.Equal(Engine.SampleLibrary.Items.Count, v1.ItemCount);

        await PushSnapshotAsync(projectId);
        var estimate = await GetEstimateAsync(projectId);
        Assert.Equal(("Sample Library 2026 · v1", (DateOnly?)new DateOnly(2026, 1, 1)), (estimate.LibraryName, estimate.CostIndexDate));
    }

    [Fact]
    public async Task Escalation_setting_replaces_the_fixed_markup_and_clears_back()
    {
        var projectId = await CreateProjectAsync();
        await PushSnapshotAsync(projectId);
        var before = await GetEstimateAsync(projectId);
        Assert.Equal(0.03m, before.Markups.Single(m => m.Name == "Escalation").Percent);

        var response = await PatchAsync(projectId, new UpdateProject(null, null, null, null, null, null, null,
            EscalationMidpoint: new DateOnly(2028, 7, 1), EscalationRate: 0.04m));
        response.EnsureSuccessStatusCode();
        var detail = (await response.Content.ReadFromJsonAsync<ProjectDetail>(ContractJson.Options))!;
        Assert.Equal((new DateOnly(2028, 7, 1), 0.04m), (detail.EscalationMidpoint!.Value, detail.EscalationRate!.Value));

        var escalated = await GetEstimateAsync(projectId);
        Assert.Equal(0.1032m, escalated.Markups.Single(m => m.Name == "Escalation").Percent);   // spec 02 E23
        Assert.Equal(before.DirectCost, escalated.DirectCost);
        Assert.True(escalated.TotalCost > before.TotalCost);

        Assert.Equal(HttpStatusCode.BadRequest, (await PatchAsync(projectId, new UpdateProject(null, null, null, null, null, null, null, EscalationRate: 1.5m))).StatusCode);

        (await PatchAsync(projectId, new UpdateProject(null, null, null, null, null, null, null, ClearEscalation: true))).EnsureSuccessStatusCode();
        Assert.Equal(before.TotalCost, (await GetEstimateAsync(projectId)).TotalCost);

        var other = await CreateProjectAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchAsync(other, new UpdateProject(null, null, null, null, null, null, null, EscalationRate: 0.04m))).StatusCode);
    }

    // --- rate import ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Import_previews_commits_a_new_version_and_upgrading_the_project_reprices()
    {
        var projectId = await CreateProjectAsync();
        await PushSnapshotAsync(projectId);
        var before = await GetEstimateAsync(projectId);
        var top = before.TopDrivers[0];
        var sampleRate = Engine.SampleLibrary.Items.Single(i => i.Code == top.CostItemCode).Rate;
        var sampleItemsBefore = await factory.WithDbAsync(db => db.CostItems.AsNoTracking().Where(i => i.CostLibraryId == DbSeeder.SampleLibraryId).ToListAsync());

        // The template is the library version as a sheet.
        var template = await _http.GetAsync($"/api/cost-libraries/{DbSeeder.SampleLibraryId}/import-template");
        template.EnsureSuccessStatusCode();
        Assert.Equal(EstimateReport.XlsxType, template.Content.Headers.ContentType!.MediaType);
        var templateBytes = await template.Content.ReadAsByteArrayAsync();

        // A bad sheet: preview lists every problem and refuses to commit.
        var bad = EditSheet(templateBytes, ws =>
        {
            var row = FindRow(ws, top.CostItemCode);
            ws.Cell(row, 5).Value = "twelve";
            var last = ws.LastRowUsed()!.RowNumber();
            ws.Cell(last + 1, 1).Value = "B2099.01";
            ws.Cell(last + 1, 3).Value = "Mystery item";
            ws.Cell(last + 1, 4).Value = "bags";
            ws.Cell(last + 1, 5).Value = 10;
        });
        var badPreview = await UploadAsync(DbSeeder.SampleLibraryId, bad, "bad.xlsx");
        Assert.False(badPreview.CanCommit);
        Assert.Contains(badPreview.Issues, i => i.Severity == IssueSeverity.Error && i.Column == RateSheet.Rate && i.Message.Contains("not a number"));
        Assert.Contains(badPreview.Issues, i => i.Severity == IssueSeverity.Error && i.Message.Contains("Unknown unit"));
        Assert.Contains(badPreview.Issues, i => i.Severity == IssueSeverity.Warning && i.Column == RateSheet.Uniformat);
        var refused = await _http.PostAsync($"/api/cost-libraries/{DbSeeder.SampleLibraryId}/imports/{badPreview.ImportId}/commit", null);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);

        // A good sheet: one rate up 10%, one new item, headers in another case and order.
        var newRate = Math.Round(sampleRate * 1.10m, 2);
        var good = EditSheet(templateBytes, ws =>
        {
            ws.Cell(4, 1).Value = "ITEM CODE";
            ws.Cell(4, 5).Value = "Unit Cost";
            ws.Cell(FindRow(ws, top.CostItemCode), 5).Value = newRate;
            var last = ws.LastRowUsed()!.RowNumber();
            ws.Cell(last + 1, 1).Value = "C3010.99";
            ws.Cell(last + 1, 2).Value = "C3010";
            ws.Cell(last + 1, 3).Value = "Firm wall finish";
            ws.Cell(last + 1, 4).Value = "sq ft";
            ws.Cell(last + 1, 5).Value = "$4.25";
            ws.Cell(last + 1, 6).Value = "5%";
        });
        var preview = await UploadAsync(DbSeeder.SampleLibraryId, good, "firm-rates.xlsx", costIndexDate: "2026-10-01");
        Assert.True(preview.CanCommit, string.Join("; ", preview.Issues.Select(i => i.Message)));
        Assert.Equal((1, 0), (preview.Added, preview.Removed));
        Assert.True(preview.Changed >= 1);
        var changed = preview.Items.Single(r => r.Code == top.CostItemCode);
        Assert.Equal(("changed", sampleRate, newRate), (changed.Status, changed.OldRate!.Value, changed.Rate!.Value));
        var added = preview.Items.Single(r => r.Code == "C3010.99");
        Assert.Equal(("added", "SF", 4.25m, 0.05m), (added.Status, added.Unit, added.Rate!.Value, added.WasteFactor!.Value));

        var commit = await _http.PostAsync($"/api/cost-libraries/{DbSeeder.SampleLibraryId}/imports/{preview.ImportId}/commit", null);
        Assert.Equal(HttpStatusCode.Created, commit.StatusCode);
        var version = (await commit.Content.ReadFromJsonAsync<LibraryVersionDto>(ContractJson.Options))!;
        Assert.NotEqual(DbSeeder.SampleLibraryId, version.LibraryId);
        Assert.Equal((new DateOnly(2026, 10, 1), "Demo Firm rates", true), (version.CostIndexDate, version.LibraryName, version.IsLatest));
        Assert.Equal(HttpStatusCode.Conflict, (await _http.PostAsync($"/api/cost-libraries/{DbSeeder.SampleLibraryId}/imports/{preview.ImportId}/commit", null)).StatusCode);

        // The shared SAMPLE library is untouched.
        var sampleItemsAfter = await factory.WithDbAsync(db => db.CostItems.AsNoTracking().Where(i => i.CostLibraryId == DbSeeder.SampleLibraryId).ToListAsync());
        Assert.Equal(sampleItemsBefore.Select(i => (i.Code, i.Rate)).OrderBy(x => x.Code), sampleItemsAfter.Select(i => (i.Code, i.Rate)).OrderBy(x => x.Code));
        Assert.Single(await factory.WithDbAsync(db => db.CostLibraryVersions.Where(v => v.CostLibraryId == DbSeeder.SampleLibraryId).ToListAsync()));

        // The project keeps its pinned version until it is upgraded.
        Assert.Equal(before.TotalCost, (await GetEstimateAsync(projectId)).TotalCost);
        var family = await _http.GetFromJsonAsync<List<LibraryVersionDto>>($"/api/projects/{projectId}/library-versions", ContractJson.Options);
        Assert.Contains(family!, v => v.Id == version.Id && !v.IsPinned && v.IsLatest);
        Assert.Contains(family!, v => v.Id == DbSeeder.SampleLibraryV1Id && v.IsPinned);

        var pin = await _http.PutAsJsonAsync($"/api/projects/{projectId}/library-version", new PinLibraryVersion(version.Id), ContractJson.Options);
        pin.EnsureSuccessStatusCode();
        var pinned = (await pin.Content.ReadFromJsonAsync<ProjectDetail>(ContractJson.Options))!;
        Assert.Equal((version.Id, version.LibraryId), (pinned.LibraryVersion!.Id, pinned.CostLibrary.Id));

        var after = await GetEstimateAsync(projectId);
        var line = after.Divisions.SelectMany(d => d.Lines).Single(l => l.CostItemCode == top.CostItemCode);
        Assert.Equal(Math.Round(newRate * 0.92m, 2, MidpointRounding.AwayFromZero), line.UnitRate);
        Assert.True(after.TotalCost > before.TotalCost);
        Assert.Equal(version.Label, after.LibraryName);
        Assert.Equal(new DateOnly(2026, 10, 1), after.CostIndexDate);
        Assert.Equal(after.TotalCost - before.TotalCost, after.LastChange!.DeltaCost);
        Assert.Equal(before.Unpriced.Count, after.Unpriced.Count);   // firm rules came along with the copy

        // A second import on the firm's own library is version 2 of it (merge mode keeps the rest).
        var only = OneRowSheet("C3010.99", "C3010", "Firm wall finish", "SF", 4.50m);
        var merge = await UploadAsync(version.LibraryId, only, "update.xlsx", mode: ImportModes.Merge);
        Assert.True(merge.CanCommit);
        Assert.Equal((0, 1, 0, version.Version + 1), (merge.Added, merge.Changed, merge.Removed, merge.NewVersion));
        var v2 = (await (await _http.PostAsync($"/api/cost-libraries/{version.LibraryId}/imports/{merge.ImportId}/commit", null)).Content
            .ReadFromJsonAsync<LibraryVersionDto>(ContractJson.Options))!;
        Assert.Equal((version.Version + 1, version.ItemCount), (v2.Version, v2.ItemCount));
    }

    [Fact]
    public async Task Replace_import_that_drops_codes_used_by_rules_is_refused()
    {
        var preview = await UploadAsync(DbSeeder.SampleLibraryId, OneRowSheet("Z1000.01", "C3010", "Lonely item", "EA", 1m), "one.xlsx");
        Assert.False(preview.CanCommit);
        Assert.True(preview.Removed > 0);
        Assert.Contains(preview.Issues, i => i.Severity == IssueSeverity.Error && i.Message.Contains("mapping rule"));
    }

    [Fact]
    public async Task Upload_that_is_not_a_workbook_or_too_large_is_rejected()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadRawAsync(DbSeeder.SampleLibraryId, "not a workbook"u8.ToArray(), "rates.xlsx")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadRawAsync(DbSeeder.SampleLibraryId, [1, 2, 3], "rates.csv")).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await UploadRawAsync(DbSeeder.SampleLibraryId, new byte[RateSheet.MaxBytes + 1], "big.xlsx")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await UploadRawAsync(Guid.NewGuid(), [1], "rates.xlsx")).StatusCode);
    }

    // --- milestones ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Milestones_freeze_the_estimate_and_compare_by_division_and_line()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await PushSnapshotAsync(projectId);
        var sd = await CreateMilestoneAsync(projectId, "SD set", "SchematicDesign");
        var sdEstimate = await GetEstimateAsync(projectId);
        Assert.Equal((sdEstimate.Revision, sdEstimate.TotalCost), (sd.Revision, sd.TotalCost));

        await hub.InvokeAsync<PushAck>(HubNames.PushDelta, new ModelDelta(projectId, "model-1", 2, [TestBuilding.Wall(50)], [], null, DateTimeOffset.UtcNow));
        var current = await GetEstimateAsync(projectId);
        var dd = await CreateMilestoneAsync(projectId, "DD 50%", "DesignDevelopment");
        var custom = await CreateMilestoneAsync(projectId, "Client check-in", MilestoneStages.Custom);
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.PostAsJsonAsync($"/api/projects/{projectId}/milestones", new CreateMilestone("x", "Later"), ContractJson.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.PostAsJsonAsync($"/api/projects/{projectId}/milestones", new CreateMilestone(" ", "Custom"), ContractJson.Options)).StatusCode);

        var list = (await _http.GetFromJsonAsync<List<MilestoneDto>>($"/api/projects/{projectId}/milestones", ContractJson.Options))!;
        Assert.Equal([custom.Id, dd.Id, sd.Id], list.Select(m => m.Id));
        Assert.True(list.All(m => m.IsSampleData && m.LibraryName == "Sample Library 2026 · v1"));

        var cmp = await _http.GetFromJsonAsync<MilestoneComparison>($"/api/projects/{projectId}/milestones/compare?a={sd.Id}&b={dd.Id}", ContractJson.Options);
        Assert.Equal(current.TotalCost - sdEstimate.TotalCost, cmp!.TotalDelta);
        Assert.Equal(current.DirectCost - sdEstimate.DirectCost, cmp.DirectDelta);
        Assert.Equal(cmp.DirectDelta, cmp.Divisions.Sum(d => d.Delta));
        var changedDivision = Assert.Single(cmp.Divisions, d => d.Delta != 0 && d.Lines.Any(l => l.QuantityB > l.QuantityA));
        Assert.Equal(changedDivision.Delta, changedDivision.Lines.Sum(l => l.Delta));
        Assert.Equal(cmp.TotalDelta - cmp.DirectDelta, cmp.Markups.Sum(m => m.Delta));

        var vsCurrent = await _http.GetFromJsonAsync<MilestoneComparison>($"/api/projects/{projectId}/milestones/compare?a={sd.Id}&b=current", ContractJson.Options);
        Assert.Equal(("current", current.TotalCost - sdEstimate.TotalCost), (vsCurrent!.B.Id, vsCurrent.TotalDelta));
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync($"/api/projects/{projectId}/milestones/compare?a={sd.Id}&b={Guid.NewGuid()}")).StatusCode);

        var frozen = await _http.GetFromJsonAsync<EstimateDto>($"/api/projects/{projectId}/milestones/{sd.Id}/estimate", ContractJson.Options);
        Assert.Equal(sdEstimate.TotalCost, frozen!.TotalCost);
    }

    // --- export --------------------------------------------------------------------------------------------------

    /// <summary>UC9: the workbook's numbers sum to exactly what the dashboard shows.</summary>
    [Fact]
    public async Task Excel_export_sums_equal_the_estimate_to_the_cent()
    {
        var projectId = await CreateProjectAsync();
        await PushSnapshotAsync(projectId);
        var estimate = await GetEstimateAsync(projectId);

        var response = await _http.GetAsync($"/api/projects/{projectId}/export?format=xlsx");
        response.EnsureSuccessStatusCode();
        Assert.Equal(EstimateReport.XlsxType, response.Content.Headers.ContentType!.MediaType);
        Assert.EndsWith(".xlsx", response.Content.Headers.ContentDisposition!.FileNameStar ?? response.Content.Headers.ContentDisposition.FileName);
        using var wb = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));

        // Lines → divisions → direct cost.
        var lines = wb.Worksheet(EstimateReport.LinesSheet);
        var byDivision = new Dictionary<string, decimal>();
        var lineCount = 0;
        for (var r = EstimateReport.HeaderRow + 1; !lines.Cell(r, 1).IsEmpty(); r++)
        {
            var code = lines.Cell(r, 1).GetString();
            byDivision[code] = byDivision.GetValueOrDefault(code) + Money(lines.Cell(r, 8));
            lineCount++;
        }
        Assert.Equal(estimate.Divisions.Sum(d => d.Lines.Count), lineCount);
        Assert.Equal(estimate.Divisions.ToDictionary(d => d.Code, d => d.Total), byDivision);
        Assert.Equal(estimate.DirectCost, byDivision.Values.Sum());

        var divisions = wb.Worksheet(EstimateReport.DivisionsSheet);
        var divisionTotals = new List<decimal>();
        var row = EstimateReport.HeaderRow + 1;
        for (; !divisions.Cell(row, 1).IsEmpty(); row++) divisionTotals.Add(Money(divisions.Cell(row, 3)));
        Assert.Equal(estimate.Divisions.Select(d => d.Total), divisionTotals);
        Assert.Equal(estimate.DirectCost, Money(divisions.Cell(row, 3)));

        // Summary: direct + markups = total, each as on the dashboard.
        var summary = wb.Worksheet(EstimateReport.SummarySheet);
        decimal Value(string label) => Money(summary.Column(1).CellsUsed().First(c => c.GetString() == label).CellRight());
        Assert.Equal(estimate.DirectCost, Value("Direct cost"));
        foreach (var m in estimate.Markups) Assert.Equal(m.Amount, Value(m.Name));
        Assert.Equal(estimate.TotalCost, Value("Total cost"));
        Assert.Equal(estimate.TotalCost, estimate.DirectCost + estimate.Markups.Sum(m => m.Amount));
        Assert.Equal(estimate.CostPerSf, Value("Cost per SF"));
        Assert.Equal(estimate.Range!.Low, Value("Likely low"));

        var markups = wb.Worksheet(EstimateReport.MarkupsSheet);
        var lastMarkupRow = markups.LastRowUsed()!.RowNumber();
        Assert.Equal(estimate.TotalCost, Money(markups.Cell(lastMarkupRow, 4)));
        Assert.Equal(estimate.Markups.Sum(m => m.Amount),
            Enumerable.Range(EstimateReport.HeaderRow + 2, estimate.Markups.Count).Sum(r => Money(markups.Cell(r, 3))));

        Assert.Equal(EstimateReport.SampleNotice, summary.Cell(2, 1).GetString());
        Assert.Equal("SIP Panel 6in", wb.Worksheet(EstimateReport.UnpricedSheet).Cell(EstimateReport.HeaderRow + 1, 3).GetString());
    }

    [Fact]
    public async Task Pdf_export_of_the_estimate_and_of_a_milestone()
    {
        var projectId = await CreateProjectAsync();
        await PushSnapshotAsync(projectId);
        var milestone = await CreateMilestoneAsync(projectId, "SD set", "SchematicDesign");

        foreach (var url in new[] { $"/api/projects/{projectId}/export?format=pdf", $"/api/projects/{projectId}/export?format=pdf&milestone={milestone.Id}" })
        {
            var response = await _http.GetAsync(url);
            response.EnsureSuccessStatusCode();
            Assert.Equal(EstimateReport.PdfType, response.Content.Headers.ContentType!.MediaType);
            var bytes = await response.Content.ReadAsByteArrayAsync();
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
            Assert.True(bytes.Length > 2_000);
        }
        var xlsx = await _http.GetAsync($"/api/projects/{projectId}/export?format=xlsx&milestone={milestone.Id}");
        using var wb = new XLWorkbook(new MemoryStream(await xlsx.Content.ReadAsByteArrayAsync()));
        Assert.Contains("SD set", wb.Worksheet(EstimateReport.SummarySheet).Cell(1, 1).GetString());

        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GetAsync($"/api/projects/{projectId}/export?format=docx")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync($"/api/projects/{projectId}/export?format=pdf&milestone={Guid.NewGuid()}")).StatusCode);
    }

    // --- benchmarks ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Benchmarks_are_sample_and_the_project_benchmark_follows_location()
    {
        var all = await _http.GetFromJsonAsync<List<BenchmarkDto>>("/api/benchmarks", ContractJson.Options);
        Assert.Equal(SampleBenchmarks.All.Length, all!.Count);
        Assert.True(all.All(b => b.IsSample && b.SourceNote.StartsWith("SAMPLE")));

        var projectId = await CreateProjectAsync("Mixed Use");
        await PushSnapshotAsync(projectId);
        var b = await _http.GetFromJsonAsync<ProjectBenchmarkDto>($"/api/projects/{projectId}/benchmark", ContractJson.Options);
        Assert.Equal(("mixed-use", 184.00m, 234.60m, 312.80m, 0.92m), (b!.BuildingType, b.LowPerSf, b.MedianPerSf, b.HighPerSf, b.LocationFactor));
        var perSf = (await GetEstimateAsync(projectId)).CostPerSf;
        Assert.Equal(perSf, b.ProjectCostPerSf);
        Assert.Equal(perSf < 184m ? "below" : perSf > 312.80m ? "above" : "within", b.Position);

        var unknown = await CreateProjectAsync("submarine base");
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync($"/api/projects/{unknown}/benchmark")).StatusCode);
    }

    // --- migration -----------------------------------------------------------------------------------------------

    /// <summary>Spec 03 §4: an M9 database gets library versions, pinned projects and benchmarks from RatesAndReporting.</summary>
    [Fact]
    public async Task Rates_and_reporting_migration_upgrades_an_m9_database()
    {
        var cs = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = "upgrade_m9" }.ConnectionString;
        var options = new DbContextOptionsBuilder<CostLiveDbContext>().UseNpgsql(cs).UseSnakeCaseNamingConvention().Options;
        await using var db = new CostLiveDbContext(options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261104001130_EstimateDepth");

        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO organizations (id, name, slug, created_at) VALUES ('00000000-0000-0000-0000-00000000d001', 'Demo Firm', 'demo', now());
            INSERT INTO location_factors (id, region_code, name, factor, is_sample) VALUES ('00000000-0000-0000-0000-00000000e002', 'US-NC-CLT', 'Charlotte, NC', 0.92, true);
            INSERT INTO cost_libraries (id, organization_id, name, source, is_sample, created_at) VALUES
                ('00000000-0000-0000-0000-00000000c001', NULL, 'Sample Library 2026', 'sample', true, now()),
                ('00000000-0000-0000-0000-0000000cf001', '00000000-0000-0000-0000-00000000d001', 'Firm rates', 'firm', false, '2026-06-15T12:00:00Z');
            INSERT INTO cost_items (id, cost_library_id, code, uniformat, description, unit, rate, waste_factor, carbon_factor, notes) VALUES
                (gen_random_uuid(), '00000000-0000-0000-0000-00000000c001', 'A1010.10', 'A1010', 'Spread footings', 'CY', 650, 0.03, 260, 'SAMPLE'),
                (gen_random_uuid(), '00000000-0000-0000-0000-00000000c001', 'D20.ALW', 'D2000', 'Plumbing allowance', 'GSF', 9, 0, NULL, 'SAMPLE'),
                (gen_random_uuid(), '00000000-0000-0000-0000-0000000cf001', 'A1010.10', 'A1010', 'Spread footings', 'CY', 700, 0.03, NULL, NULL);
            INSERT INTO projects (id, organization_id, name, cost_library_id, location_factor_id, budget, current_revision, created_at, updated_at) VALUES
                ('00000000-0000-0000-0000-00000000b001', '00000000-0000-0000-0000-00000000d001', 'Demo Building',
                 '00000000-0000-0000-0000-00000000c001', '00000000-0000-0000-0000-00000000e002', 10500000.00, 0, now(), now()),
                ('00000000-0000-0000-0000-00000000b002', '00000000-0000-0000-0000-00000000d001', 'Firm Project',
                 '00000000-0000-0000-0000-0000000cf001', '00000000-0000-0000-0000-00000000e002', NULL, 0, now(), now());
            """);

        await migrator.MigrateAsync();

        var versions = await db.CostLibraryVersions.AsNoTracking().ToListAsync();
        Assert.Equal(2, versions.Count);
        var sample = versions.Single(v => v.CostLibraryId == DbSeeder.SampleLibraryId);
        Assert.Equal((DbSeeder.SampleLibraryV1Id, 1, DbSeeder.SampleCostIndexDate, true, DbSeeder.SampleSourceNote),
            (sample.Id, sample.Version, sample.CostIndexDate, sample.IsSample, sample.SourceNote));
        var firm = versions.Single(v => v.CostLibraryId != DbSeeder.SampleLibraryId);
        Assert.Equal((1, new DateOnly(2026, 6, 15), false), (firm.Version, firm.CostIndexDate, firm.IsSample));

        var items = await db.CostItems.AsNoTracking().ToListAsync();
        Assert.All(items, i => Assert.Equal(i.CostLibraryId == DbSeeder.SampleLibraryId ? sample.Id : firm.Id, i.CostLibraryVersionId));
        var projects = await db.Projects.AsNoTracking().OrderBy(p => p.Name).ToListAsync();
        Assert.Equal([sample.Id, firm.Id], projects.Select(p => p.CostLibraryVersionId));
        Assert.All(projects, p => Assert.Null(p.EscalationMidpoint));
        Assert.Equal(SampleBenchmarks.All.Length, await db.Benchmarks.CountAsync());

        // The same code can now exist once per version.
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO cost_library_versions (id, cost_library_id, version, cost_index_date, source_note, is_sample, created_at)
                VALUES ('00000000-0000-0000-0000-0000000cf102', '00000000-0000-0000-0000-0000000cf001', 2, '2026-10-01', 'v2', false, now());
            INSERT INTO cost_items (id, cost_library_id, cost_library_version_id, code, uniformat, description, unit, rate, waste_factor)
                VALUES (gen_random_uuid(), '00000000-0000-0000-0000-0000000cf001', '00000000-0000-0000-0000-0000000cf102', 'A1010.10', 'A1010', 'Spread footings', 'CY', 720, 0.03);
            """);

        await db.Database.EnsureDeletedAsync();
    }

    // --- helpers -------------------------------------------------------------------------------------------------

    private static decimal Money(IXLCell cell) => Math.Round((decimal)cell.GetDouble(), 2, MidpointRounding.AwayFromZero);

    private static int FindRow(IXLWorksheet ws, string code) =>
        ws.Column(1).CellsUsed().First(c => c.GetString() == code).Address.RowNumber;

    private static byte[] EditSheet(byte[] xlsx, Action<IXLWorksheet> edit)
    {
        using var wb = new XLWorkbook(new MemoryStream(xlsx));
        edit(wb.Worksheet(RateSheet.SheetName));
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static byte[] OneRowSheet(string code, string uniformat, string description, string unit, decimal rate)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("My rates");
        string[] headers = ["code", "uniformat", "description", "UoM", "rate"];
        for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        ws.Cell(2, 1).Value = code;
        ws.Cell(2, 2).Value = uniformat;
        ws.Cell(2, 3).Value = description;
        ws.Cell(2, 4).Value = unit;
        ws.Cell(2, 5).Value = rate;
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private Task<HttpResponseMessage> UploadRawAsync(Guid libraryId, byte[] bytes, string fileName, string? mode = null, string? costIndexDate = null)
    {
        var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(EstimateReport.XlsxType);
        content.Add(file, "file", fileName);
        if (mode is not null) content.Add(new StringContent(mode), "mode");
        if (costIndexDate is not null) content.Add(new StringContent(costIndexDate), "costIndexDate");
        return _http.PostAsync($"/api/cost-libraries/{libraryId}/imports", content);
    }

    private async Task<RateImportPreview> UploadAsync(Guid libraryId, byte[] bytes, string fileName, string? mode = null, string? costIndexDate = null)
    {
        var response = await UploadRawAsync(libraryId, bytes, fileName, mode, costIndexDate);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RateImportPreview>(ContractJson.Options))!;
    }

    private async Task<MilestoneDto> CreateMilestoneAsync(Guid projectId, string name, string stage)
    {
        var response = await _http.PostAsJsonAsync($"/api/projects/{projectId}/milestones", new CreateMilestone(name, stage), ContractJson.Options);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MilestoneDto>(ContractJson.Options))!;
    }

    private Task<HttpResponseMessage> PatchAsync(Guid projectId, UpdateProject body) =>
        _http.PatchAsJsonAsync($"/api/projects/{projectId}", body, ContractJson.Options);

    private async Task<Guid> CreateProjectAsync(string buildingType = "test")
    {
        var response = await _http.PostAsJsonAsync("/api/projects",
            new CreateProject($"Test {Guid.NewGuid():N}", buildingType, ApiFactory.CharlotteFactorId, DbSeeder.SampleLibraryId, 5_000_000m),
            ContractJson.Options);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProjectDetail>(ContractJson.Options))!.Id;
    }

    private async Task<ProjectDetail> GetProjectAsync(Guid projectId) =>
        (await _http.GetFromJsonAsync<ProjectDetail>($"/api/projects/{projectId}", ContractJson.Options))!;

    private async Task<EstimateDto> GetEstimateAsync(Guid projectId) =>
        (await _http.GetFromJsonAsync<EstimateDto>($"/api/projects/{projectId}/estimate", ContractJson.Options))!;

    private async Task<HubConnection> PushSnapshotAsync(Guid projectId)
    {
        var hub = factory.CreateHubConnection();
        await hub.StartAsync();
        var hello = await hub.InvokeAsync<HelloResult>(HubNames.Hello,
            new ConnectorHello(projectId, "model-1", "Test.rvt", SchemaVersion.Current, "test-0.1", "test"));
        Assert.True(hello.Accepted, hello.Message);
        await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));
        return hub;
    }
}
