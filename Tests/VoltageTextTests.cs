using TurboSuite.Shared.Helpers;
using Xunit;

namespace TurboSuite.Tests
{
    /// <summary>
    /// Oracle for the Voltage matched-text owner (Core/Shared/Helpers/VoltageText.cs): one row per entry in
    /// the plan's shape table. A clean voltage keys to its number; anything else falls back to trimmed text;
    /// blank and zero are undeclared.
    /// </summary>
    public class VoltageTextTests
    {
        [Theory]
        [InlineData("24 V")]
        [InlineData("24V")]
        [InlineData("24 v")]
        [InlineData("24VDC")]
        [InlineData("24 Vdc")]
        [InlineData("24VAC")]
        [InlineData("24 Volts")]
        [InlineData("24 volt")]
        [InlineData("24")]
        [InlineData("  24  V  ")]
        [InlineData("24.0 V")]
        public void CleanVoltage_KeysToNumber24(string raw)
        {
            Assert.True(VoltageText.TryParseVolts(raw, out double volts));
            Assert.Equal(24.0, volts);
            Assert.Equal("24", VoltageText.MatchKey(raw));
        }

        [Fact]
        public void Fractional_KeysWithoutTrailingZeros()
        {
            Assert.True(VoltageText.TryParseVolts("12.5 V", out double volts));
            Assert.Equal(12.5, volts);
            Assert.Equal("12.5", VoltageText.MatchKey("12.50V"));
        }

        [Theory]
        [InlineData("12/24 V", "12/24 V")]      // leftover after the number
        [InlineData("120-277 V", "120-277 V")]
        [InlineData("UNV", "UNV")]               // no leading number
        [InlineData(" Universal ", "Universal")]
        [InlineData("24 W", "24 W")]             // not a voltage unit
        [InlineData("24 V 2A", "24 V 2A")]
        public void NotASingleVoltage_FallsBackToTrimmedText(string raw, string key)
        {
            Assert.False(VoltageText.TryParseVolts(raw, out double volts));
            Assert.Equal(0.0, volts);
            Assert.Equal(key, VoltageText.MatchKey(raw));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("0")]
        [InlineData("0 V")]
        public void BlankOrZero_IsUndeclared(string? raw)
        {
            Assert.Equal("", VoltageText.MatchKey(raw));
        }

        [Fact]
        public void FallbackMatchesOnlyItsOwnText_CaseInsensitive()
        {
            var cmp = VoltageText.KeyComparer;
            Assert.True(cmp.Equals(VoltageText.MatchKey("12/24 V"), VoltageText.MatchKey("12/24 v")));
            Assert.False(cmp.Equals(VoltageText.MatchKey("12/24 V"), VoltageText.MatchKey("24 V")));
            Assert.True(cmp.Equals(VoltageText.MatchKey("24 V"), VoltageText.MatchKey("24VDC")));
        }
    }
}
