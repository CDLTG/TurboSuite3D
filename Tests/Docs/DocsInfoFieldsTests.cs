using System.Linq;
using TurboSuite.Docs.Models;
using Xunit;

namespace TurboSuite.Tests.Docs
{
    /// <summary>
    /// Oracle suite for <see cref="DocsInfoFields"/>: what TurboDocs' Docs Information drawer
    /// writes back to the model (<see cref="DocsInfoFields.Changed"/>), how a branding URL
    /// parameter becomes an image path (<see cref="DocsInfoFields.ToImagePath"/>,
    /// <see cref="DocsInfoFields.Normalized"/>), and which Counts paths Excel can embed
    /// (<see cref="DocsInfoFields.IsPngOrJpeg"/>).
    /// </summary>
    public class DocsInfoFieldsTests
    {
        private static DocsInfoFields AllPresent(string value = "")
        {
            var f = new DocsInfoFields();
            foreach (var field in DocsInfoFields.All)
                f[field] = new DocsInfoValue(value, isPresent: true);
            return f;
        }

        [Fact]
        public void Unchanged_ReportsNothing()
        {
            var loaded = AllPresent("x");
            Assert.Empty(DocsInfoFields.Changed(loaded, loaded.Clone()));
        }

        [Fact]
        public void WhitespaceOnlyDifference_IsNotAChange()
        {
            var loaded = AllPresent();
            loaded[DocsInfoField.Location] = new DocsInfoValue("Aspen, CO", true);
            var current = loaded.Clone();
            current[DocsInfoField.Location] = new DocsInfoValue("  Aspen, CO \t", true);
            current[DocsInfoField.Phone] = new DocsInfoValue("   ", true);

            Assert.Empty(DocsInfoFields.Changed(loaded, current));
        }

        [Fact]
        public void Change_IsReportedTrimmed()
        {
            var loaded = AllPresent();
            var current = loaded.Clone();
            current[DocsInfoField.Email] = new DocsInfoValue("  info@example.com ", true);

            var change = Assert.Single(DocsInfoFields.Changed(loaded, current));
            Assert.Equal(DocsInfoField.Email, change.Field);
            Assert.Equal("info@example.com", change.Value);
        }

        [Fact]
        public void CaseChange_IsAChange()
        {
            var loaded = AllPresent();
            loaded[DocsInfoField.Address] = new DocsInfoValue("1 main st", true);
            var current = loaded.Clone();
            current[DocsInfoField.Address] = new DocsInfoValue("1 Main St", true);

            Assert.Single(DocsInfoFields.Changed(loaded, current));
        }

        [Fact]
        public void Clearing_IsAChange_ToEmpty()
        {
            var loaded = AllPresent("old");
            var current = loaded.Clone();
            current[DocsInfoField.Location] = new DocsInfoValue("", true);

            var change = Assert.Single(DocsInfoFields.Changed(loaded, current));
            Assert.Equal(string.Empty, change.Value);
        }

        [Fact]
        public void ChangeOnMissingParameter_IsIgnored()
        {
            var loaded = new DocsInfoFields();   // nothing present
            var current = new DocsInfoFields();
            current[DocsInfoField.Location] = new DocsInfoValue("Typed anyway", isPresent: false);

            Assert.Empty(DocsInfoFields.Changed(loaded, current));
        }

        [Fact]
        public void CompanyChanges_AreReported_LikeProject()
        {
            var loaded = AllPresent();
            var current = loaded.Clone();
            foreach (var field in DocsInfoFields.Company)
                current[field] = new DocsInfoValue(@"\\server\share\new.png", true);

            var fields = DocsInfoFields.Changed(loaded, current).Select(c => c.Field).ToArray();
            Assert.Equal(DocsInfoFields.Company.ToArray(), fields);
        }

        [Fact]
        public void Normalized_Snapshot_DoesNotRewriteATemplateSpelling()
        {
            // The template stored a quoted path and a file:// URI; the drawer shows plain paths.
            var raw = AllPresent();
            raw[DocsInfoField.Logo] = new DocsInfoValue(@"""\\server\share\logo.png""", true);
            raw[DocsInfoField.FooterBanner] = new DocsInfoValue("file://server/share/f.png", true);
            raw[DocsInfoField.Website] = new DocsInfoValue("  example.com ", true);

            var loaded = raw.Normalized();
            Assert.Equal(@"\\server\share\logo.png", loaded[DocsInfoField.Logo].Value);
            Assert.Equal(@"\\server\share\f.png", loaded[DocsInfoField.FooterBanner].Value);
            Assert.Equal("example.com", loaded[DocsInfoField.Website].Value);

            // Opening and closing the drawer without an edit writes nothing.
            Assert.Empty(DocsInfoFields.Changed(loaded, loaded.Clone()));
        }

