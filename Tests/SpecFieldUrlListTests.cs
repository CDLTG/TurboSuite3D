using System.Linq;
using TurboSuite.Schedule.Models;
using TurboSuite.Shared.Helpers;
using Xunit;

namespace TurboSuite.Tests.Schedule
{
    /// <summary>
    /// The TurboSchedule Data Sheet URL list editor (<see cref="SpecField.ListText"/>): one URL per line in the
    /// window, stored as <c>a | b</c>. Pins that typing a new line doesn't snap back (the buffer is kept), that
    /// an untouched value is never rewritten, and that load / paste / Discard re-derive the lines.
    /// </summary>
    public class SpecFieldUrlListTests
    {
        private static SpecField DataSheetUrl(string stored)
        {
            var def = FieldDef.Roster.First(d => d.Label == "Data Sheet URL" && d.AppliesTo(PageKind.Fixture));
            var f = new SpecField(def) { ValueKind = SpecValueKind.Text };
            f.SetInitialValue(stored);
            return f;
        }

        [Fact]
        public void DataSheetUrl_UsesTheListEditor_AndKeepsTheOpenGlyph()
        {
            var f = DataSheetUrl("https://a.com/1.pdf");
            Assert.True(f.ShowListEditor);
            Assert.False(f.ShowTextEditor);
            Assert.True(f.ShowUrlButton);
        }

        [Fact]
        public void OtherUrlField_StaysSingleLine()
        {
            var def = FieldDef.Roster.First(d => d.Label == "URL" && d.AppliesTo(PageKind.Fixture));
            var f = new SpecField(def) { ValueKind = SpecValueKind.Text };
            Assert.False(f.ShowListEditor);
            Assert.True(f.ShowTextEditor);
        }

        [Fact]
        public void StoredList_ShowsOnePerLine_NotDirty()
        {
            var f = DataSheetUrl("https://a.com/1.pdf|https://b.com/2.pdf");
            Assert.Equal(SheetListText.ToLines("https://a.com/1.pdf | https://b.com/2.pdf"), f.ListText);
            Assert.False(f.IsDirty);
            Assert.Equal("https://a.com/1.pdf|https://b.com/2.pdf", f.Value); // never rewritten unless edited
        }

        [Fact]
        public void TypingANewLine_KeepsTheBuffer_ValueUnchanged()
        {
            var f = DataSheetUrl("https://a.com/1.pdf");
            f.ListText = "https://a.com/1.pdf\r\n";

            Assert.Equal("https://a.com/1.pdf\r\n", f.ListText); // the blank line survives for the caret
            Assert.Equal("https://a.com/1.pdf", f.Value);
            Assert.False(f.IsDirty);
        }

        [Fact]
        public void AddingAUrl_StoresJoined_AndDirties()
        {
            var f = DataSheetUrl("https://a.com/1.pdf");
            f.ListText = "https://a.com/1.pdf\r\nhttps://b.com/2.pdf";

            Assert.Equal("https://a.com/1.pdf | https://b.com/2.pdf", f.Value);
            Assert.True(f.IsDirty);
        }

        [Fact]
        public void Discard_RederivesTheLines()
        {
            var f = DataSheetUrl("https://a.com/1.pdf");
            f.ListText = "https://a.com/1.pdf\r\nhttps://b.com/2.pdf\r\n";
            f.ResetToOriginal();

            Assert.Equal("https://a.com/1.pdf", f.ListText);
            Assert.False(f.IsDirty);
        }

        [Fact]
        public void Paste_RederivesTheLines()
        {
            var f = DataSheetUrl("");
            f.ApplyPaste("https://a.com/1.pdf | https://b.com/2.pdf");

            Assert.Equal(SheetListText.ToLines("https://a.com/1.pdf | https://b.com/2.pdf"), f.ListText);
            Assert.True(f.IsDirty);
        }
    }
}
