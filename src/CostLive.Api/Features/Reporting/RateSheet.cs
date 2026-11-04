using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using CostLive.Api.Data;
using CostLive.Engine;

namespace CostLive.Api.Features;

/// <summary>A rate as read from a sheet, before diffing (spec 04 §7.2).</summary>
public sealed record ParsedRate(int Row, string? Code, string? Uniformat, string? Description, string? Unit,
    decimal? Rate, decimal? WasteFactor, decimal? CarbonFactor, string? Notes, List<RateImportIssue> Issues)
{
    public bool IsValid => Issues.All(i => i.Severity != IssueSeverity.Error);
}

/// <summary>Reads and writes the rate sheet format with ClosedXML. Header names are matched loosely (case, spaces, punctuation).</summary>
public static partial class RateSheet
{
    public const long MaxBytes = 5 * 1024 * 1024;
    public const int MaxRows = 5000;
    public const string SheetName = "Rates";

    public const string Code = "code", Uniformat = "uniformat", Description = "description", Unit = "unit",
        Rate = "rate", Waste = "waste", Carbon = "carbon", Notes = "notes";

    private static readonly string[] Required = [Code, Description, Unit, Rate];

    /// <summary>Normalized header text → column. Normalized = lower case letters and digits only.</summary>
    private static readonly Dictionary<string, string> Headers = new()
    {
        ["code"] = Code, ["itemcode"] = Code, ["costcode"] = Code, ["costitem"] = Code, ["costitemcode"] = Code, ["id"] = Code,
        ["uniformat"] = Uniformat, ["uniformatcode"] = Uniformat, ["uniformatii"] = Uniformat, ["uniformatiicode"] = Uniformat, ["element"] = Uniformat,
        ["description"] = Description, ["desc"] = Description, ["item"] = Description, ["name"] = Description, ["itemdescription"] = Description,
        ["unit"] = Unit, ["units"] = Unit, ["uom"] = Unit, ["unitofmeasure"] = Unit,
        ["rate"] = Rate, ["unitrate"] = Rate, ["unitcost"] = Rate, ["cost"] = Rate, ["price"] = Rate, ["unitprice"] = Rate, ["rateusd"] = Rate, ["perunit"] = Rate,
        ["waste"] = Waste, ["wastefactor"] = Waste, ["wastepercent"] = Waste, ["wastepct"] = Waste, ["waste%"] = Waste,
        ["carbon"] = Carbon, ["carbonfactor"] = Carbon, ["kgco2e"] = Carbon, ["kgco2eperunit"] = Carbon, ["kgco2eunit"] = Carbon, ["embodiedcarbon"] = Carbon,
        ["notes"] = Notes, ["note"] = Notes, ["comment"] = Notes, ["comments"] = Notes, ["source"] = Notes,
    };

