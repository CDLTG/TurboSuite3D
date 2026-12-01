using System.Linq;
using TurboSuite.Driver.Models;
using TurboSuite.Driver.Services;
using Xunit;

namespace TurboSuite.Tests.Driver
{
    /// <summary>
    /// Oracles for <see cref="DriverMatchDiagnostic"/>. These pin the SAME hard gates
    /// <see cref="DriverSelectionService"/> applies, reduced to one fixture type vs one driver type:
    /// valid driver, Voltage, Dimming Protocol (hard); Manufacturer (soft); TBD wildcard; wattage info.
    /// </summary>
    public class DriverMatchDiagnosticTests
    {
        private static FixtureData Fixture(string voltage = "24V", string dimming = "0-10V",
            string mfr = "AcmeLux", double typePower = 30)
            => new FixtureData
            {
                TypePower = typePower,
                LinearPower = 0,
                Voltage = voltage,
                DimmingProtocol = dimming,
                Manufacturer = mfr,
                HasRemotePowerSupply = true
            };

        private static DriverCandidateInfo Driver(string voltage = "24V", string dimming = "0-10V",
            string mfr = "AcmeLux", double power = 300, double sub = 100, bool isTbd = false)
            => new DriverCandidateInfo
            {
                Voltage = voltage,
                DimmingProtocol = dimming,
                Manufacturer = mfr,
                TotalPower = power,
                SubDriverPower = sub,
                DerateFactor = 1.0,
                IsTbd = isTbd
            };

        private static MatchCheck Check(DriverMatchReport r, string field)
            => r.Checks.Single(c => c.Field == field);

