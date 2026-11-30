#nullable disable
using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using TurboSuite.Zones.Models;
using TurboSuite.Zones.Services;

namespace TurboSuite.Docs.Services;

public class BomData
{
    public List<BomLineItem> Items { get; set; } = new();
    public string BrandName { get; set; } = "";

    /// <summary>One line per amp overload in the allocation the BOM was built from
    /// (<see cref="OverloadReport"/>), for the "generate anyway?" prompt. Empty when every module is clean.</summary>
    public IReadOnlyList<string> Overloads { get; set; } = Array.Empty<string>();
}

public static class BomCollectorService
{
    public static BomData Collect(Document doc)
    {
        // The same re-derivation the Panel Schedule and the TurboZones Panel Breakdown use (DALI placement
        // included), so the issued BOM orders the panels and the 4T20/4T5 split the window shows.
        var snapshot = ControlAllocationSource.Build(doc);
        var allocation = snapshot.Allocation;
        if (allocation == null)
            return new BomData { BrandName = snapshot.BrandName };

        var collector = new ZonesCollectorService();
        var keypadCounts = collector.GetKeypadCounts(doc);
        var hybridRepeaters = collector.GetHybridRepeaters(doc);
        var clearConnectGateways = collector.GetClearConnectGateways(doc);
        var repeaterLocations = ControlsCircuitDemandProvider.CollectLocations(doc);

        // Same builder the TurboZones window uses, so the issued PDF and the live panel breakdown
        // cannot disagree about what to order. The audience is what differs: this is a purchasing
        // document, so no shortfall commentary and no zero-quantity lines.
        var items = ControlBomBuilder.Build(allocation.AllPanels, snapshot.Brand, new BomExtras
        {
            KeypadCount = keypadCounts.Regular,
            TwoGangKeypadCount = keypadCounts.TwoGang,
            WirelessDeviceCount = keypadCounts.WirelessDevices,
            KeypadTallies = keypadCounts.Tallies,
            HybridRepeaters = hybridRepeaters,
            ClearConnectGateways = clearConnectGateways,
            RepeaterLocations = repeaterLocations,
            OrphanToHost = snapshot.PanelSettings?.OrphanLocationAssignments,
            SubsystemDemands = snapshot.SubsystemDemands,
            Audience = BomAudience.IssuedDocument
        });

        return new BomData
        {
            Items = items,
            BrandName = snapshot.BrandName,
            Overloads = OverloadReport.Build(allocation)
        };
    }
}
