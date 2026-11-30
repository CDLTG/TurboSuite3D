#nullable disable
using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using TurboSuite.Docs.Models;
using TurboSuite.Zones.Models;
using TurboSuite.Zones.Services;

namespace TurboSuite.Docs.Services;

public static class PanelScheduleCollectorService
{
    public static PanelScheduleData Collect(Document doc)
    {
        // The same re-derivation the Control BOM and the TurboZones Panel Breakdown use, or the schedule
        // renders a different panel than the one the designer sized.
        var snapshot = ControlAllocationSource.Build(doc);

        // Lookup keyed by circuit number for load-name / wattage display. Overload flags never come from
        // here: they are the allocator's ModuleResult.Overloads (circuit numbers aren't guaranteed unique).
        var lookup = new Dictionary<string, ZonesCircuitData>(StringComparer.OrdinalIgnoreCase);
        foreach (var circuit in snapshot.Circuits)
        {
            lookup.TryAdd(circuit.CircuitNumber, circuit);
        }

        return new PanelScheduleData
        {
            Allocation = snapshot.Allocation,
            CircuitLookup = lookup,
            Brand = snapshot.Brand
        };
    }
}
