using System.Collections.Generic;
using System.Linq;
using TurboSuite.Schedule.Models;
using TurboSuite.Shared.Helpers;
using Xunit;

namespace TurboSuite.Tests
{
    /// <summary>
    /// Oracle for the Type Mark identity owner (Core/Shared/Helpers/TypeMarkText.cs): marks differing only by
    /// case or surrounding whitespace are one type; a merged row shows the most common spelling (tie → natural
    /// order first); and a page carrying more than one raw spelling is flagged (spellings only, quoted).
    /// </summary>
    public class TypeMarkTextTests
    {
        [Theory]
        [InlineData("A1", "a1")]
        [InlineData("A1", "A1 ")]
        [InlineData(" a1", "A1  ")]
        public void Comparer_TrimsAndIgnoresCase(string x, string y)
        {
            Assert.True(TypeMarkText.Comparer.Equals(x, y));
            Assert.Equal(0, TypeMarkText.Comparer.Compare(x, y));
            Assert.Equal(TypeMarkText.Comparer.GetHashCode(x), TypeMarkText.Comparer.GetHashCode(y));
            Assert.Equal(TypeMarkText.Key(x), TypeMarkText.Key(y));
        }

        [Theory]
        [InlineData("A1", "A10")]
        [InlineData("A1", "A-1")]
        [InlineData("A 1", "A1")]       // inner whitespace is significant
        public void Comparer_DistinctMarksStayDistinct(string x, string y)
        {
            Assert.False(TypeMarkText.Comparer.Equals(x, y));
            Assert.NotEqual(TypeMarkText.Key(x), TypeMarkText.Key(y));
        }

        [Fact]
        public void Comparer_WorksAsDictionaryAndSortedDictionaryKey()
        {
            var dict = new Dictionary<string, int>(TypeMarkText.Comparer) { ["A1"] = 1 };
            Assert.True(dict.ContainsKey("a1 "));

            var sorted = new SortedDictionary<string, int>(TypeMarkText.Comparer) { ["a1 "] = 1 };
            Assert.True(sorted.ContainsKey("A1"));
        }

        [Fact]
        public void Key_IsTrimmedUpper()
            => Assert.Equal("A1", TypeMarkText.Key(" a1 "));

        [Fact]
        public void DisplaySpelling_MostCommonWins()
            => Assert.Equal("a1", TypeMarkText.DisplaySpelling(new[] { "A1", "a1", "a1 ", "a1" }));   // "a1 " trims to "a1"

        [Fact]
        public void DisplaySpelling_TieGoesToNaturalOrderFirst_Deterministically()
        {
            Assert.Equal("A1", TypeMarkText.DisplaySpelling(new[] { "a1", "A1" }));
            Assert.Equal("A1", TypeMarkText.DisplaySpelling(new[] { "A1", "a1" }));
        }

        [Fact]
        public void DisplaySpelling_BlankGroup_IsEmpty()
            => Assert.Equal("", TypeMarkText.DisplaySpelling(new[] { "", "  ", null }));

        [Fact]
        public void Spellings_AreDistinctRaw_KeepingWhitespace()
            => Assert.Equal(new[] { "A1", "A1 ", "a1" }, TypeMarkText.Spellings(new[] { "a1", "A1 ", "A1", "a1", " " }));

        // ── TurboSchedule page flag ─────────────────────────────────────────────────────────────────

        [Fact]
        public void Page_WithMixedSpellings_IsFlagged_SpellingsOnlyInTooltip()
        {
            var page = new FixtureTypeSpec("A1", PageKind.Fixture, new List<SpecField>(), null,
                TypeMarkText.Spellings(new[] { "A1", "a1 " }));

            Assert.True(page.HasMixedSpellings);
            Assert.Equal("(!) 2 spellings", page.SpellingsNote);
            Assert.Equal("'A1'\n'a1 '", page.SpellingsToolTip);
        }

        [Fact]
        public void Page_WithOneSpelling_IsNotFlagged()
        {
            var page = new FixtureTypeSpec("A1", PageKind.Fixture, new List<SpecField>(), null,
                TypeMarkText.Spellings(new[] { "A1", "A1" }));

            Assert.False(page.HasMixedSpellings);
            Assert.Equal("", page.SpellingsNote);
            Assert.Null(page.SpellingsToolTip);
        }
    }
}
