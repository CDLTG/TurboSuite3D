using System.Collections.Generic;
using System.Linq;
using TurboSuite.Zones.Models;
using TurboSuite.Zones.Services;
using Xunit;

namespace TurboSuite.Tests.Zones
{
    /// <summary>The lines the Control BOM's "generate anyway?" prompt lists: one per amp overload, pointing at
    /// the Panel Schedule's Module #N.</summary>
    public class OverloadReportTests
    {
        private static ModuleResult Module(string part, params ModuleOverload[] overloads)
        {
            var m = new ModuleResult { PartNumber = part, IsOverloaded = overloads.Length > 0 };
            m.Overloads.AddRange(overloads);
            return m;
        }

        private static ModuleOverload Slot(int i, string ckt, double amps, double limit)
            => new ModuleOverload { Kind = OverloadKind.Slot, SlotIndex = i, CircuitNumber = ckt, Amps = amps, Limit = limit };

        private static ModuleOverload Total(double amps, double limit)
            => new ModuleOverload { Kind = OverloadKind.Total, SlotIndex = -1, Amps = amps, Limit = limit };

        private static PanelAllocationResult Allocation(params (int Loc, string Name, ModuleResult[] Modules)[] panels)
        {
            var result = new PanelAllocationResult();
            foreach (var g in panels.GroupBy(p => p.Loc))
            {
                var loc = new LocationResult { LocationNumber = g.Key };
                foreach (var p in g)
                {
                    var panel = new PanelResult { PanelName = p.Name, SelectedPanelSize = 8 };
                    panel.Modules.AddRange(p.Modules);
                    loc.Panels.Add(panel);
                }
                result.Locations.Add(loc);
            }
            return result;
        }

        [Fact]
        public void CleanAllocation_Empty()
            => Assert.Empty(OverloadReport.Build(Allocation((1, "1-A", new[] { Module("LQSE-4A5-120-D") }))));

        [Fact]
        public void PanelThenModuleThenSlots_TotalLast_ExactFormat()
        {
            var lines = OverloadReport.Build(Allocation(
                (1, "1-A", new[]
                {
                    Module("LQSE-4A5-120-D"),
                    Module("LQSE-4A5-120-D", Slot(1, "5", 5.0, 4.2), Slot(2, "6", 5.0, 4.2), Total(16.8, 16.0)),
                }),
                (2, "2-A", new[] { Module("LQSE-4T20-120-D", Total(37.0, 20.0)) })));

            Assert.Equal(new[]
            {
                "1-A, Module #2 (LQSE-4A5-120-D): Slot 2 (ckt 5): 5.0 A > 4.2 A",
                "1-A, Module #2 (LQSE-4A5-120-D): Slot 3 (ckt 6): 5.0 A > 4.2 A",
                "1-A, Module #2 (LQSE-4A5-120-D): Total: 16.8 A > 16 A",
                "2-A, Module #1 (LQSE-4T20-120-D): Total: 37.0 A > 20 A",
            }, lines);
        }

        [Fact]
        public void DaliModuleAhead_TakesAPosition_AndIsSkipped()
        {
            var dali = new ModuleResult { PartNumber = "LQSE2-1DALUNV-D", OrderedBySubsystem = true, IsOverloaded = true };
            var lines = OverloadReport.Build(Allocation(
                (1, "1-A", new[] { dali, Module("LQSE-4A5-120-D", Slot(0, "1", 7.0, 6.6)) })));

            Assert.Equal(new[] { "1-A, Module #2 (LQSE-4A5-120-D): Slot 1 (ckt 1): 7.0 A > 6.6 A" }, lines);
        }

        [Fact]
        public void ReturnsEveryLine_CappingIsTheCallersJob()
        {
            var modules = Enumerable.Range(0, 5)
                .Select(i => Module("LQSE-4A5-120-D", Slot(0, "a", 7, 6.6), Slot(1, "b", 5, 4.2),
                    Slot(2, "c", 5, 4.2), Slot(3, "d", 5, 4.2)))
                .ToArray();
            Assert.Equal(20, OverloadReport.Build(Allocation((1, "1-A", modules))).Count);
        }
    }
}
