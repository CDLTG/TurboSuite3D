#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using ClosedXML.Excel;
using TurboSuite.Schedule.Models;

namespace TurboSuite.Schedule.Services;

/// <summary>
/// One-way, read-only export of the current fixture schedule to <c>.xlsx</c> (model → file), for
/// preservation or use in other programs. Nothing is ever read back: every export builds a <b>fresh</b>
/// workbook from the model and overwrites the target file.
///
/// <para>Two sheets — <c>Fixtures</c> and <c>Drivers</c> (sheet = <see cref="PageKind"/>), one row per Type
/// Mark in the form's page order. Layout is a three-row header (section band / label / units), a frozen
/// Type Mark column, and three collapsible column outline groups (Catalog #, Catalog Qty, Notes).</para>
///
/// <para><b>Cell values.</b> Numeric fields whose display is a clean scalar are written as real numbers
/// (unit in the header row); lengths/compounds stay verbatim text. Yes/No fields read <c>Yes</c>/<c>No</c>.
/// A ⟨varies⟩ field is written as <see cref="VariesText"/> on an amber fill; an n/a field (parameter missing
/// on a type under the mark) is left blank on a grey fill.</para>
/// </summary>
public static class ScheduleWorkbookExport
{
    private const int BandRow = 1, LabelRow = 2, UnitRow = 3, FirstDataRow = 4;
    private const string TypeMarkHeader = "Type Mark";

    /// <summary>What a ⟨varies⟩ cell holds — explicit text, so the state survives outside Excel.</summary>
    public const string VariesText = "(varies)";

    private static readonly (string Sheet, PageKind Kind)[] SheetMap =
    {
        ("Fixtures", PageKind.Fixture),
        ("Drivers", PageKind.Driver),
    };

    // Section band fills (light) + a dark header text band; matches the muted palette Counts uses.
    private static readonly Dictionary<SpecSection, XLColor> BandFill = new()
    {
        [SpecSection.Identity] = XLColor.FromHtml("#DDEBF7"),
        [SpecSection.Electrical] = XLColor.FromHtml("#FCE4D6"),
        [SpecSection.Mechanical] = XLColor.FromHtml("#E2EFDA"),
        [SpecSection.Photometric] = XLColor.FromHtml("#FFF2CC"),
        [SpecSection.Notes] = XLColor.FromHtml("#EDEDED"),
    };
    private static readonly XLColor LabelFill = XLColor.FromHtml("#262626");
    private static readonly XLColor LabelFont = XLColor.White;
    private static readonly XLColor NaFill = XLColor.FromHtml("#D9D9D9");
    private static readonly XLColor VariesFill = XLColor.FromHtml("#FFF2CC");

