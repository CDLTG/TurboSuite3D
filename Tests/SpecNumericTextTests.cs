using TurboSuite.Schedule.Services;
using Xunit;

namespace TurboSuite.Tests.Schedule
{
    /// <summary>
    /// Pins how a numeric field's unit-ful model display becomes an exported cell: clean scalars export as
    /// real numbers, while length/compound units fall back to verbatim text.
    /// </summary>
    public class SpecNumericTextTests
    {
        // ── TryBare: scalar units succeed, lengths/compounds fall back to verbatim ──

        [Theory]
        [InlineData("32 W", "32")]
        [InlineData("277 V", "277")]
        [InlineData("32.00 W", "32.00")]
        [InlineData("85 %", "85")]
        [InlineData("3500 K", "3500")]
        [InlineData("24°", "24")]
        [InlineData("90", "90")]        // unitless integer (e.g. CRI)
        [InlineData("-5 W", "-5")]
        [InlineData("12 W/ft", "12")]   // pure ratio unit (Power/Length)
        [InlineData("110 lm/W", "110")] // pure ratio unit (Efficacy)
        public void TryBare_Scalar_Succeeds(string display, string expectedBare)
        {
            Assert.True(SpecNumericText.TryBare(display, out var bare));
            Assert.Equal(expectedBare, bare);
        }

        [Theory]
        [InlineData("3\"")]             // inch mark
        [InlineData("0' - 3\"")]        // feet-inches
        [InlineData("1 1/2\"")]         // fractional inches
        public void TryBare_LengthOrCompound_FallsBackToVerbatim(string display)
        {
            Assert.False(SpecNumericText.TryBare(display, out var bare));
            Assert.Equal(display.Trim(), bare);
        }

        [Fact]
        public void TryBare_Blank_IsTrivialSuccess()
        {
            Assert.True(SpecNumericText.TryBare("   ", out var bare));
            Assert.Equal("", bare);
        }

        // ── TryNumber: what the export writes as a real number ──

        [Theory]
        [InlineData("32 W", 32.0)]
        [InlineData("32.00 W", 32.0)]   // display precision is noise
        [InlineData("1,000 lm", 1000.0)] // thousands separator is noise
        [InlineData("12 W/ft", 12.0)]   // ratio unit
        [InlineData("0 lm/W", 0.0)]
        [InlineData("-5 W", -5.0)]
        public void TryNumber_Scalar_ParsesMagnitude(string display, double expected)
        {
            Assert.True(SpecNumericText.TryNumber(display, out var value));
            Assert.Equal(expected, value);
        }

        [Theory]
        [InlineData("3\"")]             // length → verbatim text
        [InlineData("0' - 3\"")]
        [InlineData("")]                // blank → empty cell, not 0
        [InlineData("   ")]
        public void TryNumber_LengthOrBlank_Fails(string display)
        {
            Assert.False(SpecNumericText.TryNumber(display, out _));
        }
    }
}
