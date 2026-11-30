using System.Globalization;
using TurboSuite.Docs.Services;
using TurboSuite.Zones.Models;
using Xunit;

namespace TurboSuite.Tests.Docs
{
    /// <summary>The Panel Schedule module-header flag for a module over its total amp limit. Reads only the
    /// allocator's ModuleResult.Overloads.</summary>
    public class ModuleTotalOverloadTests
    {
        private static ModuleResult With(params ModuleOverload[] overloads)
        {
            var m = new ModuleResult();
            m.Overloads.AddRange(overloads);
            return m;
        }

        private static ModuleOverload Total(double amps, double limit)
            => new ModuleOverload { Kind = OverloadKind.Total, SlotIndex = -1, Amps = amps, Limit = limit };

        private static ModuleOverload Slot(int i, double amps, double limit)
            => new ModuleOverload { Kind = OverloadKind.Slot, SlotIndex = i, CircuitNumber = "1", Amps = amps, Limit = limit };

        [Fact]
        public void TotalEntry_NamesLimitAndTotal()
        {
            var m = With(Slot(1, 5.0, 4.2), Total(16.8, 16.0));
            Assert.Equal(" — exceeds 16 A module total (16.8 A)", ModuleTotalOverload.Describe(m));
            Assert.Equal(" — over 16 A total", ModuleTotalOverload.DescribeShort(m));
        }

        [Fact]
        public void SlotEntriesOnly_Null()
            => Assert.Null(ModuleTotalOverload.Describe(With(Slot(1, 5.0, 4.2))));

        [Fact]
        public void NoOverloads_Null()
        {
            Assert.Null(ModuleTotalOverload.Describe(new ModuleResult()));
            Assert.Null(ModuleTotalOverload.Describe(new ModuleResult { IsOverloaded = true, OrderedBySubsystem = true }));   // DALI
            Assert.Null(ModuleTotalOverload.Describe(new ModuleResult { PartNumber = "CLX-2DIMU8" }));   // Crestron
        }

        [Fact]
        public void InvariantCulture()
        {
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                Assert.Equal(" — exceeds 16 A module total (16.8 A)", ModuleTotalOverload.Describe(With(Total(16.8, 16.0))));
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }
    }
}
