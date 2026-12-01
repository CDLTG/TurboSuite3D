using System.Collections.Generic;
using System.Linq;
using TurboSuite.Abstractions;
using TurboSuite.Driver.Models;
using TurboSuite.Driver.Services;
using Xunit;

namespace TurboSuite.Tests.Driver
{
    /// <summary>
    /// Oracle for the TurboDriver / TurboRPS "least overkill" tie-breaker: among driver types
    /// that pack a load equally well (same physical count, same total sub-drivers), the smallest
    /// -rated unit that still fits must win. Regression guard for a 30 W circuit landing on a
    /// 1000 W transformer purely because "1000W" sorts before "100W" in the candidate list.
    ///
    /// The transformer ladder is the worst case: nine single-unit drivers (Power == Sub-Driver
    /// Power ⇒ SubDriverCount = 1) spanning 100–1000 W, so a small load ties on every criterion
    /// above the new one.
    /// </summary>
    public class DriverSelectionServiceTests
    {
        private const string Volts = "24";
        private const string Protocol = "0-10V";
        private const string Mfr = "ACME";

        private static readonly double[] TransformerRatings =
            { 100, 150, 250, 300, 500, 600, 750, 900, 1000 };

        /// <summary>
        /// The nine-type transformer family, deliberately handed to the selector in the same
        /// pathological order the shim collector produces — lexical by type name, so "1000W"
        /// comes first. A robust tie-breaker must not depend on this order.
        /// </summary>
        private static List<DriverCandidateInfo> TransformerLadder(double derate = 1.0)
        {
            // Lexical order of "<rating>W": digit-by-digit, so 1000 sorts before 100, etc.
            return TransformerRatings
                .OrderBy(r => $"{r:0}W", System.StringComparer.Ordinal)
                .Select(r => new DriverCandidateInfo
                {
                    SymbolRef = new ElementRef((long)r),
                    FamilyTypeName = $"{r:0}W",
                    FamilyName = "XFMR",
                    CatalogNumber = $"XFMR-{r:0}",
                    Manufacturer = Mfr,
                    TotalPower = r,
                    SubDriverPower = r,       // transformer: one unit, no sub-drivers
                    SubDriverCount = 1,
                    IsValidDriver = true,
                    DimmingProtocol = Protocol,
                    Voltage = Volts,
                    DerateFactor = derate,
                    IsTbd = false
                })
                .ToList();
        }

        private static List<FixtureData> Downlights(int count, double watts)
        {
            return Enumerable.Range(0, count)
                .Select(i => new FixtureData
                {
                    FixtureId = new ElementRef(1000 + i),
                    TypeMark = "L",
                    TypePower = watts,
                    Manufacturer = Mfr,
                    DimmingProtocol = Protocol,
                    Voltage = Volts,
                    HasRemotePowerSupply = true
                })
                .ToList();
        }

        [Fact]
        public void SmallLoad_PicksSmallestTransformerThatFits_Not1000W()
        {
            // 4 × 7.5 W = 30 W — the reported case. Every type holds it in one unit, so all nine
            // tie on driver/sub-driver count; the 100 W must win, not the lexically-first 1000 W.
            var rec = new DriverSelectionService().GetRecommendation(Downlights(4, 7.5), TransformerLadder());

            Assert.True(rec.HasMatch);
            Assert.Equal("100W", rec.DriverType);
            Assert.Equal(1, rec.DriverCount);
        }

        [Theory]
        [InlineData(120, "150W")]   // just over 100 ⇒ 150
        [InlineData(100, "100W")]   // exactly 100 ⇒ 100 (inclusive fit)
        [InlineData(175, "250W")]   // between 150 and 250 ⇒ 250
        [InlineData(600, "600W")]   // exactly 600 ⇒ 600
        public void PicksSmallestRatingThatFits_NoDerate(double totalWatts, string expectedType)
        {
            // One fixture carrying the whole load, so the pick is purely "smallest cap ≥ load".
            var rec = new DriverSelectionService().GetRecommendation(Downlights(1, totalWatts), TransformerLadder());

            Assert.Equal(expectedType, rec.DriverType);
            Assert.Equal(1, rec.DriverCount);
        }

        [Fact]
        public void Derate_PushesToNextSizeUp_WhenLoadExceedsDeratedCeiling()
        {
            // 225 W at 80 %: 250×0.8 = 200 < 225 ⇒ the 250 splits into 2 units and loses on
            // DriversNeeded; 300×0.8 = 240 ≥ 225 ⇒ one unit. So the 300 W wins, not the 250 W.
            var rec = new DriverSelectionService().GetRecommendation(Downlights(1, 225), TransformerLadder(derate: 0.80));

            Assert.Equal("300W", rec.DriverType);
            Assert.Equal(1, rec.DriverCount);
        }

