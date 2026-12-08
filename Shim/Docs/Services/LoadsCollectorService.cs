using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using TurboSuite.Docs.Models;
using TurboSuite.Shared.Helpers;
using TurboSuite.Shared.Services;

namespace TurboSuite.Docs.Services;

public static class LoadsCollectorService
{
    public static List<LoadsCircuitModel> Collect(Document doc)
    {
        var results = new List<LoadsCircuitModel>();

        var circuits = new FilteredElementCollector(doc)
            .OfClass(typeof(ElectricalSystem))
            .OfCategory(BuiltInCategory.OST_ElectricalCircuit)
            .Cast<ElectricalSystem>();

        // Room resolution for the By-Room export — the same resolver TurboZones/TurboNumber use,
        // so the three agree on room names (ZonesCollectorService:31-35). Built once outside the
        // loop; the Space lookup caches its per-level boundary walk.
        var regionFallback = new RegionRoomLookupService(doc);
        var roomCache = new SpaceRoomFinderService.SpaceLookupCache(doc, regionFallback);
        var roomOverrides = RoomOverrideStorageService.Load(doc);

        foreach (var circuit in circuits)
        {
            try
            {
                string circuitNumber = ParameterHelper.GetCircuitNumber(circuit);
                if (string.IsNullOrWhiteSpace(circuitNumber)) continue;
                if (circuitNumber.Contains("Feed Through Lugs", StringComparison.OrdinalIgnoreCase)) continue;

                // Shade circuits are modeled only to carry a control circuit + BOM — they are not a
                // designed electrical load and have no accurate wattage, so they don't belong on the
                // Zone Schedule. They remain on the Panel Schedule, where every breaker is listed.
                // Same drop TurboZones' lighting collector makes (ZonesCollectorService).
                if (ShadeCircuitClassifier.IsShadeCircuit(circuit)) continue;

                // Controls circuits (wireless keypad → hybrid repeater, from TurboWire) carry no
                // lighting load — their members are Lighting Devices, not fixtures — so they would
                // land as zero-load phantom rows. Owned by the control subsystem, off the Load
                // Schedule, same as the shade drop above.
                if (circuit.SystemType == ElectricalSystemType.Controls) continue;

                var fixtureGroups = new List<LoadsFixtureGroup>();
                var emergencyFixtureGroups = new List<LoadsFixtureGroup>();
                var driverSwitchIds = new List<string>();
                var fixtureProtocols = new List<string>();
                // First load-fixture on the circuit (Lighting/Electrical Fixtures only, never a
                // driver Device) — the anchor for room resolution, matching GetFixturesOnCircuit.
                FamilyInstance? firstFixture = null;
                // Emergency sub-row: counted over the same load fixtures (Type Mark or not).
                int loadFixtureCount = 0;
                int emergencyFixtureCount = 0;

                if (circuit.Elements != null)
                {
                    var fixtureData = new List<(string TypeMark, double LinearLength, bool Emergency)>();

                    foreach (Element el in circuit.Elements)
                    {
                        if (el is not FamilyInstance fi) continue;

                        // Collect fixture TypeMark/LinearLength from Lighting Fixtures and Electrical Fixtures
                        if (fi.Category?.BuiltInCategory is BuiltInCategory.OST_LightingFixtures
                            or BuiltInCategory.OST_ElectricalFixtures)
                        {
                            firstFixture ??= fi;

                            loadFixtureCount++;
                            bool isEmergency = ParameterHelper.IsEmergency(fi);
                            if (isEmergency)
                                emergencyFixtureCount++;

                            // Collected off every fixture, not just the TypeMark-bearing ones —
                            // the "Dimming" column describes the circuit, so an untagged fixture
                            // still gets a say in what protocol it runs.
                            fixtureProtocols.Add(ParameterHelper.GetDimmingProtocol(fi));

                            string typeMark = ParameterHelper.GetTypeMark(fi);
                            if (!string.IsNullOrWhiteSpace(typeMark))
                            {
                                double linearLength = ParameterHelper.GetLinearLength(fi);
                                fixtureData.Add((typeMark, linearLength, isEmergency));
                            }
                        }

                        // Collect Switch IDs from Lighting Devices (remote power supplies)
                        if (fi.Category?.BuiltInCategory == BuiltInCategory.OST_LightingDevices)
                        {
                            string switchId = ParameterHelper.GetSwitchID(fi);
                            if (!string.IsNullOrWhiteSpace(switchId))
                                driverSwitchIds.Add(switchId);
                        }
                    }

                    fixtureGroups = GroupByTypeMark(fixtureData.Select(f => (f.TypeMark, f.LinearLength)));
                    // The emergency sub-row's Fixtures column: only the emergency fixtures' types.
                    emergencyFixtureGroups = GroupByTypeMark(fixtureData
                        .Where(f => f.Emergency)
                        .Select(f => (f.TypeMark, f.LinearLength)));
                }

                // Resolve room: first fixture's Space (→ 2D region), with a persisted per-circuit
                // override taking priority — the order TurboZones/TurboNumber use.
                string roomName = firstFixture != null ? (roomCache.FindRoomName(firstFixture) ?? "") : "";
                if (roomOverrides.TryGetValue(circuit.UniqueId, out var roomOverride)
                    && !string.IsNullOrWhiteSpace(roomOverride))
                    roomName = roomOverride;

                results.Add(new LoadsCircuitModel
                {
                    CircuitNumber = circuitNumber,
                    LoadName = ParameterHelper.GetLoadName(circuit),
                    RoomName = roomName,
                    DimmingProtocol = LoadsDimmingResolver.ResolveDisplay(fixtureProtocols),
                    ApparentLoadVA = ParameterHelper.GetApparentLoad(circuit),
                    FixtureGroups = fixtureGroups,
                    DriverSwitchIDs = driverSwitchIds,
                    HasEmergencySubZone = LoadsEmergencySubZones.Applies(emergencyFixtureCount, loadFixtureCount),
                    EmergencyFixtureGroups = emergencyFixtureGroups
                });
            }
            catch
            {
                continue;
            }
        }

        results.Sort((a, b) => NaturalStringComparer.OrdinalIgnoreCase.Compare(a.CircuitNumber, b.CircuitNumber));
        return results;
    }

    private static List<LoadsFixtureGroup> GroupByTypeMark(IEnumerable<(string TypeMark, double LinearLength)> fixtures) =>
        fixtures
            .GroupBy(f => f.TypeMark, TypeMarkText.Comparer)
            .Select(g => new LoadsFixtureGroup
            {
                TypeMark = TypeMarkText.DisplaySpelling(g.Select(f => f.TypeMark)),
                IsLinear = g.Any(f => f.LinearLength > 0),
                Quantity = g.Count(),
                TotalLinearLengthFeet = g.Sum(f => f.LinearLength)
            })
            .OrderBy(g => g.TypeMark, StringComparer.OrdinalIgnoreCase)
            .ToList();
}
