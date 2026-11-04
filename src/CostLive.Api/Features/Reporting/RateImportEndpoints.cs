using System.Text.Json;
using CostLive.Api.Auth;
using CostLive.Api.Data;
using CostLive.Contracts;
using CostLive.Engine;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Features;

/// <summary>
/// Excel rate import (UC7, spec 04 §7.2): upload → preview → commit as a new library version.
/// The shared SAMPLE library is never changed: importing against it creates (on commit) the organization's own copy.
/// </summary>
public static class RateImportEndpoints
{
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static void MapRateImportEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/cost-libraries/{libraryId:guid}");

        g.MapGet("/import-template", async (Guid libraryId, Caller caller, CostLiveDbContext db, CancellationToken ct) =>
        {
            var lib = await LibraryVersions.Visible(db, caller.Org).AsNoTracking().SingleOrDefaultAsync(l => l.Id == libraryId, ct);
            if (lib is null) return Results.NotFound();
            var (targetLib, _) = await ResolveTargetAsync(db, lib, caller.Org, ct);
            var source = targetLib ?? lib;
            var version = await LibraryVersions.LatestAsync(db, source.Id, ct);
            if (version is null) return Results.NotFound();
            var items = await db.CostItems.AsNoTracking().Where(i => i.CostLibraryVersionId == version.Id).ToListAsync(ct);
            var bytes = RateSheet.Template(LibraryVersions.Label(source.Name, version.Version), version.IsSample || source.IsSample, items);
            return Results.File(bytes, XlsxType, $"costlive-rates-{Slug(source.Name)}-v{version.Version}.xlsx");
        }).RequireMember(OrgRole.Viewer);