        [Fact]
        public void Normalized_KeepsPresence()
        {
            var raw = new DocsInfoFields();
            raw[DocsInfoField.Logo] = new DocsInfoValue("x.png", isPresent: false);
            Assert.False(raw.Normalized()[DocsInfoField.Logo].IsPresent);
            Assert.False(raw.Normalized()[DocsInfoField.Location].IsPresent);
        }

        [Fact]
        public void SeveralChanges_ComeBackInFieldOrder()
        {
            var loaded = AllPresent();
            var current = loaded.Clone();
            current[DocsInfoField.Email] = new DocsInfoValue("e", true);
            current[DocsInfoField.Location] = new DocsInfoValue("l", true);

            var fields = DocsInfoFields.Changed(loaded, current).Select(c => c.Field).ToArray();
            Assert.Equal(new[] { DocsInfoField.Location, DocsInfoField.Email }, fields);
        }

        [Fact]
        public void ProjectCompanyAndCounts_SplitTheFields_InDrawerOrder()
        {
            Assert.Empty(DocsInfoFields.Project.Intersect(DocsInfoFields.Company));
            Assert.Empty(DocsInfoFields.Project.Intersect(DocsInfoFields.Counts));
            Assert.Empty(DocsInfoFields.Company.Intersect(DocsInfoFields.Counts));
            var declared = System.Enum.GetValues(typeof(DocsInfoField)).Cast<DocsInfoField>().ToArray();
            Assert.Equal(declared, DocsInfoFields.All.ToArray());
            Assert.Equal(11, DocsInfoFields.All.Distinct().Count());
            Assert.Equal(11, DocsInfoFields.All.Select(DocsInfoFields.ParameterName).Distinct().Count());
        }

        [Fact]
        public void ImageFields_AreTheCompanyImages_PlusCounts_AndOnlyCountsIsRaster()
        {
            Assert.Equal(new[]
                {
                    DocsInfoField.Logo, DocsInfoField.VerticalBanner, DocsInfoField.FooterBanner,
                    DocsInfoField.CountsHeader, DocsInfoField.CountsFooter, DocsInfoField.CountsBanner,
                },
                DocsInfoFields.All.Where(DocsInfoFields.IsImagePath).ToArray());
            Assert.Equal(DocsInfoFields.Counts.ToArray(),
                DocsInfoFields.All.Where(DocsInfoFields.IsRasterImagePath).ToArray());
        }

        [Fact]
        public void CountsChanges_AreReported()
        {
            var loaded = AllPresent();
            var current = loaded.Clone();
            current[DocsInfoField.CountsBanner] = new DocsInfoValue(@"\\server\share\banner.png", true);

            var change = Assert.Single(DocsInfoFields.Changed(loaded, current));
            Assert.Equal(DocsInfoField.CountsBanner, change.Field);
        }

        [Theory]
        [InlineData(@"\\server\share\header.png", true)]
        [InlineData(@"C:\Brand\footer.JPG", true)]
        [InlineData(@"C:\Brand\footer.jpeg", true)]
        [InlineData(@"  ""C:\Brand\banner.png""  ", true)]
        [InlineData("file:///C:/Brand/banner.png", true)]
        [InlineData(@"C:\Brand\banner.pdf", false)]
        [InlineData(@"C:\Brand\banner.bmp", false)]
        [InlineData(@"C:\Brand.png\banner", false)]
        [InlineData(@"C:\Brand\banner", false)]
        [InlineData(@"C:\Brand\<bad>|.png", true)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void IsPngOrJpeg_JudgesTheExtension(string? path, bool expected)
        {
            Assert.Equal(expected, DocsInfoFields.IsPngOrJpeg(path));
        }

        [Theory]
        [InlineData(@"\\server\share\logo.png", @"\\server\share\logo.png")]
        [InlineData(@"  ""\\server\share\logo.png""  ", @"\\server\share\logo.png")]
        [InlineData(@"C:\Brand\banner.pdf", @"C:\Brand\banner.pdf")]
        [InlineData("file:///C:/Brand/banner.png", @"C:\Brand\banner.png")]
        [InlineData("file://server/share/logo.png", @"\\server\share\logo.png")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void ToImagePath_NormalizesPastedForms(string? raw, string expected)
        {
            Assert.Equal(expected, DocsInfoFields.ToImagePath(raw));
        }
    }
}
