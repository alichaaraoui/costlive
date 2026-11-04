using System.Globalization;
using ClosedXML.Excel;
using CostLive.Contracts;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace CostLive.Api.Features;

/// <summary>Title block of an exported estimate (spec 04 §9).</summary>
public sealed record ReportHeader(
    string ProjectName, string? BuildingType, string Title, string Stage, long Revision, DateTimeOffset Date,
    string? LibraryName, DateOnly? CostIndexDate, string LocationName, decimal LocationFactor);

/// <summary>
/// PDF (QuestPDF, Community license) and Excel (ClosedXML) exports of an <see cref="EstimateDto"/> (UC9). Both print the
/// DTO's own rounded numbers and never recompute them, so they match the dashboard to the cent.
/// </summary>
public static class EstimateReport
{
    public const string PdfType = "application/pdf";
    public const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public const string SummarySheet = "Summary", DivisionsSheet = "Divisions", LinesSheet = "Lines", MarkupsSheet = "Markups",
        UnpricedSheet = "Unpriced", OptionsSheet = "Options", CarbonSheet = "Carbon";

    /// <summary>Row of the column headers on every table sheet (rows 1–2: title and SAMPLE banner).</summary>
    public const int HeaderRow = 4;

    public const string SampleNotice = "SAMPLE DATA: illustrative rates, not from any licensed source. Not for pricing real work.";

    static EstimateReport()
    {
        // QuestPDF Community license: free for individuals, non-profits and companies under $1M annual revenue
        // (docs/architecture.md). Revisit before CostLive's revenue passes that line.
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;
    }

    public static string StageName(string stage) => stage switch
    {
        nameof(DesignStage.Concept) => "Concept",
        nameof(DesignStage.SchematicDesign) => "Schematic Design",
        nameof(DesignStage.DesignDevelopment) => "Design Development",
        nameof(DesignStage.ConstructionDocuments) => "Construction Documents",
        _ => stage,
    };

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Money(decimal v) => (v < 0 ? "-$" : "$") + Math.Abs(v).ToString("#,##0.00", Inv);
    public static string Money(decimal? v) => v is { } x ? Money(x) : "-";
    private static string Signed(decimal v) => (v > 0 ? "+" : "") + Money(v);
    private static string Pct(decimal v) => (v * 100m).ToString("0.##", Inv) + "%";
    private static string Num(decimal v) => v.ToString("#,##0.00", Inv);
    private static string Num(double v) => v.ToString("#,##0", Inv);
    private static decimal? PerSf(decimal amount, double gfa) => gfa > 0 ? Math.Round(amount / (decimal)gfa, 2, MidpointRounding.AwayFromZero) : null;

    // --- Excel ------------------------------------------------------------------------------------------------

