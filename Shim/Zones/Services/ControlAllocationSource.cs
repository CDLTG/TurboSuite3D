#nullable disable
using System.Collections.Generic;
using Autodesk.Revit.DB;
using TurboSuite.Dali.Input;
using TurboSuite.Dali.Services;
using TurboSuite.Dmx.Services;
using TurboSuite.Zones.Models;

namespace TurboSuite.Zones.Services
{
    /// <summary>The panel breakdown re-derived from the saved TurboZones state, plus the inputs it was built
    /// from. Produced by <see cref="ControlAllocationSource.Build"/>.</summary>
    public sealed class ControlAllocationSnapshot
    {
        public List<ZonesCircuitData> Circuits { get; set; }
        public PanelSettings PanelSettings { get; set; }
        public BrandConfig Brand { get; set; }
        public string BrandName { get; set; }
        public List<ControlSubsystemDemand> SubsystemDemands { get; set; }
        public PanelAllocationResult Allocation { get; set; }
    }

    /// <summary>
    /// The one place the control panel breakdown's Revit inputs are read, so the TurboZones window, the
    /// TurboDocs Control BOM and the Panel Schedule cannot feed the allocator different inputs. Divergence
    /// here is not cosmetic: DALI modules count toward a location's panel count, which drives per-panel
    /// circuit slicing, which (with the 4T20 upgrade) decides which part each module is.
    /// </summary>
    public static class ControlAllocationSource
    {
        /// <summary>
        /// The control subsystems that report their own hardware (DMX, shades, DALI). A provider never
        /// throws; a subsystem that cannot solve returns a diagnostic instead of parts, which an issued
        /// document drops rather than prints. Add a provider here and every surface picks it up.
        /// </summary>
        public static List<ControlSubsystemDemand> CollectDemands(Document doc) =>
            new List<ControlSubsystemDemand>
            {
                new DmxDemandProvider(doc).GetDemand(),
                new ShadeDemandProvider(doc).GetDemand(),
                new DaliDemandProvider(doc).GetDemand()
            };

        /// <summary>
        /// The placed DALI DIN modules by location: the zone → module map the persisted TurboDALI loop
        /// assignments imply. They occupy panel slots, so they change panel counts.
        /// </summary>
        public static IReadOnlyDictionary<int, IReadOnlyList<DaliPanelModule>> LoadDaliModulesByZone(Document doc)
            => DaliPlacementMapper.Build(
                DaliStorageService.Load(doc).Loops,
                DaliDemandProvider.CountDaliLoadsByZone(doc, out _)).ByZone;

        /// <summary>
        /// Re-derives the panel breakdown exactly as the TurboZones Panel Breakdown does: saved settings,
        /// brand, subsystem demands, the DALI placement map, shade circuits, the Relay+0-10V flag, then the
        /// designer's LV-compartment choices restored.
        /// </summary>
        public static ControlAllocationSnapshot Build(Document doc)
        {
            var circuits = new ZonesCollectorService().GetCircuits(doc);

            var panelSettings = ZonesPanelSettingsStorageService.Load(doc);
            string brandName = panelSettings?.Brand ?? "Lutron";
            var brand = BrandConfig.Resolve(brandName, panelSettings?.UseDedicatedRelayModule ?? false);

            var subsystemDemands = CollectDemands(doc);
            var daliModulesByZone = LoadDaliModulesByZone(doc);

            // Shade circuits carry the per-output rows the shade schedule pages print, and drive the shade
            // panel count off the same PanelFills the BOM/visualizer use. Shade panels sit outside AllPanels
            // and the module math, so passing them never changes the lighting roll-up.
            var shadeCircuits = new ShadeCircuitCollectorService().GetShadeCircuits(doc);

            var (allocation, _) = PanelAllocationService.BuildPanelBreakdown(
                circuits, brand, panelSettings?.PanelSizeOverrides, subsystemDemands, daliModulesByZone,
                allowRelayZeroTenPacking: panelSettings?.AllowRelayZeroTenPacking ?? false,
                shadeCircuits: shadeCircuits);

            SpecialDeviceRestore.Apply(allocation,
                panelSettings?.SpecialDeviceSelections ?? new Dictionary<string, string>());

            return new ControlAllocationSnapshot
            {
                Circuits = circuits,
                PanelSettings = panelSettings,
                Brand = brand,
                BrandName = brandName,
                SubsystemDemands = subsystemDemands,
                Allocation = allocation
            };
        }
    }
}