        g.MapPost("/imports", async (Guid libraryId, HttpRequest request, Caller caller, CostLiveDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var lib = await LibraryVersions.Visible(db, caller.Org).AsNoTracking().SingleOrDefaultAsync(l => l.Id == libraryId, ct);
            if (lib is null) return Results.NotFound();
            if (request.ContentLength > RateSheet.MaxBytes + 64 * 1024) return TooLarge();
            if (!request.HasFormContentType) return Invalid("file", "Upload the sheet as multipart/form-data with a \"file\" field");

            IFormCollection form;
            try { form = await request.ReadFormAsync(ct); }
            catch (InvalidDataException) { return TooLarge(); }
            var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
            if (file is null || file.Length == 0) return Invalid("file", "Choose an .xlsx file");
            if (file.Length > RateSheet.MaxBytes) return TooLarge();
            if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) return Invalid("file", "Only .xlsx files can be imported");

            var mode = string.IsNullOrWhiteSpace(form["mode"]) ? ImportModes.Replace : form["mode"].ToString().Trim().ToLowerInvariant();
            if (mode is not (ImportModes.Replace or ImportModes.Merge)) return Invalid("mode", "Mode is replace or merge");
            var indexDate = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            if (!string.IsNullOrWhiteSpace(form["costIndexDate"]) && !DateOnly.TryParseExact(form["costIndexDate"].ToString(), "yyyy-MM-dd", out indexDate))
                return Invalid("costIndexDate", "Use yyyy-mm-dd");
            var fileName = Path.GetFileName(file.FileName);
            var note = string.IsNullOrWhiteSpace(form["sourceNote"]) ? $"Imported from {fileName}" : form["sourceNote"].ToString().Trim();

            RateSheet.Sheet sheet;
            try
            {
                await using var stream = new MemoryStream();
                await file.CopyToAsync(stream, ct);
                stream.Position = 0;
                sheet = RateSheet.Parse(stream);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Invalid("file", "The file is not a readable .xlsx workbook");
            }

            var (targetLib, _) = await ResolveTargetAsync(db, lib, caller.Org, ct);
            var baseVersion = await LibraryVersions.LatestAsync(db, (targetLib ?? lib).Id, ct);
            var baseItems = baseVersion is null ? [] : await db.CostItems.AsNoTracking().Where(i => i.CostLibraryVersionId == baseVersion.Id).ToListAsync(ct);
            var rules = await RulesForTargetAsync(db, targetLib ?? lib, caller.Org, ct);

            var preview = BuildPreview(Guid.CreateVersion7(), lib, targetLib, baseVersion, fileName, mode, indexDate, note, sheet, baseItems, rules);
            db.RateImports.Add(new RateImport
            {
                Id = preview.ImportId,
                OrganizationId = caller.Org,
                CostLibraryId = lib.Id,
                BaseVersionId = baseVersion?.Id,
                FileName = fileName,
                Mode = mode,
                CostIndexDate = indexDate,
                SourceNote = note,
                Payload = JsonSerializer.Serialize(preview, ContractJson.Options),
                CreatedAt = clock.GetUtcNow(),
                CreatedBy = caller.UserId,
            });
            await db.SaveChangesAsync(ct);
            return Results.Ok(preview);
        }).WithFormOptions(multipartBodyLengthLimit: RateSheet.MaxBytes + 64 * 1024).RequireMember(OrgRole.Architect);

        g.MapGet("/imports/{importId:guid}", async (Guid libraryId, Guid importId, Caller caller, CostLiveDbContext db, CancellationToken ct) =>
        {
            var import = await db.RateImports.AsNoTracking()
                .SingleOrDefaultAsync(i => i.Id == importId && i.CostLibraryId == libraryId && i.OrganizationId == caller.Org, ct);
            return import is null ? Results.NotFound() : Results.Ok(JsonSerializer.Deserialize<RateImportPreview>(import.Payload, ContractJson.Options));
        }).RequireMember(OrgRole.Viewer);

        g.MapPost("/imports/{importId:guid}/commit", async (Guid libraryId, Guid importId, Caller caller, CostLiveDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var import = await db.RateImports
                .SingleOrDefaultAsync(i => i.Id == importId && i.CostLibraryId == libraryId && i.OrganizationId == caller.Org, ct);
            if (import is null) return Results.NotFound();
            if (import.CommittedVersionId is not null) return Conflict("This import was already committed");
            var preview = JsonSerializer.Deserialize<RateImportPreview>(import.Payload, ContractJson.Options)!;
            if (!preview.CanCommit) return Conflict($"Fix the {preview.ErrorCount} error(s) in the sheet and upload it again");

            var lib = await LibraryVersions.Visible(db, caller.Org).AsNoTracking().SingleAsync(l => l.Id == libraryId, ct);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var (targetLib, _) = await ResolveTargetAsync(db, lib, caller.Org, ct);
            var current = await LibraryVersions.LatestAsync(db, (targetLib ?? lib).Id, ct);
            if (current?.Id != import.BaseVersionId) return Conflict("The library changed since this preview; upload the sheet again");

            var now = clock.GetUtcNow();
            var org = await db.Organizations.AsNoTracking().SingleAsync(o => o.Id == import.OrganizationId, ct);
            if (targetLib is null)
            {
                // Copy-on-write: the organization's own library, starting from the shared one's firm rules.
                targetLib = new CostLibrary
                {
                    Id = Guid.CreateVersion7(),
                    OrganizationId = org.Id,
                    Name = $"{org.Name} rates",
                    Source = "firm",
                    IsSample = false,
                    BasedOnLibraryId = lib.Id,
                    CreatedAt = now,
                };
                db.CostLibraries.Add(targetLib);
                var firmRules = await db.MappingRules.AsNoTracking()
                    .Where(r => r.OrganizationId == org.Id && r.ProjectId == null && r.CostLibraryId == lib.Id)
                    .OrderBy(r => r.Id).ToListAsync(ct);
                foreach (var r in firmRules)
                    db.MappingRules.Add(CopyRule(r, targetLib.Id, now));
                await db.SaveChangesAsync(ct);
            }

            var baseItems = current is null ? [] : await db.CostItems.AsNoTracking().Where(i => i.CostLibraryVersionId == current.Id).ToListAsync(ct);
            var imported = preview.Items.Select(r => new CostItem(r.Code!, r.Uniformat!, r.Description!, Enum.Parse<CostUnit>(r.Unit!),
                r.Rate!.Value, r.WasteFactor ?? 0m, r.CarbonFactor)).ToList();
            var notes = preview.Items.ToDictionary(r => r.Code!, r => r.Notes, StringComparer.Ordinal);
            var codes = imported.Select(i => i.Code).ToHashSet(StringComparer.Ordinal);
            var final = preview.Mode == ImportModes.Merge
                ? baseItems.Where(b => !codes.Contains(b.Code)).Select(b => (Item: Pricing.PricingContextLoader.ToItem(b), b.Notes))
                    .Concat(imported.Select(i => (Item: i, Notes: notes[i.Code]))).ToList()
                : imported.Select(i => (Item: i, Notes: notes[i.Code])).ToList();

            var ruleErrors = RuleIssues(final.Select(f => f.Item).ToList(), await RulesForTargetAsync(db, targetLib, caller.Org, ct));
            if (ruleErrors.Count > 0) return Conflict(string.Join("; ", ruleErrors.Select(e => e.Message)));

            var version = new CostLibraryVersion
            {
                Id = Guid.CreateVersion7(),
                CostLibraryId = targetLib.Id,
                Version = (current is not null && current.CostLibraryId == targetLib.Id ? current.Version : 0) + 1,
                CostIndexDate = import.CostIndexDate,
                SourceNote = import.SourceNote,
                IsSample = final.Any(f => f.Notes?.Contains("SAMPLE", StringComparison.OrdinalIgnoreCase) == true),
                CreatedAt = now,
                CreatedBy = caller.UserId,
            };
            db.CostLibraryVersions.Add(version);
            db.CostItems.AddRange(final.OrderBy(f => f.Item.Code, StringComparer.Ordinal).Select(f => new CostItemEntity
            {
                Id = Guid.CreateVersion7(),
                CostLibraryId = targetLib.Id,
                CostLibraryVersionId = version.Id,
                Code = f.Item.Code,
                Uniformat = f.Item.Uniformat,
                Description = f.Item.Description,
                Unit = f.Item.Unit.ToString(),
                Rate = f.Item.Rate,
                WasteFactor = f.Item.WasteFactor,
                CarbonFactor = f.Item.CarbonFactor,
                Notes = f.Notes,
            }));
            import.CommittedVersionId = version.Id;
            Audit.Record(db, org.Id, now, "cost_library_version", version.Id.ToString(), "create", null,
                new { library = targetLib.Name, version.Version, import = import.Id, import.FileName, preview.Added, preview.Changed, preview.Removed });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            var dto = LibraryVersions.ToDto(targetLib, version, final.Count, isPinned: false, isLatest: true);
            return Results.Created($"/api/cost-libraries/{targetLib.Id}/versions", dto);
        }).RequireMember(OrgRole.Architect);
    }

    /// <summary>
    /// Where a commit lands: the library itself when the organization owns it, else the organization's existing copy of it
    /// (null when the commit has to create one).
    /// </summary>
    internal static async Task<(CostLibrary? Target, bool IsCopy)> ResolveTargetAsync(CostLiveDbContext db, CostLibrary lib, Guid org, CancellationToken ct)
    {
        if (lib.OrganizationId == org) return (lib, false);
        var copy = await db.CostLibraries.AsNoTracking()
            .Where(l => l.OrganizationId == org && l.BasedOnLibraryId == lib.Id)
            .OrderBy(l => l.CreatedAt).FirstOrDefaultAsync(ct);
        return (copy, true);
    }

    /// <summary>Every rule (firm and project) of the organization on the library: they must still fit after the import.</summary>
    private static Task<List<MappingRuleEntity>> RulesForTargetAsync(CostLiveDbContext db, CostLibrary lib, Guid org, CancellationToken ct) =>
        db.MappingRules.AsNoTracking().Where(r => r.OrganizationId == org && r.CostLibraryId == lib.Id).ToListAsync(ct);

    private static MappingRuleEntity CopyRule(MappingRuleEntity r, Guid libraryId, DateTimeOffset now) => new()
    {
        OrganizationId = r.OrganizationId, ProjectId = null, CostLibraryId = libraryId, Category = r.Category,
        TypeNameEquals = r.TypeNameEquals, TypeNameContains = r.TypeNameContains, FamilyNameContains = r.FamilyNameContains,
        ParamKey = r.ParamKey, ParamValue = r.ParamValue, MaterialContains = r.MaterialContains, LayerFunction = r.LayerFunction,
        RoomFinish = r.RoomFinish, QuantitySource = r.QuantitySource, CostItemCode = r.CostItemCode, Priority = r.Priority,
        CreatedBy = r.CreatedBy, CreatedAt = now,
    };

    /// <summary>Rules pointing at a code the version would lack, or at a unit their quantity source can't price.</summary>
    internal static List<RateImportIssue> RuleIssues(IReadOnlyList<CostItem> items, IReadOnlyList<MappingRuleEntity> rules)
    {
        var byCode = items.ToDictionary(i => i.Code, StringComparer.Ordinal);
        var issues = new List<RateImportIssue>();
        foreach (var g in rules.GroupBy(r => r.CostItemCode).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var count = g.Count();
            var used = $"used by {count} mapping rule{(count == 1 ? "" : "s")}";
            if (!byCode.TryGetValue(g.Key, out var item))
            {
                issues.Add(new RateImportIssue(0, RateSheet.Code, IssueSeverity.Error, $"{g.Key} is {used} and would be removed; keep it in the sheet or import in merge mode"));
                continue;
            }
            foreach (var source in g.Select(r => Enum.Parse<QuantitySource>(r.QuantitySource)).Distinct())
            {
                var unit = PricingContext.UnitFor(source);
                if (item.Unit != unit)
                    issues.Add(new RateImportIssue(0, RateSheet.Unit, IssueSeverity.Error, $"{g.Key} is {used} that price by {source} ({unit}), but the sheet gives unit {item.Unit}"));
            }
        }
        return issues;
    }

    internal static RateImportPreview BuildPreview(
        Guid importId, CostLibrary lib, CostLibrary? target, CostLibraryVersion? baseVersion, string fileName, string mode,
        DateOnly indexDate, string note, RateSheet.Sheet sheet, IReadOnlyList<CostItemEntity> baseItems, IReadOnlyList<MappingRuleEntity> rules)
    {
        var old = baseItems.ToDictionary(i => i.Code, StringComparer.Ordinal);
        var rows = new List<RateImportRow>();
        foreach (var p in sheet.Rows)
        {
            var oldItem = p.Code is null ? null : old.GetValueOrDefault(p.Code);
            var issues = new List<RateImportIssue>(p.Issues);
            if (p.IsValid && oldItem is not null && oldItem.Rate > 0 && p.Rate is { } rate && Math.Abs(rate - oldItem.Rate) / oldItem.Rate > 0.5m)
                issues.Add(new RateImportIssue(p.Row, RateSheet.Rate, IssueSeverity.Warning,
                    $"Rate changes by {(rate - oldItem.Rate) / oldItem.Rate:+0%;-0%} ({oldItem.Rate:0.00##} → {rate:0.00##})"));
            var status = !p.IsValid ? "invalid"
                : oldItem is null ? "added"
                : Same(oldItem, p) ? "unchanged" : "changed";
            rows.Add(new RateImportRow(p.Row, p.Code, p.Uniformat, p.Description, p.Unit, p.Rate, p.WasteFactor, p.CarbonFactor, p.Notes,
                status, oldItem?.Rate, issues));
        }

        var sheetCodes = sheet.Rows.Where(r => r.Code is not null).Select(r => r.Code!).ToHashSet(StringComparer.Ordinal);
        var removed = mode == ImportModes.Merge || sheet.Rows.Count == 0
            ? []
            : baseItems.Where(b => !sheetCodes.Contains(b.Code)).OrderBy(b => b.Code, StringComparer.Ordinal)
                .Select(b => new RemovedItemDto(b.Code, b.Description, b.Unit, b.Rate)).ToList();

        var issuesAll = sheet.SheetIssues.Concat(rows.SelectMany(r => r.Issues)).ToList();
        if (rows.Count > 0 && rows.All(r => r.Status != "invalid"))
        {
            // Rules must still price after the import (only meaningful once every row parses).
            var finalItems = rows.Select(r => new CostItem(r.Code!, r.Uniformat!, r.Description!, Enum.Parse<CostUnit>(r.Unit!), r.Rate!.Value, r.WasteFactor ?? 0m, r.CarbonFactor))
                .Concat(mode == ImportModes.Merge
                    ? baseItems.Where(b => !sheetCodes.Contains(b.Code)).Select(Pricing.PricingContextLoader.ToItem)
                    : [])
                .ToList();
            var rowByCode = rows.ToDictionary(r => r.Code!, r => r.Row, StringComparer.Ordinal);
            foreach (var issue in RuleIssues(finalItems, rules))
            {
                var code = issue.Message.Split(' ')[0];
                issuesAll.Add(issue with { Row = rowByCode.GetValueOrDefault(code) });
            }
        }

        var errors = issuesAll.Count(i => i.Severity == IssueSeverity.Error);
        var nextVersion = (target is not null && baseVersion is not null && baseVersion.CostLibraryId == target.Id ? baseVersion.Version : 0) + 1;
        return new RateImportPreview(importId, lib.Id, target?.Id, target?.Name ?? "Your firm's own copy of " + lib.Name,
            baseVersion?.Version, nextVersion, fileName, mode, indexDate, note,
            rows.Count, rows.Count(r => r.Status == "added"), rows.Count(r => r.Status == "changed"), rows.Count(r => r.Status == "unchanged"),
            removed.Count, errors, issuesAll.Count(i => i.Severity == IssueSeverity.Warning), errors == 0 && rows.Count > 0,
            rows, removed, issuesAll.OrderBy(i => i.Row).ThenBy(i => i.Severity == IssueSeverity.Error ? 0 : 1).ToList());
    }

    private static bool Same(CostItemEntity old, ParsedRate p) =>
        old.Uniformat == p.Uniformat && old.Description == p.Description && old.Unit == p.Unit
        && old.Rate == p.Rate && old.WasteFactor == (p.WasteFactor ?? 0m) && old.CarbonFactor == p.CarbonFactor;

    internal static string Slug(string s) =>
        string.Join('-', new string(s.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static IResult TooLarge() =>
        Results.Problem(title: "File too large", detail: $"Rate sheets are limited to {RateSheet.MaxBytes / (1024 * 1024)} MB",
            statusCode: StatusCodes.Status413PayloadTooLarge);

    private static IResult Conflict(string detail) =>
        Results.Problem(title: "Can't commit this import", detail: detail, statusCode: StatusCodes.Status409Conflict);
}