    public static byte[] Xlsx(ReportHeader h, EstimateDto e)
    {
        using var wb = new XLWorkbook();
        var gfa = e.GrossFloorAreaSf;

        var s = wb.AddWorksheet(SummarySheet);
        Banner(s, h, e);
        var r = HeaderRow;
        void Row(string label, XLCellValue value, string? format = null, string? note = null)
        {
            s.Cell(r, 1).Value = label;
            s.Cell(r, 2).Value = value;
            if (format is not null) s.Cell(r, 2).Style.NumberFormat.Format = format;
            if (note is not null) s.Cell(r, 3).Value = note;
            r++;
        }
        const string money = "#,##0.00";
        Row("Project", h.ProjectName);
        Row("Building type", h.BuildingType ?? "");
        Row("Report", h.Title);
        Row("Stage", StageName(h.Stage));
        Row("Revision", h.Revision);
        Row("Date", h.Date.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", Inv));
        Row("Library", h.LibraryName ?? "");
        Row("Cost index date", h.CostIndexDate?.ToString("yyyy-MM-dd", Inv) ?? "");
        Row("Location", $"{h.LocationName} (x{h.LocationFactor.ToString("0.00##", Inv)})");
        Row("Data", e.IsSampleData ? "SAMPLE" : "Project rates");
        r++;
        Row("Direct cost", e.DirectCost, money);
        foreach (var m in e.Markups) Row(m.Name, m.Amount, money, Pct(m.Percent));
        Row("Total cost", e.TotalCost, money);
        s.Cell(r - 1, 1).Style.Font.Bold = true;
        s.Cell(r - 1, 2).Style.Font.Bold = true;
        r++;
        if (e.Range is { } range)
        {
            Row("Likely low", range.Low, money, Pct(range.LowPercent));
            Row("Likely high", range.High, money, "+" + Pct(range.HighPercent));
        }
        Row("Cost per SF", e.CostPerSf is { } cps ? cps : Blank.Value, money);
        Row("Gross floor area (SF)", gfa, "#,##0");
        Row("Budget", e.Budget is { } bud ? bud : Blank.Value, money);
        Row("Variance (total - budget)", e.Variance is { } v ? v : Blank.Value, money);
        Row("Budget status", (e.BudgetStatus ?? BudgetStatus.None).ToString());
        Row("Priced coverage", e.PricedCoverage, "0.0%");
        Row("Elements", e.ElementCount);
        s.Column(1).Width = 28;
        s.Column(2).Width = 22;
        s.Column(3).Width = 14;

        var d = Table(wb, DivisionsSheet, h, e, ["Code", "Division", "Total", "$/SF", "Share of direct", "kgCO2e"]);
        r = HeaderRow + 1;
        foreach (var div in e.Divisions)
        {
            d.Cell(r, 1).Value = div.Code;
            d.Cell(r, 2).Value = div.Name;
            d.Cell(r, 3).Value = div.Total;
            if (PerSf(div.Total, gfa) is { } dps) d.Cell(r, 4).Value = dps;
            if (e.DirectCost != 0) d.Cell(r, 5).Value = Math.Round(div.Total / e.DirectCost, 4);
            if (div.CarbonKgCo2e is { } dk) d.Cell(r, 6).Value = dk;
            r++;
        }
        d.Cell(r, 2).Value = "Direct cost";
        d.Cell(r, 3).Value = e.DirectCost;
        d.Row(r).Style.Font.Bold = true;
        Formats(d, (3, money), (4, money), (5, "0.0%"), (6, "#,##0.00"));
        Widths(d, 8, 30, 16, 10, 14, 14);

        var l = Table(wb, LinesSheet, h, e, ["Division", "Code", "Description", "Source", "Quantity", "Unit", "Unit rate", "Total", "Elements", "kgCO2e"]);
        r = HeaderRow + 1;
        foreach (var div in e.Divisions)
        foreach (var line in div.Lines)
        {
            l.Cell(r, 1).Value = div.Code;
            l.Cell(r, 2).Value = line.CostItemCode;
            l.Cell(r, 3).Value = line.Description;
            l.Cell(r, 4).Value = line.Source ?? (line.IsAllowance ? LineSources.Allowance : LineSources.Type);
            l.Cell(r, 5).Value = line.Quantity;
            l.Cell(r, 6).Value = line.Unit;
            l.Cell(r, 7).Value = line.UnitRate;
            l.Cell(r, 8).Value = line.Total;
            l.Cell(r, 9).Value = line.ElementCount;
            if (line.CarbonKgCo2e is { } lk) l.Cell(r, 10).Value = lk;
            r++;
        }
        Formats(l, (5, "#,##0.00"), (7, money), (8, money), (10, "#,##0.00"));
        Widths(l, 9, 12, 44, 11, 13, 6, 12, 16, 9, 13);

        var m2 = Table(wb, MarkupsSheet, h, e, ["Markup", "Percent", "Amount", "Subtotal after"]);
        r = HeaderRow + 1;
        var running = e.DirectCost;
        m2.Cell(r, 1).Value = "Direct cost";
        m2.Cell(r, 4).Value = running;
        r++;
        foreach (var m in e.Markups)
        {
            running += m.Amount;
            m2.Cell(r, 1).Value = m.Name;
            m2.Cell(r, 2).Value = m.Percent;
            m2.Cell(r, 3).Value = m.Amount;
            m2.Cell(r, 4).Value = running;
            r++;
        }
        m2.Cell(r, 1).Value = "Total cost";
        m2.Cell(r, 4).Value = e.TotalCost;
        m2.Row(r).Style.Font.Bold = true;
        Formats(m2, (2, "0.00%"), (3, money), (4, money));
        Widths(m2, 28, 10, 16, 18);

        var u = Table(wb, UnpricedSheet, h, e, ["Category", "Family", "Type", "Count", "Element ids"]);
        r = HeaderRow + 1;
        foreach (var t in e.Unpriced)
        {
            u.Cell(r, 1).Value = t.Category;
            u.Cell(r, 2).Value = t.FamilyName;
            u.Cell(r, 3).Value = t.TypeName;
            u.Cell(r, 4).Value = t.Count;
            u.Cell(r, 5).Value = string.Join(", ", t.ElementIds.Take(200)) + (t.ElementIds.Count > 200 ? ", …" : "");
            r++;
        }
        Widths(u, 22, 24, 30, 8, 60);

        var o = Table(wb, OptionsSheet, h, e, ["Option set", "Option", "Primary", "Total", "Delta vs primary", "Elements"]);
        r = HeaderRow + 1;
        foreach (var set in e.OptionSets ?? [])
        foreach (var opt in set.Options)
        {
            o.Cell(r, 1).Value = set.Name;
            o.Cell(r, 2).Value = opt.Name;
            o.Cell(r, 3).Value = opt.IsPrimary ? "Yes" : "";
            o.Cell(r, 4).Value = opt.Total;
            o.Cell(r, 5).Value = opt.DeltaVsPrimary;
            o.Cell(r, 6).Value = opt.ElementCount;
            r++;
        }
        Formats(o, (4, money), (5, money));
        Widths(o, 24, 24, 9, 16, 16, 10);

        var c = Table(wb, CarbonSheet, h, e, ["Division", "Name", "kgCO2e (A1-A3)"]);
        r = HeaderRow + 1;
        foreach (var div in e.Divisions.Where(x => x.CarbonKgCo2e is not null))
        {
            c.Cell(r, 1).Value = div.Code;
            c.Cell(r, 2).Value = div.Name;
            c.Cell(r, 3).Value = div.CarbonKgCo2e!.Value;
            r++;
        }
        if (e.Carbon is { } carbon)
        {
            c.Cell(r, 2).Value = "Total";
            c.Cell(r, 3).Value = carbon.TotalKgCo2e;
            c.Row(r).Style.Font.Bold = true;
            r++;
            c.Cell(r, 2).Value = "kgCO2e per SF";
            if (carbon.KgCo2ePerSf is { } kps) c.Cell(r, 3).Value = kps;
        }
        Formats(c, (3, "#,##0.00"));
        Widths(c, 9, 30, 18);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void Banner(IXLWorksheet ws, ReportHeader h, EstimateDto e)
    {
        ws.Cell(1, 1).Value = $"{h.ProjectName} · {h.Title} · {StageName(h.Stage)} · rev {h.Revision}";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 13;
        if (e.IsSampleData)
        {
            ws.Cell(2, 1).Value = SampleNotice;
            ws.Cell(2, 1).Style.Font.Bold = true;
            ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#B42318");
        }
        else ws.Cell(2, 1).Value = $"{h.LibraryName} · {h.Date.UtcDateTime:yyyy-MM-dd}";
    }

    private static IXLWorksheet Table(XLWorkbook wb, string name, ReportHeader h, EstimateDto e, string[] headers)
    {
        var ws = wb.AddWorksheet(name);
        Banner(ws, h, e);
        for (var i = 0; i < headers.Length; i++) ws.Cell(HeaderRow, i + 1).Value = headers[i];
        ws.Row(HeaderRow).Style.Font.Bold = true;
        ws.Range(HeaderRow, 1, HeaderRow, headers.Length).Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        ws.SheetView.FreezeRows(HeaderRow);
        return ws;
    }

    private static void Formats(IXLWorksheet ws, params (int Col, string Format)[] formats)
    {
        foreach (var (col, format) in formats) ws.Column(col).Style.NumberFormat.Format = format;
    }

    private static void Widths(IXLWorksheet ws, params double[] widths)
    {
        for (var i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
    }

    // --- PDF --------------------------------------------------------------------------------------------------

    private const string Ink = "#1B1F24", Muted = "#5C6370", Faint = "#8A919C", Rule = "#D9DCE1", Over = "#B42318";

    public static byte[] Pdf(ReportHeader h, EstimateDto e)
    {
        var gfa = e.GrossFloorAreaSf;
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(40);
            page.DefaultTextStyle(t => t.FontSize(8.5f).FontColor(Ink));

            if (e.IsSampleData)
                page.Background().AlignCenter().AlignMiddle().Text("SAMPLE").FontSize(150).Bold().FontColor("#F3E4E2");

            page.Header().PaddingBottom(10).Column(col =>
            {
                col.Item().Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().Text("COSTLIVE ESTIMATE").FontSize(7.5f).LetterSpacing(0.08f).FontColor(Muted).SemiBold();
                        c.Item().Text(h.ProjectName).FontSize(18).SemiBold();
                        c.Item().Text($"{h.Title} · {StageName(h.Stage)}").FontSize(9.5f).FontColor(Muted);
                    });
                    row.AutoItem().AlignRight().Column(c =>
                    {
                        c.Item().AlignRight().Text(Money(e.TotalCost)).FontSize(18).SemiBold();
                        if (e.Range is { } range)
                            c.Item().AlignRight().Text($"likely {Money(range.Low)} to {Money(range.High)}").FontColor(Muted);
                    });
                });
                if (e.IsSampleData)
                    col.Item().PaddingTop(6).Text(SampleNotice).FontSize(8).SemiBold().FontColor(Over);
            });

            page.Content().Column(col =>
            {
                col.Spacing(14);
                col.Item().Element(c => TitleBlock(c, h, e));
                col.Item().Element(c => Summary(c, e));
                col.Item().Element(c => Divisions(c, e, gfa));
                col.Item().Element(c => Lines(c, e));
                if (e.Unpriced.Count > 0) col.Item().Element(c => Unpriced(c, e));
                if (e.OptionSets is { Count: > 0 } sets) col.Item().Element(c => Options(c, sets));
                if (e.Carbon is { } carbon) col.Item().Element(c => Carbon(c, e, carbon));
            });

            page.Footer().PaddingTop(6).BorderTop(0.5f).BorderColor(Rule).Row(row =>
            {
                row.RelativeItem().Text($"{h.LibraryName} · generated {h.Date.UtcDateTime:yyyy-MM-dd HH:mm} UTC · totals match the CostLive dashboard to the cent")
                    .FontSize(7).FontColor(Faint);
                row.AutoItem().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(7).FontColor(Faint));
                    t.CurrentPageNumber();
                    t.Span(" / ");
                    t.TotalPages();
                });
            });
        })).GeneratePdf();
    }

    private static void Heading(IContainer c, string text) =>
        c.PaddingBottom(4).Text(text.ToUpperInvariant()).FontSize(7.5f).LetterSpacing(0.08f).SemiBold().FontColor(Muted);

    private static void TitleBlock(IContainer c, ReportHeader h, EstimateDto e)
    {
        (string Label, string Value)[] cells =
        [
            ("Project", h.ProjectName), ("Stage", StageName(h.Stage)), ("Revision", h.Revision.ToString(Inv)),
            ("Date", h.Date.UtcDateTime.ToString("yyyy-MM-dd", Inv)),
            ("Library", h.LibraryName ?? "-"), ("Cost index", h.CostIndexDate?.ToString("yyyy-MM-dd", Inv) ?? "-"),
            ("Location", $"{h.LocationName} x{h.LocationFactor.ToString("0.00##", Inv)}"), ("Data", e.IsSampleData ? "SAMPLE rates" : "Project rates"),
        ];
        c.Border(0.75f).BorderColor(Ink).Table(t =>
        {
            t.ColumnsDefinition(cd => { for (var i = 0; i < 4; i++) cd.RelativeColumn(); });
            foreach (var (label, value) in cells)
                t.Cell().Border(0.25f).BorderColor(Rule).Padding(5).Column(col =>
                {
                    col.Item().Text(label.ToUpperInvariant()).FontSize(6.5f).LetterSpacing(0.06f).FontColor(Muted);
                    col.Item().Text(value).FontSize(8.5f).FontColor(label == "Data" && e.IsSampleData ? Over : Ink);
                });
        });
    }

    private static void Summary(IContainer c, EstimateDto e)
    {
        var items = new List<(string, string)>
        {
            ("Total", Money(e.TotalCost)),
            ("Cost per SF", e.CostPerSf is { } cps ? Money(cps) : "-"),
            ("Gross floor area", Num(e.GrossFloorAreaSf) + " SF"),
            ("Budget", Money(e.Budget)),
            ("Variance", e.Variance is { } v ? Signed(v) : "-"),
            ("Priced coverage", (e.PricedCoverage * 100).ToString("0.0", Inv) + "%"),
        };
        if (e.Range is { } r) items.Insert(1, ("Likely range", $"{Money(r.Low)} to {Money(r.High)}"));
        c.Column(col =>
        {
            col.Item().Element(x => Heading(x, "Summary"));
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(cd => { cd.RelativeColumn(); cd.RelativeColumn(); cd.RelativeColumn(); cd.RelativeColumn(); });
                foreach (var (label, value) in items)
                    t.Cell().PaddingVertical(3).PaddingRight(8).Column(x =>
                    {
                        x.Item().Text(label).FontSize(7.5f).FontColor(Muted);
                        x.Item().Text(value).FontSize(10).SemiBold();
                    });
            });
        });
    }

    private static void Divisions(IContainer c, EstimateDto e, double gfa) => c.Column(col =>
    {
        col.Item().Element(x => Heading(x, "Cost by division"));
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.ConstantColumn(36); cd.RelativeColumn(); cd.ConstantColumn(90); cd.ConstantColumn(60); cd.ConstantColumn(50); });
            t.Header(hd =>
            {
                foreach (var (text, right) in new[] { ("Code", false), ("Division", false), ("Total", true), ("$/SF", true), ("Share", true) })
                    HeaderCell(text == "Unit" ? hd.Cell().PaddingLeft(8) : hd.Cell(), text, right);
            });
            foreach (var d in e.Divisions)
            {
                BodyCell(t.Cell(), d.Code, muted: true);
                BodyCell(t.Cell(), d.Name);
                BodyCell(t.Cell(), Money(d.Total), right: true);
                BodyCell(t.Cell(), PerSf(d.Total, gfa) is { } p ? Money(p) : "-", right: true);
                BodyCell(t.Cell(), e.DirectCost != 0 ? (d.Total / e.DirectCost * 100m).ToString("0.0", Inv) + "%" : "-", right: true, muted: true);
            }
            TotalRow(t, "Direct cost", Money(e.DirectCost), PerSf(e.DirectCost, gfa));
            foreach (var m in e.Markups)
            {
                BodyCell(t.Cell(), "");
                BodyCell(t.Cell(), $"{m.Name} ({Pct(m.Percent)})", muted: true);
                BodyCell(t.Cell(), Money(m.Amount), right: true);
                BodyCell(t.Cell(), "");
                BodyCell(t.Cell(), "");
            }
            TotalRow(t, "Total", Money(e.TotalCost), e.CostPerSf);
        });
    });

    private static void TotalRow(TableDescriptor t, string label, string total, decimal? perSf)
    {
        t.Cell().BorderTop(0.75f).BorderColor(Ink).PaddingVertical(4).Text("");
        t.Cell().BorderTop(0.75f).BorderColor(Ink).PaddingVertical(4).Text(label).SemiBold();
        t.Cell().BorderTop(0.75f).BorderColor(Ink).PaddingVertical(4).AlignRight().Text(total).SemiBold();
        t.Cell().BorderTop(0.75f).BorderColor(Ink).PaddingVertical(4).AlignRight().Text(perSf is { } p ? Money(p) : "").SemiBold();
        t.Cell().BorderTop(0.75f).BorderColor(Ink).PaddingVertical(4).Text("");
    }

    private static void Lines(IContainer c, EstimateDto e) => c.Column(col =>
    {
        col.Item().Element(x => Heading(x, "Lines"));
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(cd =>
            {
                cd.ConstantColumn(58); cd.RelativeColumn(); cd.ConstantColumn(64); cd.ConstantColumn(34); cd.ConstantColumn(56); cd.ConstantColumn(78);
            });
            t.Header(hd =>
            {
                foreach (var (text, right) in new[] { ("Code", false), ("Description", false), ("Quantity", true), ("Unit", false), ("Unit rate", true), ("Total", true) })
                    HeaderCell(text == "Unit" ? hd.Cell().PaddingLeft(8) : hd.Cell(), text, right);
            });
            foreach (var d in e.Divisions)
            {
                t.Cell().ColumnSpan(5).PaddingTop(6).PaddingBottom(2).Text($"{d.Code}  {d.Name}").SemiBold();
                t.Cell().PaddingTop(6).PaddingBottom(2).AlignRight().Text(Money(d.Total)).SemiBold();
                foreach (var l in d.Lines)
                {
                    BodyCell(t.Cell(), l.CostItemCode, muted: true);
                    BodyCell(t.Cell(), l.Description + (l.Source is { } s && s != LineSources.Type ? $"  ({s.ToLowerInvariant()})" : ""));
                    BodyCell(t.Cell(), Num(l.Quantity), right: true);
                    BodyCell(t.Cell().PaddingLeft(8), l.Unit, muted: true);
                    BodyCell(t.Cell(), Money(l.UnitRate), right: true);
                    BodyCell(t.Cell(), Money(l.Total), right: true);
                }
            }
        });
    });

    private static void Unpriced(IContainer c, EstimateDto e) => c.Column(col =>
    {
        col.Item().Element(x => Heading(x, $"Unpriced types ({e.Unpriced.Sum(u => u.Count)} elements, not in the total)"));
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.ConstantColumn(110); cd.RelativeColumn(); cd.RelativeColumn(); cd.ConstantColumn(40); });
            t.Header(hd =>
            {
                foreach (var (text, right) in new[] { ("Category", false), ("Family", false), ("Type", false), ("Count", true) })
                    HeaderCell(hd.Cell(), text, right);
            });
            foreach (var u in e.Unpriced)
            {
                BodyCell(t.Cell(), u.Category, muted: true);
                BodyCell(t.Cell(), u.FamilyName);
                BodyCell(t.Cell(), u.TypeName);
                BodyCell(t.Cell(), u.Count.ToString(Inv), right: true);
            }
        });
    });

    private static void Options(IContainer c, IReadOnlyList<OptionSetDto> sets) => c.Column(col =>
    {
        col.Item().Element(x => Heading(x, "Design options"));
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.RelativeColumn(); cd.RelativeColumn(); cd.ConstantColumn(90); cd.ConstantColumn(90); });
            t.Header(hd =>
            {
                foreach (var (text, right) in new[] { ("Option set", false), ("Option", false), ("Total", true), ("vs primary", true) })
                    HeaderCell(hd.Cell(), text, right);
            });
            foreach (var set in sets)
            foreach (var o in set.Options)
            {
                BodyCell(t.Cell(), set.Name, muted: true);
                BodyCell(t.Cell(), o.Name + (o.IsPrimary ? " (primary)" : ""));
                BodyCell(t.Cell(), Money(o.Total), right: true);
                BodyCell(t.Cell(), o.IsPrimary ? "-" : Signed(o.DeltaVsPrimary), right: true);
            }
        });
    });

    private static void Carbon(IContainer c, EstimateDto e, CarbonDto carbon) => c.Column(col =>
    {
        col.Item().Element(x => Heading(x, "Embodied carbon (A1-A3)" + (carbon.IsSampleData ? ", SAMPLE factors" : "")));
        col.Item().Text($"{Num(carbon.TotalKgCo2e)} kgCO2e" + (carbon.KgCo2ePerSf is { } kps ? $" · {Num(kps)} kgCO2e/SF" : "")).FontSize(10).SemiBold();
        col.Item().PaddingTop(4).Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.ConstantColumn(36); cd.RelativeColumn(); cd.ConstantColumn(100); });
            foreach (var d in e.Divisions.Where(d => d.CarbonKgCo2e is not null))
            {
                BodyCell(t.Cell(), d.Code, muted: true);
                BodyCell(t.Cell(), d.Name);
                BodyCell(t.Cell(), Num(d.CarbonKgCo2e!.Value), right: true);
            }
        });
    });

    private static void HeaderCell(IContainer c, string text, bool right)
    {
        var cell = c.BorderBottom(0.75f).BorderColor(Ink).PaddingVertical(3);
        (right ? cell.AlignRight() : cell).Text(text.ToUpperInvariant()).FontSize(6.5f).LetterSpacing(0.06f).SemiBold().FontColor(Muted);
    }

    private static void BodyCell(IContainer c, string text, bool right = false, bool muted = false)
    {
        var cell = c.BorderBottom(0.25f).BorderColor(Rule).PaddingVertical(2.5f).PaddingRight(right ? 0 : 4);
        var span = (right ? cell.AlignRight() : cell).Text(text);
        if (muted) span.FontColor(Muted);
    }
}