        [Fact]
        public void Derate_InclusiveAtDeratedCeiling()
        {
            // 200 W at 80 %: 250×0.8 = 200 ≥ 200 (inclusive) ⇒ the 250 holds it in one unit and,
            // being smaller than the 300, wins.
            var rec = new DriverSelectionService().GetRecommendation(Downlights(1, 200), TransformerLadder(derate: 0.80));

            Assert.Equal("250W", rec.DriverType);
            Assert.Equal(1, rec.DriverCount);
        }

        // ── Voltage is matched on VoltageText's key, not the raw string (TurboDMX-1 sibling) ─────────

        private static List<FixtureData> WithVoltage(List<FixtureData> fixtures, string voltage)
        {
            foreach (var f in fixtures) f.Voltage = voltage;
            return fixtures;
        }

        private static List<DriverCandidateInfo> WithVoltage(List<DriverCandidateInfo> drivers, string voltage)
        {
            foreach (var d in drivers) d.Voltage = voltage;
            return drivers;
        }

        [Theory]
        [InlineData("24 V", "24V")]
        [InlineData("24VDC", "24")]
        [InlineData("24 volts", "24 V")]
        public void VoltageSpellingVariants_StillMatchARealDriver(string fixtureV, string driverV)
        {
            var rec = new DriverSelectionService().GetRecommendation(
                WithVoltage(Downlights(4, 7.5), fixtureV), WithVoltage(TransformerLadder(), driverV));

            Assert.True(rec.HasMatch);
            Assert.Equal("100W", rec.DriverType);
        }

        [Fact]
        public void VoltageRange_DoesNotMatchSingleVoltageDriver()
        {
            var rec = new DriverSelectionService().GetRecommendation(
                WithVoltage(Downlights(4, 7.5), "12/24 V"), WithVoltage(TransformerLadder(), "24 V"));

            Assert.False(rec.HasMatch);
        }

        // ── Dimming Protocol is matched on DimmingModuleResolver.Canonical ───────────────────────────

        private static List<FixtureData> WithDimming(List<FixtureData> fixtures, string dimming)
        {
            foreach (var f in fixtures) f.DimmingProtocol = dimming;
            return fixtures;
        }

        private static List<DriverCandidateInfo> WithDimming(List<DriverCandidateInfo> drivers, string dimming)
        {
            foreach (var d in drivers) d.DimmingProtocol = dimming;
            return drivers;
        }

        [Fact]
        public void DimmingSpellingVariant_StillMatchesARealDriver()
        {
            var rec = new DriverSelectionService().GetRecommendation(
                WithDimming(Downlights(4, 7.5), "0 - 10 V"), WithDimming(TransformerLadder(), "0-10v"));

            Assert.True(rec.HasMatch);
            Assert.Equal("100W", rec.DriverType);
        }

        [Fact]
        public void OffListDimming_NeverMatches_AndSaysWhy()
        {
            var rec = new DriverSelectionService().GetRecommendation(
                WithDimming(Downlights(4, 7.5), "010V"), WithDimming(TransformerLadder(), "010V"));

            Assert.False(rec.HasMatch);
            Assert.Contains("Dimming Protocol '010V' is not a recognized value.", rec.WarningMessage);
            Assert.DoesNotContain("don't declare", rec.WarningMessage);
        }

        // ── Manufacturer preference is matched on ManufacturerText.MatchKey ─────────────────────────

        private static DriverCandidateInfo SingleUnit(long id, string family, string mfr) => new DriverCandidateInfo
        {
            SymbolRef = new ElementRef(id),
            FamilyRef = new ElementRef(id + 1000),
            FamilyTypeName = "100W",
            FamilyName = family,
            CatalogNumber = family + "-100",
            Manufacturer = mfr,
            TotalPower = 100,
            SubDriverPower = 100,
            SubDriverCount = 1,
            IsValidDriver = true,
            DimmingProtocol = Protocol,
            Voltage = Volts,
            DerateFactor = 1.0,
            IsTbd = false
        };

        [Fact]
        public void ManufacturerSpellingVariant_StillWinsThePreference()
        {
            // Fixtures say "ACME"; the otherwise-identical other-maker family comes first in the list.
            var drivers = new List<DriverCandidateInfo>
            {
                SingleUnit(1, "OTHER", "Other Co"),
                SingleUnit(2, "ACMEXF", "Acme Lighting, Inc."),
            };

            var rec = new DriverSelectionService().GetRecommendation(Downlights(4, 7.5), drivers);

            Assert.True(rec.HasMatch);
            Assert.Equal("ACMEXF", rec.RecommendedCandidate.FamilyName);
        }
    }
}
