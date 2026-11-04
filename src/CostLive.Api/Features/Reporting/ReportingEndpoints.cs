using CostLive.Api.Auth;
using CostLive.Api.Data;
using CostLive.Api.Live;
using CostLive.Contracts;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Features;

/// <summary>M10 rates and reporting (spec 04 §7–9). Program.cs maps everything here with one call.</summary>
public static class ReportingEndpoints
{
    public static void MapRatesAndReportingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapLibraryVersionEndpoints();
        app.MapRateImportEndpoints();
        app.MapMilestoneEndpoints();
        app.MapExportEndpoints();
        app.MapBenchmarkEndpoints();
    }

    private static void MapExportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/projects/{id:guid}/export", async (Guid id, string? format, Guid? milestone, CostLiveDbContext db,
            LivePipeline pipeline, CancellationToken ct) =>
        {
            var fmt = (format ?? "pdf").Trim().ToLowerInvariant();
            if (fmt is not ("pdf" or "xlsx"))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["format"] = ["Format is pdf or xlsx"] });

            var project = await db.Projects.AsNoTracking().Include(p => p.LocationFactor).SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();

            EstimateDto? estimate;
            string title, stage, fileStem;
            DateTimeOffset date;
            if (milestone is { } mid)
            {
                var m = await db.EstimateMilestones.AsNoTracking().SingleOrDefaultAsync(x => x.Id == mid && x.ProjectId == id, ct);
                if (m is null) return Results.NotFound();
                estimate = MilestoneEndpoints.Estimate(m);
                (title, stage, date, fileStem) = (m.Name, m.Stage, m.FrozenAt, RateImportEndpoints.Slug(m.Name));
            }
            else
            {
                estimate = await pipeline.CurrentEstimateAsync(id, ct);
                if (estimate is null) return Results.NotFound();
                (title, stage, date, fileStem) = ("Current estimate", (estimate.Range?.Stage ?? Enum.Parse<DesignStage>(project.DesignStage)).ToString(),
                    estimate.ComputedAt, $"rev{estimate.Revision}");
            }

            var lf = project.LocationFactor!;
            var header = new ReportHeader(project.Name, project.BuildingType, title, stage, estimate.Revision, date,
                estimate.LibraryName, estimate.CostIndexDate, lf.Name, lf.Factor);
            var name = $"{RateImportEndpoints.Slug(project.Name)}-{fileStem}";
            return fmt == "pdf"
                ? Results.File(EstimateReport.Pdf(header, estimate), EstimateReport.PdfType, $"{name}.pdf")
                : Results.File(EstimateReport.Xlsx(header, estimate), EstimateReport.XlsxType, $"{name}.xlsx");
        }).ForProject(ProjectAccess.Read);
    }

    private static void MapBenchmarkEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/benchmarks", async (CostLiveDbContext db, CancellationToken ct) =>
            (await db.Benchmarks.AsNoTracking().OrderBy(b => b.Name).ToListAsync(ct)).Select(ToDto)).RequireMember(OrgRole.Viewer);

        app.MapGet("/api/projects/{id:guid}/benchmark", async (Guid id, CostLiveDbContext db, LivePipeline pipeline, CancellationToken ct) =>
        {
            var project = await db.Projects.AsNoTracking().Include(p => p.LocationFactor).SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();
            var key = Normalize(project.BuildingType);
            var benchmark = key.Length == 0 ? null
                : (await db.Benchmarks.AsNoTracking().ToListAsync(ct)).FirstOrDefault(b => Normalize(b.BuildingType) == key || Normalize(b.Name) == key);
            if (benchmark is null)
                return Results.Problem(title: "No benchmark", detail: $"No benchmark for building type \"{project.BuildingType}\"", statusCode: StatusCodes.Status404NotFound);

            var factor = project.LocationFactor!.Factor;
            decimal Adjust(decimal v) => Math.Round(v * factor, 2, MidpointRounding.AwayFromZero);
            var (low, median, high) = (Adjust(benchmark.LowPerSf), Adjust(benchmark.MedianPerSf), Adjust(benchmark.HighPerSf));
            var perSf = (await pipeline.CurrentEstimateAsync(id, ct))?.CostPerSf;
            var position = perSf switch { null => null, var p when p < low => "below", var p when p > high => "above", _ => "within" };
            return Results.Ok(new ProjectBenchmarkDto(benchmark.BuildingType, benchmark.Name, low, median, high, factor,
                benchmark.IsSample, benchmark.SourceNote, perSf, position));
        }).ForProject(ProjectAccess.Read);
    }

    private static BenchmarkDto ToDto(Benchmark b) =>
        new(b.BuildingType, b.Name, b.LowPerSf, b.MedianPerSf, b.HighPerSf, b.IsSample, b.SourceNote);

    private static string Normalize(string? s) => new((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