    // Short header aliases (display only).
    private static readonly Dictionary<string, string> HeaderAlias = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Remote Power Supply"] = "RPS",
    };

    // Units row text, by field Label.
    private static readonly Dictionary<string, string> Units = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Power"] = "W", ["Power/Length"] = "W/ft", ["Voltage"] = "V", ["Sub-Driver Power"] = "W",
        ["Derating Factor"] = "%", ["Amps Per Channel"] = "A", ["Maximum Fixtures"] = "count",
        ["DMX Channels"] = "ch", ["DMX Bundle Size"] = "ct", ["Lumens"] = "lm", ["Efficacy"] = "lm/W",
        ["Beam °"] = "°", ["CBCP"] = "cd", ["CCT"] = "K", ["Ceiling Thickness"] = "in",
    };

    // ── Export ──────────────────────────────────────────────────────────────────────────

    /// <summary>Write <paramref name="pages"/> to a new workbook at <paramref name="path"/>, replacing any
    /// file already there.</summary>
    public static void Write(string path, IReadOnlyList<FixtureTypeSpec> pages)
    {
        using var wb = new XLWorkbook();
        foreach (var (sheetName, kind) in SheetMap)
        {
            var cols = ColumnDefs(kind);
            var ws = BuildSheet(wb, sheetName, cols);

            int row = FirstDataRow;
            foreach (var page in pages.Where(p => p.Kind == kind))
                WriteDataRow(ws, row++, cols, page);
        }
        wb.SaveAs(path);
    }

    /// <summary>One-line status for the form after a successful export.</summary>
    public static string Summary(IReadOnlyList<FixtureTypeSpec> pages, string fileName)
    {
        int fixtures = pages.Count(p => p.Kind == PageKind.Fixture);
        int drivers = pages.Count(p => p.Kind == PageKind.Driver);
        return $"Exported {fixtures} fixture type(s) and {drivers} driver type(s) to {fileName}.";
    }

    // ── Column plan ─────────────────────────────────────────────────────────────────────

    /// <summary>Ordered field columns for a sheet (Type Mark is col 1, not in this list). De-interleaves
    /// the roster's Catalog #/Qty/Note pairs into three contiguous, independently-collapsible blocks.</summary>
    private static List<FieldDef> ColumnDefs(PageKind kind)
    {
        var applic = FieldDef.Roster.Where(d => d.AppliesTo(kind)).ToList();

        // Identity "normal" fields in roster order, but Model pulled to the front as the context column.
        var identity = applic.Where(d => d.Section == SpecSection.Identity && d.Role == FieldRole.Normal)
                             .OrderBy(d => d.Label == "Model" ? 0 : 1).ToList();
        var catNums = applic.Where(d => d.Role == FieldRole.CatalogNumber).OrderBy(d => d.Slot);
        var catQty = applic.Where(d => d.Role == FieldRole.CatalogQty).OrderBy(d => d.Slot);
        var elec = applic.Where(d => d.Section == SpecSection.Electrical);
        var mech = applic.Where(d => d.Section == SpecSection.Mechanical);
        var photo = applic.Where(d => d.Section == SpecSection.Photometric);
        var notes = applic.Where(d => d.Role == FieldRole.Note).OrderBy(d => d.Slot);

        var cols = new List<FieldDef>();
        cols.AddRange(identity);
        cols.AddRange(catNums);
        cols.AddRange(catQty);
        cols.AddRange(elec);
        cols.AddRange(mech);
        cols.AddRange(photo);
        cols.AddRange(notes);
        return cols;
    }

    // ── Rows ────────────────────────────────────────────────────────────────────────────

    // Field columns start at col 2, in ColumnDefs order (col 1 is the Type Mark).
    private static void WriteDataRow(IXLWorksheet ws, int row, List<FieldDef> cols, FixtureTypeSpec page)
    {
        var tmCell = ws.Cell(row, 1);
        tmCell.Value = page.TypeMark;
        tmCell.Style.Font.Bold = true;

        var byLabel = page.AllFields.ToDictionary(f => f.Label, f => f, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < cols.Count; i++)
        {
            if (byLabel.TryGetValue(cols[i].Label, out var f))
                WriteFieldCell(ws.Cell(row, i + 2), f);
        }
    }

    private static void WriteFieldCell(IXLCell cell, SpecField f)
    {
        if (f.IsNa)
        {
            cell.Style.Fill.BackgroundColor = NaFill;
            return;
        }
        if (f.IsVaries)
        {
            cell.Value = VariesText;
            cell.Style.Fill.BackgroundColor = VariesFill;
            return;
        }

        var stored = f.OriginalValue ?? "";
        switch (f.ValueKind)
        {
            case SpecValueKind.Boolean:
                cell.Value = stored.Trim() == "1" ? "Yes" : "No";   // collector reads Yes/No as AsInteger()
                break;
            case SpecValueKind.Numeric:
                if (SpecNumericText.TryNumber(stored, out var number)) cell.Value = number;
                else cell.Value = stored.Trim();
                break;
            default:
                cell.Value = stored;
                break;
        }
    }

    // ── Sheet structure ─────────────────────────────────────────────────────────────────

    private static IXLWorksheet BuildSheet(XLWorkbook wb, string sheetName, List<FieldDef> cols)
    {
        var ws = wb.Worksheets.Add(sheetName);

        ws.Cell(LabelRow, 1).Value = TypeMarkHeader;
        ws.Column(1).Width = 12;

        var colIndex = new Dictionary<FieldDef, int>();
        int c = 2;
        foreach (var d in cols)
        {
            ws.Cell(LabelRow, c).Value = HeaderAlias.TryGetValue(d.Label, out var alias) ? alias : d.Label;
            if (Units.TryGetValue(d.Label, out var u)) ws.Cell(UnitRow, c).Value = u;
            ws.Column(c).Width = ColumnWidth(d);
            colIndex[d] = c;
            c++;
        }
        int lastCol = c - 1;

        StyleHeader(ws, cols, colIndex, lastCol);
        ApplyOutlineGroups(ws, cols, colIndex);

        ws.SheetView.FreezeRows(UnitRow);   // band + label + units frozen
        ws.SheetView.FreezeColumns(1);      // Type Mark frozen
        return ws;
    }

    private static void StyleHeader(IXLWorksheet ws, List<FieldDef> cols, Dictionary<FieldDef, int> colIndex, int lastCol)
    {
        // Section bands (row 1), merged over each section's contiguous column span. The Identity band
        // also covers the Type Mark key column (col 1).
        void Band(SpecSection section, int from, int to)
        {
            var range = ws.Range(BandRow, from, BandRow, to);
            range.Merge();
            range.Value = section.ToString().ToUpperInvariant();
            range.Style.Fill.BackgroundColor = BandFill[section];
            range.Style.Font.Bold = true;
            range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        SpecSection curr = SpecSection.Identity;
        int spanFrom = 1;
        foreach (var d in cols)
        {
            if (d.Section == curr) continue;
            Band(curr, spanFrom, colIndex[d] - 1);
            curr = d.Section;
            spanFrom = colIndex[d];
        }
        Band(curr, spanFrom, lastCol);

        var labels = ws.Range(LabelRow, 1, LabelRow, lastCol);
        labels.Style.Fill.BackgroundColor = LabelFill;
        labels.Style.Font.FontColor = LabelFont;
        labels.Style.Font.Bold = true;
        labels.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        var units = ws.Range(UnitRow, 1, UnitRow, lastCol);
        units.Style.Font.Italic = true;
        units.Style.Font.FontColor = XLColor.FromHtml("#808080");
        units.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
    }

    private static void ApplyOutlineGroups(IXLWorksheet ws, List<FieldDef> cols, Dictionary<FieldDef, int> colIndex)
    {
        ws.Outline.SummaryHLocation = XLOutlineSummaryHLocation.Left;

        // Catalog #: keep #1 visible, collapse #2–#6.
        GroupSlots(ws, cols, colIndex, FieldRole.CatalogNumber, keepFirst: true);
        // Catalog Qty: collapse all.
        GroupSlots(ws, cols, colIndex, FieldRole.CatalogQty, keepFirst: false);
        // Notes: keep Note 1 visible, collapse 2–6.
        GroupSlots(ws, cols, colIndex, FieldRole.Note, keepFirst: true);
    }

    private static void GroupSlots(IXLWorksheet ws, List<FieldDef> cols, Dictionary<FieldDef, int> colIndex,
        FieldRole role, bool keepFirst)
    {
        var slots = cols.Where(d => d.Role == role).OrderBy(d => d.Slot).ToList();
        var group = keepFirst ? slots.Skip(1).ToList() : slots;
        if (group.Count == 0) return;

        int from = group.Min(d => colIndex[d]);
        int to = group.Max(d => colIndex[d]);
        ws.Columns(from, to).Group();
        ws.Columns(from, to).Collapse();
    }

    private static double ColumnWidth(FieldDef d)
    {
        if (d.Label == "Remote Power Supply") return 8;        // RPS — narrow Yes/No
        if (d.Role == FieldRole.CatalogNumber) return 18;      // Catalog #1–#6
        if (d.Role == FieldRole.CatalogQty) return 10;         // Catalog Qty1–6
        return d.Section switch
        {
            SpecSection.Notes => 30,
            SpecSection.Electrical => 16,
            SpecSection.Mechanical => 16,
            SpecSection.Identity => 18,                         // Model + identity text
            _ => 12,                                            // Photometric and anything else
        };
    }
}