        [Fact]
        public void FullSpecMatch_Matches()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(), Driver());
            Assert.True(r.Matches);
            Assert.Equal(MatchVerdict.Pass, Check(r, "Voltage").Verdict);
            Assert.Equal(MatchVerdict.Pass, Check(r, "Dimming Protocol").Verdict);
            Assert.Equal(MatchVerdict.Pass, Check(r, "Manufacturer").Verdict);
            Assert.Equal(MatchVerdict.Pass, Check(r, "Valid driver").Verdict);
        }

        [Fact]
        public void VoltageMismatch_HardFails()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(voltage: "24V"), Driver(voltage: "120V"));
            Assert.False(r.Matches);
            var v = Check(r, "Voltage");
            Assert.Equal(MatchVerdict.Fail, v.Verdict);
            Assert.True(v.IsHardGate);
        }

        [Fact]
        public void VoltageMatchIsCaseInsensitive()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(voltage: "24v"), Driver(voltage: "24V"));
            Assert.Equal(MatchVerdict.Pass, Check(r, "Voltage").Verdict);
            Assert.True(r.Matches);
        }

        [Theory]
        [InlineData("24 V", "24V")]
        [InlineData("24VDC", "24 Volts")]
        [InlineData("24", "24 V")]      // a legacy Double-typed family reads back as a bare "24"
        public void VoltageSpellingVariants_Match_ShownValuesStayRaw(string fixtureV, string driverV)
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(voltage: fixtureV), Driver(voltage: driverV));
            var v = Check(r, "Voltage");
            Assert.Equal(MatchVerdict.Pass, v.Verdict);
            Assert.True(r.Matches);
            Assert.Equal(fixtureV, v.FixtureValue);
            Assert.Equal(driverV, v.DriverValue);
        }

        [Fact]
        public void VoltageRangeFallback_DoesNotMatchSingleVoltage()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(voltage: "12/24 V"), Driver(voltage: "24 V"));
            Assert.Equal(MatchVerdict.Fail, Check(r, "Voltage").Verdict);
            Assert.False(r.Matches);

            var same = DriverMatchDiagnostic.Compare(Fixture(voltage: "12/24 V"), Driver(voltage: "12/24 v"));
            Assert.Equal(MatchVerdict.Pass, Check(same, "Voltage").Verdict);
        }

        [Fact]
        public void ZeroDriverVoltage_IsUndeclared_NotAWildcard()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(voltage: "24 V"), Driver(voltage: "0"));
            var v = Check(r, "Voltage");
            Assert.Equal(MatchVerdict.Fail, v.Verdict);
            Assert.Contains("blank", v.Reason);
        }

        [Fact]
        public void BlankDriverVoltageIsNotWildcard_Fails()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(voltage: "24V"), Driver(voltage: ""));
            Assert.False(r.Matches);
            Assert.Equal(MatchVerdict.Fail, Check(r, "Voltage").Verdict);
        }

        [Fact]
        public void FixtureMissingVoltage_FailsForRealDriver()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(voltage: ""), Driver());
            Assert.False(r.Matches);
            Assert.Contains("fixture has no Voltage", Check(r, "Voltage").Reason);
        }

        [Fact]
        public void DimmingProtocolMismatch_HardFails()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(dimming: "0-10V"), Driver(dimming: "ELV"));
            Assert.False(r.Matches);
            Assert.Equal(MatchVerdict.Fail, Check(r, "Dimming Protocol").Verdict);
        }

        [Fact]
        public void ManufacturerDiffers_StillMatches_WithWarn()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(mfr: "AcmeLux"), Driver(mfr: "OtherCo"));
            Assert.True(r.Matches);
            Assert.Equal(MatchVerdict.Warn, Check(r, "Manufacturer").Verdict);
            Assert.False(Check(r, "Manufacturer").IsHardGate);
            Assert.Contains("Manufacturer differs", r.Summary);
        }

        [Fact]
        public void InvalidDriver_NonMultiplePower_HardFails()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(), Driver(power: 300, sub: 90));
            Assert.False(r.Matches);
            var valid = Check(r, "Valid driver");
            Assert.Equal(MatchVerdict.Fail, valid.Verdict);
            Assert.True(valid.IsHardGate);
        }

        [Fact]
        public void Tbd_MatchesEvenWhenSpecsDiffer()
        {
            // TBD is the wildcard: bypasses Voltage / Dimming / validity entirely.
            var r = DriverMatchDiagnostic.Compare(
                Fixture(voltage: "24V", dimming: "0-10V"),
                Driver(voltage: "120V", dimming: "ELV", power: 0, sub: 0, isTbd: true));
            Assert.True(r.Matches);
            Assert.Contains("TBD", r.Summary);
        }

        [Fact]
        public void Tbd_MatchesEvenWhenFixtureUnderspecified()
        {
            var r = DriverMatchDiagnostic.Compare(
                Fixture(voltage: "", dimming: ""),
                Driver(isTbd: true));
            Assert.True(r.Matches);
        }

        [Fact]
        public void Wattage_IsInfoOnly_NeverGates()
        {
            // A linear fixture with 0 type wattage must not block the match.
            var r = DriverMatchDiagnostic.Compare(Fixture(typePower: 0), Driver());
            Assert.True(r.Matches);
            Assert.Equal(MatchVerdict.Info, Check(r, "Wattage").Verdict);
            Assert.False(Check(r, "Wattage").IsHardGate);
        }

        [Theory]
        [InlineData("0-10 V", "0-10V")]
        [InlineData("0 - 10V", "0-10v")]
        [InlineData("dmx", "DMX")]
        public void DimmingSpellingVariants_Match_ShownValuesStayRaw(string fixtureD, string driverD)
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(dimming: fixtureD), Driver(dimming: driverD));
            var d = Check(r, "Dimming Protocol");
            Assert.Equal(MatchVerdict.Pass, d.Verdict);
            Assert.Equal(fixtureD, d.FixtureValue);
            Assert.Equal(driverD, d.DriverValue);
        }

        [Fact]
        public void OffListDimming_NeverMatches_EvenAgainstItself()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(dimming: "010V"), Driver(dimming: "010V"));
            var d = Check(r, "Dimming Protocol");
            Assert.Equal(MatchVerdict.Fail, d.Verdict);
            Assert.Contains("not a recognized Dimming Protocol", d.Reason);
            Assert.Contains("fixture value '010V'", d.Reason);
            Assert.False(r.Matches);
        }

        [Fact]
        public void OffListDriverDimming_NamesTheDriverSide()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(dimming: "0-10V"), Driver(dimming: "Lutron"));
            Assert.Contains("driver value 'Lutron'", Check(r, "Dimming Protocol").Reason);
        }

        [Fact]
        public void OffListDimming_TbdStillMatches()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(dimming: "010V"), Driver(isTbd: true));
            Assert.True(r.Matches);
        }

        [Theory]
        [InlineData("Pure Edge", "Pure Edge Lighting")]
        [InlineData("PURE EDGE LIGHTING, INC.", "pure edge")]
        [InlineData("Extant Architectural", "Extant")]
        public void ManufacturerVariants_Pass_ShownValuesStayRaw(string fixtureM, string driverM)
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(mfr: fixtureM), Driver(mfr: driverM));
            var m = Check(r, "Manufacturer");
            Assert.Equal(MatchVerdict.Pass, m.Verdict);
            Assert.Equal(fixtureM, m.FixtureValue);
            Assert.Equal(driverM, m.DriverValue);
        }

        [Fact]
        public void PunctuationOnlyManufacturer_IsBlank_NotAMatch()
        {
            var r = DriverMatchDiagnostic.Compare(Fixture(mfr: "--"), Driver(mfr: "."));
            Assert.Equal(MatchVerdict.Warn, Check(r, "Manufacturer").Verdict);
            Assert.Contains("blank on one side", Check(r, "Manufacturer").Reason);
        }
    }
}