    private static readonly Dictionary<string, string> Units = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SF"] = "SF", ["SQFT"] = "SF", ["FT2"] = "SF", ["SQUAREFEET"] = "SF",
        ["CY"] = "CY", ["CUYD"] = "CY", ["YD3"] = "CY", ["CUBICYARDS"] = "CY",
        ["LF"] = "LF", ["LINFT"] = "LF", ["LNFT"] = "LF", ["LINEARFEET"] = "LF",
        ["EA"] = "EA", ["EACH"] = "EA",
        ["GSF"] = "GSF",
    };

    [GeneratedRegex("[^a-z0-9%]")] private static partial Regex NonHeaderChars();
    [GeneratedRegex("[^A-Za-z0-9]")] private static partial Regex NonUnitChars();
    [GeneratedRegex(@"^[A-Ga-g]\d{4}$")] private static partial Regex Level3();
    [GeneratedRegex(@"^[A-Ga-g]\d{2}$")] private static partial Regex Level2();
    [GeneratedRegex(@"^[A-Ga-g]\d{2}")] private static partial Regex UniformatShape();

    public sealed record Sheet(List<ParsedRate> Rows, List<RateImportIssue> SheetIssues);

    /// <summary>Parses the first worksheet with a recognizable header row (prefers one named <c>Rates</c>).</summary>
    public static Sheet Parse(Stream xlsx)
    {
        using var wb = new XLWorkbook(xlsx);
        var sheets = wb.Worksheets.OrderBy(w => string.Equals(w.Name, SheetName, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
        foreach (var ws in sheets)
        {
            var header = FindHeader(ws);
            if (header is null) continue;
            return ParseRows(ws, header.Value.Row, header.Value.Columns);
        }
        return new Sheet([], [new RateImportIssue(0, "", IssueSeverity.Error,
            $"No header row found. The sheet needs columns {string.Join(", ", Required)} (uniformat, waste, carbon and notes are optional).")]);
    }

    private static (int Row, Dictionary<string, int> Columns)? FindHeader(IXLWorksheet ws)
    {
        var lastCol = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
        for (var r = 1; r <= Math.Min(10, ws.LastRowUsed()?.RowNumber() ?? 0); r++)
        {
            var columns = new Dictionary<string, int>();
            for (var c = 1; c <= lastCol; c++)
            {
                var text = NonHeaderChars().Replace(ws.Cell(r, c).GetFormattedString().Trim().ToLowerInvariant(), "");
                if (text.Length == 0) continue;
                // "rate ($)" → "rate", "waste (%)" → "waste%".
                var key = Headers.ContainsKey(text) ? text : text.TrimEnd('%');
                if (Headers.TryGetValue(key, out var column) && !columns.ContainsKey(column)) columns[column] = c;
            }
            if (columns.ContainsKey(Code) && columns.ContainsKey(Rate)) return (r, columns);
        }
        return null;
    }

    private static Sheet ParseRows(IXLWorksheet ws, int headerRow, Dictionary<string, int> cols)
    {
        var sheetIssues = new List<RateImportIssue>();
        foreach (var missing in Required.Where(c => !cols.ContainsKey(c)))
            sheetIssues.Add(new RateImportIssue(headerRow, missing, IssueSeverity.Error, $"Missing column \"{missing}\""));
        if (sheetIssues.Count > 0) return new Sheet([], sheetIssues);

        var rows = new List<ParsedRate>();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var last = ws.LastRowUsed()?.RowNumber() ?? headerRow;
        for (var r = headerRow + 1; r <= last; r++)
        {
            string? Text(string col) => cols.TryGetValue(col, out var c) ? NullIfEmpty(ws.Cell(r, c).GetFormattedString()) : null;
            IXLCell? Cell(string col) => cols.TryGetValue(col, out var c) ? ws.Cell(r, c) : null;

            if (cols.Values.All(c => ws.Cell(r, c).IsEmpty())) continue;
            if (rows.Count == MaxRows)
            {
                sheetIssues.Add(new RateImportIssue(r, "", IssueSeverity.Error, $"More than {MaxRows:N0} rows; split the sheet"));
                break;
            }

            var issues = new List<RateImportIssue>();
            void Error(string col, string msg) => issues.Add(new RateImportIssue(r, col, IssueSeverity.Error, msg));
            void Warn(string col, string msg) => issues.Add(new RateImportIssue(r, col, IssueSeverity.Warning, msg));

            var code = Text(Code);
            if (code is null) Error(Code, "Code is required");
            else if (code.Length > 32) Error(Code, "Code is longer than 32 characters");
            else if (seen.TryGetValue(code, out var first)) Error(Code, $"Duplicate code {code} (first on row {first})");
            else seen[code] = r;

            var description = Text(Description);
            if (description is null) Error(Description, "Description is required");

            string? unit = null;
            var unitText = Text(Unit);
            if (unitText is null) Error(Unit, "Unit is required");
            else if (!Units.TryGetValue(NonUnitChars().Replace(unitText, ""), out unit))
                Error(Unit, $"Unknown unit \"{unitText}\" (use SF, CY, LF, EA or GSF)");

            var uniformat = Text(Uniformat)?.ToUpperInvariant();
            if (uniformat is null && code is not null)
            {
                var prefix = code.Split('.')[0];
                uniformat = Level3().IsMatch(prefix) ? prefix.ToUpperInvariant()
                    : Level2().IsMatch(prefix) ? prefix.ToUpperInvariant() + "00" : null;
                if (uniformat is null) Error(Uniformat, "UniFormat is required (it can't be read from the code)");
                else Warn(Uniformat, $"UniFormat {uniformat} taken from the code");
            }
            else if (uniformat is not null && !UniformatShape().IsMatch(uniformat))
                Error(Uniformat, $"\"{uniformat}\" is not a UniFormat code (e.g. B2010)");
            if (uniformat is not null && UniformatShape().IsMatch(uniformat))
            {
                var division = UniformatDivisions.CodeFor(uniformat);
                if (UniformatDivisions.NameFor(division) == division) Warn(Uniformat, $"Division {division} is not a UniFormat II division");
            }

            var rate = ReadDecimal(Cell(Rate), allowPercent: false, out var rateError);
            if (rateError is not null) Error(Rate, rateError);
            else if (rate is null) Error(Rate, "Rate is required");
            else if (rate < 0) Error(Rate, "Rate cannot be negative");
            else
            {
                if (rate == 0) Warn(Rate, "Rate is 0");
                if (decimal.Round(rate.Value, 4) != rate) { rate = decimal.Round(rate.Value, 4, MidpointRounding.AwayFromZero); Warn(Rate, "Rate rounded to 4 decimals"); }
                if (rate > 99_999_999m) Error(Rate, "Rate is too large");
            }

            var waste = ReadDecimal(Cell(Waste), allowPercent: true, out var wasteError);
            if (wasteError is not null) Error(Waste, wasteError);
            else if (waste is < 0 or >= 1) Error(Waste, "Waste must be a fraction from 0 to below 1 (0.05 or 5%)");
            else if (waste is { } w && decimal.Round(w, 4) != w) { waste = decimal.Round(w, 4, MidpointRounding.AwayFromZero); Warn(Waste, "Waste rounded to 4 decimals"); }

            var carbon = ReadDecimal(Cell(Carbon), allowPercent: false, out var carbonError);
            if (carbonError is not null) Error(Carbon, carbonError);
            else if (carbon < 0) Error(Carbon, "Carbon factor cannot be negative");
            else if (carbon is { } cf && decimal.Round(cf, 4) != cf) { carbon = decimal.Round(cf, 4, MidpointRounding.AwayFromZero); Warn(Carbon, "Carbon factor rounded to 4 decimals"); }

            rows.Add(new ParsedRate(r, code, uniformat, description, unit, rate, waste ?? (rate is null ? null : 0m), carbon, Text(Notes), issues));
        }
        if (rows.Count == 0 && sheetIssues.Count == 0)
            sheetIssues.Add(new RateImportIssue(headerRow, "", IssueSeverity.Error, "The sheet has a header but no rates"));
        return new Sheet(rows, sheetIssues);
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Numbers stay exact through <c>(decimal)double</c> (15 significant digits); text accepts $, commas and, for waste, %.</summary>
    private static decimal? ReadDecimal(IXLCell? cell, bool allowPercent, out string? error)
    {
        error = null;
        if (cell is null || cell.IsEmpty()) return null;
        var value = cell.Value;
        if (value.IsNumber) return (decimal)value.GetNumber();
        if (value.IsError) { error = "The cell has a formula error"; return null; }
        var text = cell.GetFormattedString().Trim().Replace("$", "").Replace(",", "").Replace(" ", "");
        if (text.Length == 0) return null;
        var percent = text.EndsWith('%');
        if (percent) text = text[..^1];
        if (percent && !allowPercent) { error = $"\"{cell.GetFormattedString()}\" is a percent, not a number"; return null; }
        if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var d))
        {
            error = $"\"{cell.GetFormattedString()}\" is not a number";
            return null;
        }
        return percent ? d / 100m : d;
    }

    /// <summary>The import template: the library version's items in the sheet format, ready to edit and upload.</summary>
    public static byte[] Template(string libraryLabel, bool isSample, IReadOnlyList<CostItemEntity> items)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(SheetName);
        ws.Cell(1, 1).Value = $"CostLive rate sheet · {libraryLabel}";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(2, 1).Value = isSample
            ? "SAMPLE DATA: illustrative rates, not for pricing real work. Replace the rates with your own and keep the header row."
            : "Edit rates and add rows; keep the header row. Rates are $ per unit at the national base (before the location factor).";
        if (isSample) ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#B42318");

        string[] headers = ["Code", "UniFormat", "Description", "Unit", "Rate", "Waste", "Carbon (kgCO2e/unit)", "Notes"];
        for (var c = 0; c < headers.Length; c++) ws.Cell(4, c + 1).Value = headers[c];
        ws.Row(4).Style.Font.Bold = true;
        ws.Row(4).Style.Border.BottomBorder = XLBorderStyleValues.Thin;

        var r = 5;
        foreach (var i in items.OrderBy(i => i.Code, StringComparer.Ordinal))
        {
            ws.Cell(r, 1).Value = i.Code;
            ws.Cell(r, 2).Value = i.Uniformat;
            ws.Cell(r, 3).Value = i.Description;
            ws.Cell(r, 4).Value = i.Unit;
            ws.Cell(r, 5).Value = i.Rate;
            ws.Cell(r, 6).Value = i.WasteFactor;
            if (i.CarbonFactor is { } cf) ws.Cell(r, 7).Value = cf;
            if (i.Notes is not null) ws.Cell(r, 8).Value = i.Notes;
            r++;
        }
        ws.Column(5).Style.NumberFormat.Format = "#,##0.00##";
        ws.Column(6).Style.NumberFormat.Format = "0.0%";
        ws.Column(7).Style.NumberFormat.Format = "#,##0.0###";
        foreach (var (col, width) in new[] { (1, 12.0), (2, 11.0), (3, 46.0), (4, 7.0), (5, 12.0), (6, 9.0), (7, 20.0), (8, 12.0) })
            ws.Column(col).Width = width;
        ws.SheetView.FreezeRows(4);

        var help = wb.AddWorksheet("How to import");
        string[] lines =
        [
            "1. One row per cost item. Code, Description, Unit and Rate are required.",
            "2. Unit is SF, CY, LF, EA or GSF (GSF items are allowances priced on gross floor area).",
            "3. Rate is $ per unit at the national base; the project's location factor is applied when pricing.",
            "4. Waste is a fraction (0.05) or a percent (5%). Carbon is kgCO2e (A1-A3) per unit, optional.",
            "5. UniFormat (e.g. B2010) sets the division; when empty it is taken from a code like B2010.20.",
            "6. Upload in CostLive (Rates > Import). You see every added, changed, removed and invalid row before anything changes.",
            "7. Committing creates a new, immutable library version. Projects keep their pinned version until you upgrade them.",
        ];
        for (var k = 0; k < lines.Length; k++) help.Cell(k + 1, 1).Value = lines[k];
        help.Column(1).Width = 110;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
