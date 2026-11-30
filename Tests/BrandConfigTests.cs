using System.Collections.Generic;
using System.Linq;
using TurboSuite.Docs.Services;
using TurboSuite.Zones.Models;
using Xunit;

namespace TurboSuite.Tests.Zones
{
    /// <summary>
    /// BrandConfig invariants the allocator relies on, and the one overload rule on ModuleAmpLimits.
    /// "Never redder than before" (the allocator's guarantee 2) depends on an upgrade only loosening limits,
    /// so that is pinned here for every base → upgrade pair in every brand variant.
    /// </summary>
    public class BrandConfigTests
    {
        public static IEnumerable<object[]> BrandVariants() => new[]
        {
            new object[] { BrandConfig.CreateLutron(useDedicatedRelayModule: false) },
            new object[] { BrandConfig.CreateLutron(useDedicatedRelayModule: true) },
            new object[] { BrandConfig.Crestron },
        };

        [Theory]
        [MemberData(nameof(BrandVariants))]
        public void EveryUpgrade_IsComplete_AndOnlyLoosensLimits(BrandConfig brand)
        {
            foreach (var kv in brand.ModuleUpgrades ?? new Dictionary<string, string>())
            {
                var baseLimits = brand.GetAmpLimits(kv.Key);
                var up = brand.GetAmpLimits(kv.Value);
                Assert.NotNull(baseLimits);
                Assert.NotNull(up);
                Assert.NotEqual(kv.Value, brand.GetPartDescription(kv.Value));   // has a real description
                Assert.False(string.IsNullOrEmpty(ControlCutSheetUrlResolver.ResolvePart(kv.Value)));
                Assert.True(up!.ModuleTotalAmpLimit >= baseLimits!.ModuleTotalAmpLimit);
                Assert.True(up.Slot1AmpLimit >= baseLimits.Slot1AmpLimit);
                Assert.True(up.DefaultSlotAmpLimit >= baseLimits.DefaultSlotAmpLimit);
                Assert.Equal(baseLimits.Voltage, up.Voltage);   // amps are computed once, at the base voltage
            }
        }

        [Fact]
        public void Lutron_4T5UpgradesTo4T20_WithItsLimitsAndDescription()
        {
            var lutron = BrandConfig.Lutron;
            Assert.Equal("LQSE-4T20-120-D", lutron.GetUpgradePartNumber("LQSE-4T5-120-D"));
            Assert.Null(lutron.GetUpgradePartNumber("LQSE-4A5-120-D"));
            Assert.Null(BrandConfig.CreateLutron(true).GetUpgradePartNumber("LQSE-4S8-120-D"));
            var l = lutron.GetAmpLimits("LQSE-4T20-120-D")!;
            Assert.Equal((16.0, 16.0, 20.0), (l.Slot1AmpLimit, l.DefaultSlotAmpLimit, l.ModuleTotalAmpLimit));
            Assert.Equal("DIN Rail Power Module 20A (0-10V and Switching)", lutron.GetPartDescription("LQSE-4T20-120-D"));
        }

        [Theory]
        [InlineData("crestron", "Crestron")]
        [InlineData("Crestron", "Crestron")]
        [InlineData(null, "Lutron")]
        [InlineData("Lutron", "Lutron")]
        [InlineData("Unknown", "Lutron")]
        public void Resolve_IsCaseInsensitive_DefaultsToLutron(string? name, string expected)
            => Assert.Equal(expected, BrandConfig.Resolve(name!, false).Name);

        [Fact]
        public void Resolve_HonoursDedicatedRelayFlag()
        {
            Assert.Equal("LQSE-4S8-120-D", BrandConfig.Resolve("Lutron", true).GetModulePartNumber("Relay"));
            Assert.Equal("LQSE-4T5-120-D", BrandConfig.Resolve("Lutron", false).GetModulePartNumber("Relay"));
        }

        // LQSE-4A5: slot 1 6.6 A, other slots 4.2 A, total 16 A.
        private static ModuleAmpLimits A5 => BrandConfig.Lutron.GetAmpLimits("LQSE-4A5-120-D")!;

        [Fact]
        public void IsSlotOver_IsTotalOver_EpsilonBoundary()
        {
            var t5 = BrandConfig.Lutron.GetAmpLimits("LQSE-4T5-120-D")!;
            Assert.False(t5.IsSlotOver(0, 5.0));
            Assert.True(t5.IsSlotOver(0, 5.0001));
            Assert.False(A5.IsSlotOver(1, 504.0 / 120.0));   // 4.2 A via the VA path
            Assert.False(t5.IsTotalOver(20.0));
            Assert.True(t5.IsTotalOver(20.001));
        }

        [Fact]
        public void HasSlotOverload_OnePromoted_False_Two_True()
        {
            Assert.False(A5.HasSlotOverload(new[] { 1.0, 5.0 }));        // 5 A promotes to slot 1 (6.6)
            Assert.True(A5.HasSlotOverload(new[] { 1.0, 5.0, 5.0 }));    // the second 5 A sits in a 4.2 A slot
            Assert.True(A5.HasSlotOverload(new[] { 7.0 }));              // over slot 1 on its own
            Assert.False(A5.HasSlotOverload(new[] { 4.2, 4.2, 4.2, 4.2 }));   // total only
        }

        [Fact]
        public void Overloads_OneEntryPerRedSlot_PlusTotalLast()
        {
            var o = A5.Overloads(new[] { 7.0, 5.0, 4.0, 1.0 });   // slot order; total 17
            Assert.Equal(3, o.Count);
            Assert.Equal((OverloadKind.Slot, 0, 7.0, 6.6), (o[0].Kind, o[0].SlotIndex, o[0].Amps, o[0].Limit));
            Assert.Equal((OverloadKind.Slot, 1, 5.0, 4.2), (o[1].Kind, o[1].SlotIndex, o[1].Amps, o[1].Limit));
            Assert.Equal(OverloadKind.Total, o[2].Kind);
            Assert.Equal(17.0, o[2].Amps, precision: 9);
            Assert.Equal(16.0, o[2].Limit);
            Assert.Equal(3, A5.OverloadCount(new[] { 7.0, 5.0, 4.0, 1.0 }));
            Assert.Empty(A5.Overloads(new[] { 6.0, 4.0, 1.0 }));
        }

        [Fact]
        public void FitsTotal_CapacityAndTotalOnly()
        {
            Assert.True(A5.FitsTotal(new[] { 5.0 }, 5.0, 4));             // two over-default circuits: fine for count
            Assert.False(A5.FitsTotal(new[] { 1.0, 1.0, 1.0, 1.0 }, 1.0, 4));   // full
            Assert.False(A5.FitsTotal(new[] { 6.0, 6.0 }, 4.1, 4));       // 16.1 A > 16
        }

        [Fact]
        public void FitsSlots_KeepsCleanCircuitsOutOfRedSlots()
        {
            Assert.False(A5.FitsSlots(new[] { 5.0 }, 5.0, 4));            // second slot-1-only circuit
            Assert.True(A5.FitsSlots(new[] { 7.0 }, 7.0, 4));             // red-alone beside red-alone
            Assert.False(A5.FitsSlots(new[] { 7.0 }, 5.0, 4));            // red-alone beside slot-1-only
            Assert.True(A5.FitsSlots(new[] { 5.0 }, 1.0, 4));
        }
    }
}
