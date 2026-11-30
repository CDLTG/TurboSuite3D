using System.Collections.Generic;
using TurboSuite.Zones.Models;
using TurboSuite.Zones.Services;
using Xunit;

namespace TurboSuite.Tests.Zones
{
    /// <summary>Restoring the designer's saved LV-compartment choices onto a re-derived allocation (shared by
    /// the Control BOM and the Panel Schedule via ControlAllocationSource).</summary>
    public class SpecialDeviceRestoreTests
    {
        private static PanelAllocationResult Allocation(string name, int size)
        {
            var panel = new PanelResult
            {
                PanelName = name,
                SelectedPanelSize = size,
                SpecialCompartmentPanelSizes = new HashSet<int> { 0, 4, 8 },
                DualCompartmentPanelSizes = new HashSet<int> { 0 },
                SpecialDeviceOptions = new List<string> { "Empty", "Processor", "Digital I/O" },
                SelectedSpecialDevice = "Empty",
                SelectedSpecialDevice2 = "Empty",
            };
            var result = new PanelAllocationResult();
            var loc = new LocationResult { LocationNumber = 1 };
            loc.Panels.Add(panel);
            result.Locations.Add(loc);
            return result;
        }

        [Fact]
        public void SavedSelection_RestoresOntoItsPanel()
        {
            var a = Allocation("1-A", 8);
            SpecialDeviceRestore.Apply(a, new Dictionary<string, string> { { "1-A", "Processor" }, { "2-A", "Digital I/O" } });
            Assert.Equal("Processor", a.AllPanels[0].SelectedSpecialDevice);
        }

        [Fact]
        public void HashTwoKey_RestoresSecondLv21Compartment()
        {
            var a = Allocation("1-A", 0);
            SpecialDeviceRestore.Apply(a, new Dictionary<string, string> { { "1-A", "Processor" }, { "1-A#2", "Digital I/O" } });
            Assert.Equal("Processor", a.AllPanels[0].SelectedSpecialDevice);
            Assert.Equal("Digital I/O", a.AllPanels[0].SelectedSpecialDevice2);
        }

        [Fact]
        public void DeviceNotInOptions_Ignored()
        {
            var a = Allocation("1-A", 8);
            SpecialDeviceRestore.Apply(a, new Dictionary<string, string> { { "1-A", "Retired Device" } });
            Assert.Equal("Empty", a.AllPanels[0].SelectedSpecialDevice);
        }
    }
}
