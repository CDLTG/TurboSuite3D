using TurboSuite.Shared.Helpers;
using Xunit;

namespace TurboSuite.Tests
{
    /// <summary>
    /// Oracle for the cut-sheet list grammar (<see cref="SheetListText"/>): the <c>Data Sheet URL</c> value and
    /// TurboDocs' local-PDF overrides hold one or more sources joined with <c>|</c>. Pins that a single value
    /// reads exactly as before, that commas never split (they occur in real paths and URLs), and the
    /// tolerant read / canonical write.
    /// </summary>
    public class SheetListTextTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(" | | ")]
        public void Blank_IsEmpty(string? raw) => Assert.Empty(SheetListText.Split(raw));

        [Fact]
        public void SingleUrl_ReadsUnchanged() =>
            Assert.Equal(new[] { "https://mfr.com/a1.pdf" }, SheetListText.Split("https://mfr.com/a1.pdf"));

        [Fact]
        public void Pipe_Splits_InOrder_SpacesOptional() =>
            Assert.Equal(new[] { "https://a.com/1.pdf", "https://b.com/2.pdf", "https://c.com/3.pdf" },
                SheetListText.Split("https://a.com/1.pdf|https://b.com/2.pdf  |   https://c.com/3.pdf"));

        [Fact]
        public void Commas_NeverSplit() =>
            Assert.Equal(new[] { @"\\server\Cut Sheets\Foo, Bar.pdf", "https://cdn.com/x.pdf?a=1,2" },
                SheetListText.Split(@"\\server\Cut Sheets\Foo, Bar.pdf | https://cdn.com/x.pdf?a=1,2"));

        [Fact]
        public void ExplorerQuotes_Stripped_PerEntry() =>
            Assert.Equal(new[] { @"C:\Specs\a.pdf", @"C:\Specs\b.pdf" },
                SheetListText.Split("\"C:\\Specs\\a.pdf\" | \"C:\\Specs\\b.pdf\""));

        [Fact]
        public void Blanks_And_Repeats_Dropped_FirstWins() =>
            Assert.Equal(new[] { "a.pdf", "b.pdf" }, SheetListText.Split("a.pdf || b.pdf | a.pdf |"));

        [Fact]
        public void Join_WritesCanonicalSeparator() =>
            Assert.Equal("a.pdf | b.pdf", SheetListText.Join(new[] { " a.pdf ", "", null, "b.pdf", "a.pdf" }));

        [Fact]
        public void FromLines_OneEntryPerLine_BlankLinesDropped() =>
            Assert.Equal("a.pdf | b.pdf | c.pdf", SheetListText.FromLines("a.pdf\r\n\r\nb.pdf\nc.pdf\n"));

        [Fact]
        public void FromLines_PipeInsideALine_AlsoSplits() =>
            Assert.Equal("a.pdf | b.pdf | c.pdf", SheetListText.FromLines("a.pdf | b.pdf\nc.pdf"));

        [Fact]
        public void ToLines_RoundTripsThroughFromLines()
        {
            const string stored = "https://a.com/1.pdf | https://b.com/2.pdf";
            Assert.Equal(stored, SheetListText.FromLines(SheetListText.ToLines(stored)));
        }
    }
}
