using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using TurboSuite.Schedule.Models;
using TurboSuite.Schedule.Services;
using Xunit;

namespace TurboSuite.Tests.Schedule
{
    /// <summary>
    /// Pins the read-only Excel export: one row per Type Mark on a sheet per Kind, typed cell values (real
    /// numbers, Yes/No, verbatim lengths), explicit ⟨varies⟩ / blank n/a, and a full overwrite on re-export.
    /// </summary>
    public class ScheduleWorkbookExportTests : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), "ts_sched_" + Guid.NewGuid().ToString("N") + ".xlsx");
        public void Dispose() { try { if (File.Exists(_path)) File.Delete(_path); } catch { } }

        // ── builders ──

        private static FieldDef Def(string label, PageKind kind) =>
            FieldDef.Roster.First(d => d.Label == label && d.AppliesTo(kind));

        private static SpecField Field(string label, PageKind kind, SpecValueKind vk, string? original,
            bool varies = false, bool na = false, bool readOnly = false)
        {
            var f = new SpecField(Def(label, kind)) { ValueKind = vk, IsNa = na, IsReadOnly = readOnly };
            if (na) return f;
            if (varies) { f.IsVaries = true; return f; }
            f.SetInitialValue(original);
            return f;
        }

        private static FixtureTypeSpec Page(string tm, PageKind kind, params SpecField[] fields) =>
            new FixtureTypeSpec(tm, kind, fields);

        private void Export(params FixtureTypeSpec[] pages) => ScheduleWorkbookExport.Write(_path, pages);

        // Header label (row 2) → column, Type Mark (col 1) → row.
        private static IXLCell Cell(IXLWorksheet ws, string typeMark, string header)
        {
            int lastCol = ws.LastColumnUsed()!.ColumnNumber();
            int col = Enumerable.Range(1, lastCol).Single(c => ws.Cell(2, c).GetString().Trim() == header);
            int lastRow = ws.LastRowUsed()!.RowNumber();
            int row = Enumerable.Range(4, lastRow - 3).Single(r => ws.Cell(r, 1).GetString() == typeMark);
            return ws.Cell(row, col);
        }

        private static List<string> TypeMarks(IXLWorksheet ws)
        {
            int lastRow = ws.LastRowUsed()?.RowNumber() ?? 3;
            return Enumerable.Range(4, Math.Max(0, lastRow - 3)).Select(r => ws.Cell(r, 1).GetString()).ToList();
        }

        // ── values ──

        [Fact]
        public void Values_AreTyped()
        {
            Export(Page("F1", PageKind.Fixture,
                Field("Model", PageKind.Fixture, SpecValueKind.Text, "2x4 LED"),
                Field("Power", PageKind.Fixture, SpecValueKind.Numeric, "32.00 W"),
                Field("Lumens", PageKind.Fixture, SpecValueKind.Numeric, "1,000 lm"),
                Field("Remote Power Supply", PageKind.Fixture, SpecValueKind.Boolean, "1")));

            using var wb = new XLWorkbook(_path);
            var ws = wb.Worksheet("Fixtures");
            Assert.Equal("2x4 LED", Cell(ws, "F1", "Model").GetString());
            Assert.Equal(XLDataType.Number, Cell(ws, "F1", "Power").DataType);
            Assert.Equal(32.0, Cell(ws, "F1", "Power").GetDouble());
            Assert.Equal(1000.0, Cell(ws, "F1", "Lumens").GetDouble());
            Assert.Equal("Yes", Cell(ws, "F1", "RPS").GetString());
        }

        [Fact]
        public void Length_StaysVerbatimText()
        {
            Export(Page("F1", PageKind.Fixture,
                Field("Ceiling Thickness", PageKind.Fixture, SpecValueKind.Numeric, "0' - 3\"")));

            using var wb = new XLWorkbook(_path);
            var cell = Cell(wb.Worksheet("Fixtures"), "F1", "Ceiling Thickness");
            Assert.Equal(XLDataType.Text, cell.DataType);
            Assert.Equal("0' - 3\"", cell.GetString());
        }

        [Fact]
        public void Varies_IsExplicit_Na_IsBlank_ReadOnly_ShowsValue()
        {
            Export(Page("F1", PageKind.Fixture,
                Field("Model", PageKind.Fixture, SpecValueKind.Text, "", varies: true),
                Field("Power", PageKind.Fixture, SpecValueKind.Numeric, "", na: true),
                Field("Mounting", PageKind.Fixture, SpecValueKind.Text, "Recessed", readOnly: true)));

            using var wb = new XLWorkbook(_path);
            var ws = wb.Worksheet("Fixtures");
            Assert.Equal(ScheduleWorkbookExport.VariesText, Cell(ws, "F1", "Model").GetString());
            Assert.True(Cell(ws, "F1", "Power").IsEmpty());
            Assert.Equal("Recessed", Cell(ws, "F1", "Mounting").GetString());
        }

        // ── structure ──

        [Fact]
        public void DriverAndFixture_LandOnSeparateSheets_InPageOrder()
        {
            Export(
                Page("F2", PageKind.Fixture, Field("Model", PageKind.Fixture, SpecValueKind.Text, "b")),
                Page("D1", PageKind.Driver, Field("Model", PageKind.Driver, SpecValueKind.Text, "PS-60")),
                Page("F10", PageKind.Fixture, Field("Model", PageKind.Fixture, SpecValueKind.Text, "c")));

            using var wb = new XLWorkbook(_path);
            Assert.Equal(new[] { "F2", "F10" }, TypeMarks(wb.Worksheet("Fixtures")));
            Assert.Equal(new[] { "D1" }, TypeMarks(wb.Worksheet("Drivers")));
        }

        [Fact]
        public void ReExport_ReplacesTheFile()
        {
            Export(
                Page("F1", PageKind.Fixture, Field("Model", PageKind.Fixture, SpecValueKind.Text, "old")),
                Page("F2", PageKind.Fixture, Field("Model", PageKind.Fixture, SpecValueKind.Text, "gone")));
            Export(Page("F1", PageKind.Fixture, Field("Model", PageKind.Fixture, SpecValueKind.Text, "new")));

            using var wb = new XLWorkbook(_path);
            var ws = wb.Worksheet("Fixtures");
            Assert.Equal(new[] { "F1" }, TypeMarks(ws));
            Assert.Equal("new", Cell(ws, "F1", "Model").GetString());
        }

        [Fact]
        public void Workbook_IsUnprotected_WithNoValidationOrHiddenSheets()
        {
            Export(Page("F1", PageKind.Fixture,
                Field("Dimming Protocol", PageKind.Fixture, SpecValueKind.Text, "010V")));

            using var wb = new XLWorkbook(_path);
            Assert.Equal(new[] { "Fixtures", "Drivers" }, wb.Worksheets.Select(w => w.Name));
            foreach (var ws in wb.Worksheets)
            {
                Assert.False(ws.IsProtected);
                Assert.Empty(ws.DataValidations);
                Assert.Empty(ws.ConditionalFormats);
            }
        }

        [Fact]
        public void ColumnWidths_AndRpsAlias()
        {
            Export(Page("F1", PageKind.Fixture,
                Field("Remote Power Supply", PageKind.Fixture, SpecValueKind.Boolean, "0")));

            using var wb = new XLWorkbook(_path);
            var ws = wb.Worksheet("Fixtures");
            double W(string header)
            {
                int last = ws.LastColumnUsed()!.ColumnNumber();
                for (int c = 1; c <= last; c++)
                    if (ws.Cell(2, c).GetString().Trim() == header) return ws.Column(c).Width;
                return -1;
            }
            Assert.Equal(18, W("Catalog #1"));
            Assert.Equal(10, W("Qty 1"));
            Assert.Equal(16, W("Power"));      // Electrical
            Assert.Equal(16, W("Mounting"));   // Mechanical
            Assert.Equal(8, W("RPS"));         // Remote Power Supply, narrowed
            Assert.Equal(-1, W("Remote Power Supply"));
            Assert.Equal("No", Cell(ws, "F1", "RPS").GetString());
        }

        [Fact]
        public void Summary_CountsByKind()
        {
            var pages = new[]
            {
                Page("F1", PageKind.Fixture), Page("F2", PageKind.Fixture), Page("D1", PageKind.Driver),
            };
            Assert.Equal("Exported 2 fixture type(s) and 1 driver type(s) to x.xlsx.",
                ScheduleWorkbookExport.Summary(pages, "x.xlsx"));
        }
    }
}
