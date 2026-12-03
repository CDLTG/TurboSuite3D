#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using TurboSuite.Dali;
using TurboSuite.Shared.Helpers;
using TurboSuite.Zones.Models;

namespace TurboSuite.Zones.Services
{
    public static class PanelAllocationService
    {
        private const double SparePercentage = 0.05;

        // Module ordering inside panels: Relay first, then 0-10V, then ELV
        public static readonly string[] ModuleTypeOrder = { "Relay", "0-10V", "ELV" };

        // The two dimming-type keys that Relay+0-10V packing may fold together. The merged pool keeps the
        // 0-10V key so part number, amp limits, BOM rank, and tile color are all unchanged.
        private const string RelayType = "Relay";
        private const string ZeroTenType = "0-10V";

        // The module's DimmingType label for a placed DALI DIN module. Not in ModuleTypeOrder (DALI modules
        // are injected after the circuit-driven distribution, so they need no place in that ordering), and
        // never rolled up into the BOM — see OrderedBySubsystem.
        private const string DaliDimmingType = "DALI";

        private static readonly IReadOnlyDictionary<int, IReadOnlyList<DaliPanelModule>> EmptyDaliMap =
            new Dictionary<int, IReadOnlyList<DaliPanelModule>>();

        /// <summary>
        /// The subsystems that accounted for themselves — reported parts, or a reason they could not.
        ///
        /// Either counts as "spoke": a subsystem with a diagnostic is already telling the user what to
        /// fix, so re-listing its circuits would be the same complaint twice. Silence is the only
        /// answer that leaves nobody informed, and it is the one this set is here to catch.
        /// </summary>
        private static HashSet<string> AccountedSubsystems(
            IReadOnlyList<ControlSubsystemDemand> demands)
        {
            var accounted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (demands == null) return accounted;

            foreach (var demand in demands)
            {
                if (demand == null) continue;
                if (demand.Parts.Count > 0 || demand.HasDiagnostic)
                    accounted.Add(demand.Subsystem);
            }
            return accounted;
        }

        /// <summary>
        /// Groups circuits by location (the number in a "1-A" panel name), recommends the minimum number of
        /// real panels per zone, and distributes modules across them.
        /// Circuits on "DUMMY" panels are excluded. Circuits without a panel are unassigned.
        /// </summary>
        /// <param name="subsystemDemands">
        /// What the control subsystems reported, so a subsystem-owned circuit can be silenced only when
        /// its subsystem actually accounted for it. Null means nothing reported — every such circuit
        /// then surfaces, which is the safe direction.
        /// </param>
        /// <param name="daliModulesByZone">
        /// DALI DIN modules to place, keyed by the location the designer assigned each loop to (the tab's
        /// required assignment). Each entry is a slot-occupying, bus-labeled module appended after the
        /// dimming modules in that zone's panels; it counts toward panel capacity and the panel-count
        /// recommendation, but is ordered and link-budgeted by the job-wide DALI demand, not here (so it is
        /// tagged <see cref="ModuleResult.OrderedBySubsystem"/>). Null/empty ⇒ the circuit path is
        /// untouched — a zone appears only if it has dimming circuits, exactly as before.
        /// </param>
        public static (PanelAllocationResult Result, List<ZonesCircuitData> Unassigned) BuildPanelBreakdown(
            List<ZonesCircuitData> circuits,
            BrandConfig brand,
            Dictionary<string, int> panelSizeOverrides = null,
            IReadOnlyList<ControlSubsystemDemand> subsystemDemands = null,
            IReadOnlyDictionary<int, IReadOnlyList<DaliPanelModule>> daliModulesByZone = null,
            bool allowRelayZeroTenPacking = false,
            IReadOnlyList<ShadeLocationTally> shadeLocations = null,
            IReadOnlyList<ZonesCircuitData> shadeCircuits = null)
        {
            var unassigned = new List<ZonesCircuitData>();
            var accountedSubsystems = AccountedSubsystems(subsystemDemands);

            // Shade panels recommended per location, keyed by the same location number the lighting groups by
            // (SHADE 1 → 1, exactly as ZONE 1 → 1). Each value is the per-panel fill list from ShadeSolver, so
            // the tiles drawn here total exactly what the BOM orders. Shades merge into the matching lighting
            // location; a shade number with no lighting spawns its own (pure-shade) location below.
            //
            // Two inputs, one fill computation. The visualizer path passes tallies (counts only) and draws
            // count tiles; the schedule path passes the shade CIRCUITS and prints a row per output. When
            // circuits are supplied the fills derive from the row counts, so rows == tiles == BOM by
            // construction; a shade not on a shade panel can't be placed and surfaces as a shade BOM warning
            // (ShadeSolver), never a phantom "(unassigned)" column here.
            var shadeFillsByZone = new Dictionary<int, IReadOnlyList<int>>();
            var shadeRowsByZone = new Dictionary<int, List<ShadeOutputRow>>();
            if (shadeCircuits != null)
            {
                foreach (var c in shadeCircuits)
                {
                    if (c == null) continue;
                    int z = ParseLocationNumber(c.PanelName);
                    if (z <= 0) continue;
                    if (!shadeRowsByZone.TryGetValue(z, out var list))
                        shadeRowsByZone[z] = list = new List<ShadeOutputRow>();
                    list.Add(new ShadeOutputRow
                    {
                        LoadName = !string.IsNullOrWhiteSpace(c.UpdatedLoadName)
                            ? c.UpdatedLoadName
                            : (c.CurrentLoadName ?? string.Empty),
                        CircuitNumber = c.CircuitNumber ?? string.Empty
                    });
                }
                foreach (var kv in shadeRowsByZone)
                {
                    kv.Value.Sort((a, b) =>
                        NaturalStringComparer.OrdinalIgnoreCase.Compare(a.CircuitNumber, b.CircuitNumber));
                    shadeFillsByZone[kv.Key] = ShadeSolver.PanelFills(kv.Value.Count);
                }
            }
            else
            {
                foreach (var loc in shadeLocations ?? Array.Empty<ShadeLocationTally>())
                {
                    if (loc == null || loc.ShadeCount <= 0) continue;
                    int z = ParseLocationNumber(loc.LocationName);
                    if (z <= 0) continue;
                    var fills = ShadeSolver.PanelFills(loc.ShadeCount);
                    shadeFillsByZone[z] = shadeFillsByZone.TryGetValue(z, out var existing)
                        ? existing.Concat(fills).ToList()
                        : fills;
                }
            }

            // Relay+0-10V packing is only physically valid when both dimming types resolve to the SAME
            // module part number — true for Lutron non-dedicated (both LQSE-4T5), false for the dedicated
            // relay module (LQSE-4S8) and for Crestron (its relay module differs). So the flag is silently
            // ignored where the modules differ: the UI greys the toggle out, and this precondition makes
            // the engine correct regardless of what it's handed.
            bool mergeRelayZeroTen = allowRelayZeroTenPacking
                && string.Equals(brand.GetModulePartNumber(RelayType), brand.GetModulePartNumber(ZeroTenType),
                                 StringComparison.OrdinalIgnoreCase);

            // DALI placement map, normalized: drop empty lists so a zone with no placed modules never
            // conjures a spurious empty panel.
            var daliByZone = (daliModulesByZone ?? EmptyDaliMap)
                .Where(kv => kv.Value != null && kv.Value.Count > 0)
                .ToDictionary(kv => kv.Key, kv => kv.Value);

            // Group circuits by zone number, filtering out DUMMY and unassigned
            var circuitsByZone = new Dictionary<int, List<ZonesCircuitData>>();
            foreach (var circuit in circuits)
            {
                // Deliberately module-less (WIFI / CCX wireless). Checked before the panel gates
                // because such a circuit often has no zone panel either, and warning about that would
                // be noise. Same silence the switch-wired exclusion below gets.
                if (circuit.DimmingOutcome == DimmingResolveOutcome.NoModuleByDesign)
                    continue;

                // Owned by a subsystem that counts its own hardware (DMX → TurboDMX, DALI → TurboDALI) —
                // silenced only if that subsystem actually said something. If it reported neither parts
                // nor a reason, it accounted for none of this circuit's fixtures, and nothing anywhere
                // would mention them. Better in the Unassigned list, where they were before subsystems
                // existed, than nowhere.
                if (circuit.DimmingOutcome == DimmingResolveOutcome.HandledBySubsystem
                    && accountedSubsystems.Contains(circuit.DimmingSubsystem ?? ""))
                    continue;

                if (string.IsNullOrWhiteSpace(circuit.PanelName))
                {
                    // Switch-wired circuits are legitimately unpaneled — only warn for truly unassigned
                    if (!circuit.IsWiredToSwitch)
                        unassigned.Add(circuit);
                    continue;
                }

                // Skip DUMMY panel
                if (string.Equals(circuit.PanelName, "DUMMY", StringComparison.OrdinalIgnoreCase))
                    continue;

                int zone = ParseLocationNumber(circuit.PanelName);
                if (zone == 0)
                {
                    unassigned.Add(circuit);
                    continue;
                }

                // The circuit wants a panel but has no module to sit on: DALI (not modeled yet), a
                // blank/off-vocabulary protocol (an authoring gap), or a subsystem-owned circuit its
                // subsystem never saw. Surface it in the Unassigned list rather than let it become a
                // phantom BOM part.
                if (circuit.DimmingOutcome != DimmingResolveOutcome.Allocatable)
                {
                    unassigned.Add(circuit);
                    continue;
                }

                if (!circuitsByZone.ContainsKey(zone))
                    circuitsByZone[zone] = new List<ZonesCircuitData>();
                circuitsByZone[zone].Add(circuit);
            }

            var result = new PanelAllocationResult();

            // The zones to build = those with dimming circuits ∪ those the designer assigned DALI loops to
            // ∪ those with recommended shade panels. The union lets a DALI-only or shade-only zone (no dimming
            // circuits) get a location column at all.
            var allZones = new SortedSet<int>(circuitsByZone.Keys);
            allZones.UnionWith(daliByZone.Keys);
            allZones.UnionWith(shadeFillsByZone.Keys);

            foreach (var zone in allZones)
            {
                var zoneCircuits = circuitsByZone.TryGetValue(zone, out var zc)
                    ? zc : new List<ZonesCircuitData>();
                var zoneDali = daliByZone.TryGetValue(zone, out var zd)
                    ? zd : (IReadOnlyList<DaliPanelModule>)Array.Empty<DaliPanelModule>();

                // Group all circuits in this zone by dimming type
                var circuitsByType = zoneCircuits
                    .GroupBy(c => c.DimmingType, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.OrderBy(c => c.CircuitNumber, NaturalStringComparer.OrdinalIgnoreCase).ToList(), StringComparer.OrdinalIgnoreCase);

                // Fold the Relay bucket into the 0-10V bucket as one packing pool, protocol-clustered
                // (all relay circuits, then all 0-10V). The sequential packer then yields pure-relay
                // modules, a single seam module at the boundary, then pure-0-10V modules — filling the
                // spare slots the split used to waste. Under amp pressure the FFD fallback may reshuffle
                // which circuits share a module (accepted: max packing is the point), but the display is
                // re-sorted relay-first in DistributeModulesAcrossPanels so it still reads as a gradient.
                if (mergeRelayZeroTen && circuitsByType.TryGetValue(RelayType, out var relayPool))
                {
                    circuitsByType.TryGetValue(ZeroTenType, out var zeroTenPool);
                    var merged = new List<ZonesCircuitData>(relayPool);
                    if (zeroTenPool != null) merged.AddRange(zeroTenPool);
                    circuitsByType.Remove(RelayType);
                    circuitsByType[ZeroTenType] = merged;
                }

                // Calculate modules needed per dimming type
                var moduleCountByType = new Dictionary<string, int>();
                foreach (var kvp in circuitsByType)
                {
                    int moduleCap = brand.GetModuleCapacity(kvp.Key);
                    int modules = CalculateModuleCount(kvp.Value.Count, moduleCap);
                    var ampLimits = brand.GetAmpLimitsForDimmingType(kvp.Key);
                    if (ampLimits != null)
                    {
                        int ampBased = SimulateFfdModuleCount(kvp.Value, moduleCap, ampLimits);
                        modules = Math.Max(modules, ampBased);
                    }
                    moduleCountByType[kvp.Key] = modules;
                }

                // DALI modules occupy a panel slot each, so they count toward the panel-count
                // recommendation exactly like a dimming module (their slot footprint is identical).
                int zoneTotalModules = moduleCountByType.Values.Sum() + zoneDali.Count;

                // Determine default panel size and recommended panel count. A zone present ONLY because it has
                // shade panels (no dimming circuits, no DALI) gets zero lighting panels — its shades stand
                // alone in their own column — rather than a phantom empty 1-A dimmer panel.
                bool hasLightingWork = zoneCircuits.Count > 0 || zoneDali.Count > 0;
                int defaultSize = brand.DefaultPanelSize;
                int panelCount;
                if (!hasLightingWork)
                    panelCount = 0;
                else
                    panelCount = zoneTotalModules == 0
                        ? 1
                        : Math.Max((int)Math.Ceiling((double)zoneTotalModules / defaultSize), 1);

                // Generate recommended panel names and apply size overrides
                var panelSizes = new List<(string Name, int Size)>();
                for (int i = 0; i < panelCount; i++)
                {
                    string name = RecommendedPanelName(zone, i);
                    int size = defaultSize;
                    if (panelSizeOverrides != null && panelSizeOverrides.TryGetValue(name, out int overrideSize))
                        size = overrideSize;
                    panelSizes.Add((name, size));
                }

                // Check if overrides require adding/removing panels
                int totalCapacity = panelSizes.Sum(p => p.Size);
                while (totalCapacity < zoneTotalModules)
                {
                    // Add another panel at default size
                    string name = RecommendedPanelName(zone, panelSizes.Count);
                    int size = defaultSize;
                    if (panelSizeOverrides != null && panelSizeOverrides.TryGetValue(name, out int overrideSize))
                        size = overrideSize;
                    panelSizes.Add((name, size));
                    totalCapacity += size;
                }

                // Remove trailing empty panels (but keep at least 1)
                while (panelSizes.Count > 1)
                {
                    int withoutLast = panelSizes.Take(panelSizes.Count - 1).Sum(p => p.Size);
                    if (withoutLast >= zoneTotalModules)
                        panelSizes.RemoveAt(panelSizes.Count - 1);
                    else
                        break;
                }

                // Build PanelResults and distribute modules across panels
                var locationResult = new LocationResult
                {
                    LocationNumber = zone
                };

                var panelResults = new List<PanelResult>();
                foreach (var (name, size) in panelSizes)
                {
                    var panelResult = new PanelResult
                    {
                        PanelName = name,
                        SelectedPanelSize = size,
                        SpecialCompartmentPanelSizes = brand.SpecialCompartmentPanelSizes,
                        DualCompartmentPanelSizes = brand.DualCompartmentPanelSizes,
                        AvailablePanelSizes = brand.PanelSizes.OrderBy(s => s)
                            .Select(s => new PanelSizeOption
                            {
                                Size = s,
                                DisplayName = brand.GetPanelDisplayName(s)
                            }).ToList()
                    };

                    // Set up special device options if applicable
                    if (panelResult.HasSpecialCompartment && brand.SpecialDevices != null)
                    {
                        panelResult.SpecialDeviceOptions = new List<string> { "Empty" };
                        panelResult.SpecialDeviceOptions.AddRange(brand.SpecialDevices.Keys);
                        panelResult.SpecialDevicePartNumbers = brand.SpecialDevices;
                        panelResult.SelectedSpecialDevice = "Empty";
                        if (panelResult.HasDualSpecialCompartment)
                            panelResult.SelectedSpecialDevice2 = "Empty";
                    }

                    panelResults.Add(panelResult);
                }

                // Distribute modules across panels evenly
                DistributeModulesAcrossPanels(panelResults, circuitsByType, moduleCountByType, brand, mergeRelayZeroTen);

                // Then drop the zone's DALI modules into the slots the sizing above already reserved for
                // them — appended after the dimming modules, so they read last in each panel.
                PlaceDaliModules(panelResults, zoneDali);

                foreach (var panel in panelResults)
                {
                    locationResult.Panels.Add(panel);
                    locationResult.TotalModules += panel.TotalModuleCount;
                }

                // Append this location's recommended shade panels, continuing the letter run after the
                // lighting panels (…1-C lighting, then 1-D, 1-E shades). They carry a shade fill, not modules,
                // and stay out of the location's module/overcapacity math (their own ShadePanels list).
                if (shadeFillsByZone.TryGetValue(zone, out var shadeFills))
                {
                    // Per-output rows for this zone (schedule path), in circuit order — distributed across
                    // the fills in the same front-loaded order the fills were derived from, so panel 1-D
                    // takes the first fills[0] outputs, 1-E the next, and so on. Empty on the visualizer path.
                    shadeRowsByZone.TryGetValue(zone, out var zoneRows);
                    int rowCursor = 0;

                    for (int i = 0; i < shadeFills.Count; i++)
                    {
                        var shadePanel = new ShadePanelResult
                        {
                            LocationNumber = zone,
                            PanelName = RecommendedPanelName(zone, locationResult.Panels.Count + i),
                            ShadeCount = shadeFills[i],
                            Capacity = ShadeSolver.ShadesPerPanel
                        };

                        if (zoneRows != null)
                        {
                            for (int k = 0; k < shadeFills[i] && rowCursor < zoneRows.Count; k++)
                                shadePanel.Outputs.Add(zoneRows[rowCursor++]);
                        }

                        locationResult.ShadePanels.Add(shadePanel);
                    }
                }

                result.Locations.Add(locationResult);
            }

            return (result, unassigned);
        }

        /// <summary>
        /// Appends the zone's DALI modules into the panels' remaining slots, panel by panel in order (fill
        /// A, then B, …). The panel sizing already reserved room for them (they were in
        /// <c>zoneTotalModules</c>), so they fit; the trailing fallback only guards a rounding edge.
        ///
        /// Each is a display-only, slot-occupying <see cref="ModuleResult"/>: labeled by its loop (not
        /// circuits), no amp math (a DALI bus draws 0 A on the dimming panel), and tagged
        /// <see cref="ModuleResult.OrderedBySubsystem"/> so the BOM roll-up and the link budget skip it —
        /// it is ordered and link-budgeted by the job-wide DALI demand instead.
        /// </summary>
        private static void PlaceDaliModules(List<PanelResult> panels, IReadOnlyList<DaliPanelModule> daliModules)
        {
            if (panels.Count == 0 || daliModules == null || daliModules.Count == 0) return;

            int idx = 0;
            foreach (var panel in panels)
            {
                while (idx < daliModules.Count && panel.Modules.Count < panel.PanelCapacity)
                    panel.Modules.Add(MakeDaliModule(daliModules[idx++]));
            }
            // Rounding guard: anything that didn't fit (shouldn't, given the sizing) lands on the last panel
            // rather than being silently dropped — an over-capacity panel is visible; a missing module isn't.
            while (idx < daliModules.Count)
                panels[panels.Count - 1].Modules.Add(MakeDaliModule(daliModules[idx++]));
        }

        private static ModuleResult MakeDaliModule(DaliPanelModule dali) => new ModuleResult
        {
            DimmingType = DaliDimmingType,
            PartNumber = DaliSolver.ModulePartNumber,   // colors the slot (purple) + names it in the tooltip
            // The bus load cap is the display denominator (33 / 64). Slot occupancy is by module *count*
            // (see PlaceDaliModules), so this never inflates panel capacity; amp/BOM/link paths all skip an
            // OrderedBySubsystem module, so a 64 here is display-only.
            ModuleCapacity = DaliSolver.MaxLoadsPerBus,
            UsedSlotsOverride = dali.LoadCount,          // show loads on the bus, not the loop count (1)
            IsOverloaded = dali.LoadCount > DaliSolver.MaxLoadsPerBus,   // > one bus ⇒ red, mirrors the tab warning
            OrderedBySubsystem = true,          // ordered + link-budgeted by the job-wide DALI demand
            CircuitNumbers = { dali.LoopName }, // the slot is labeled by its loop, not circuits
        };

        /// <summary>
        /// Distributes modules of each dimming type evenly across the given panels,
        /// respecting each panel's capacity.
        /// </summary>
        private static void DistributeModulesAcrossPanels(
            List<PanelResult> panels,
            Dictionary<string, List<ZonesCircuitData>> circuitsByType,
            Dictionary<string, int> moduleCountByType,
            BrandConfig brand,
            bool mergeRelayZeroTen = false)
        {
            if (panels.Count == 0) return;

            // Track remaining capacity per panel
            var remainingCapacity = panels.ToDictionary(p => p, p => p.PanelCapacity);

            // Allocate module slots per panel per type
            var allocation = panels.ToDictionary(p => p, _ => new Dictionary<string, int>());

            var orderedTypes = GetOrderedTypes(circuitsByType.Keys).ToList();

            foreach (var type in orderedTypes)
            {
                if (!moduleCountByType.TryGetValue(type, out int totalModulesForType) || totalModulesForType == 0)
                    continue;

                int remaining = totalModulesForType;

                // Spread evenly: assign proportionally based on remaining capacity
                int totalRemaining = remainingCapacity.Values.Sum();
                if (totalRemaining == 0) break;

                foreach (var panel in panels)
                {
                    if (remaining <= 0) break;

                    int cap = remainingCapacity[panel];
                    if (cap <= 0) continue;

                    // Proportional share, at least 1 if there's remaining to assign
                    int share = (int)Math.Ceiling((double)remaining * cap / totalRemaining);
                    share = Math.Min(share, Math.Min(remaining, cap));

                    allocation[panel][type] = share;
                    remainingCapacity[panel] -= share;
                    remaining -= share;
                    totalRemaining -= cap;
                }

                // If any remaining (due to rounding), assign to first panel with capacity
                if (remaining > 0)
                {
                    foreach (var panel in panels)
                    {
                        if (remaining <= 0) break;
                        int cap = remainingCapacity[panel];
                        int give = Math.Min(remaining, cap);
                        if (give > 0)
                        {
                            allocation[panel][type] = allocation[panel].GetValueOrDefault(type) + give;
                            remainingCapacity[panel] -= give;
                            remaining -= give;
                        }
                    }
                }
            }

            // Build modules for each panel using its allocated counts.
            // Track how many circuits of each type have been assigned to previous panels
            // so each panel gets the next slice of that type's circuit list.
            var circuitOffsetByType = new Dictionary<string, int>();

            foreach (var panel in panels)
            {
                var panelAlloc = allocation[panel];

                foreach (var type in orderedTypes)
                {
                    if (!panelAlloc.TryGetValue(type, out int moduleCount) || moduleCount == 0)
                        continue;

                    if (!circuitsByType.TryGetValue(type, out var typeCircuits))
                        continue;

                    int moduleCapacity = brand.GetModuleCapacity(type);
                    int offset = circuitOffsetByType.GetValueOrDefault(type);

                    // Calculate how many circuits go on this panel's modules for this type
                    int totalModulesForType = moduleCountByType[type];
                    int totalCircuitsForType = typeCircuits.Count;

                    // Proportional circuit share for this panel
                    int circuitsForPanel = (int)Math.Ceiling((double)totalCircuitsForType * moduleCount / totalModulesForType);
                    circuitsForPanel = Math.Min(circuitsForPanel, moduleCount * moduleCapacity);
                    circuitsForPanel = Math.Min(circuitsForPanel, totalCircuitsForType - offset);

                    var panelCircuits = typeCircuits.Skip(offset).Take(circuitsForPanel).ToList();
                    circuitOffsetByType[type] = offset + panelCircuits.Count;

                    var modules = BuildModules(type, panelCircuits, moduleCount, moduleCapacity, brand);

                    // The merged Relay+0-10V pool lives under the 0-10V key. Mark its modules so the tile
                    // labels itself from its actual slot module types (not the "0-10V" sort key), and re-sort
                    // relay-heavy first so the panel reads pure-relay → mixed → pure-0-10V even when the
                    // amp-aware FFD fallback scrambled the packing. Only the merged bucket is touched — an
                    // ELV module keeps its "ELV" label (an MLV slot still reads "ELV", not "MLV").
                    if (mergeRelayZeroTen && string.Equals(type, ZeroTenType, StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var mod in modules) mod.LabelFromSlotModuleTypes = true;
                        modules = OrderMergedModulesRelayFirst(modules);
                    }

                    panel.Modules.AddRange(modules);
                }
            }
        }

        /// <summary>
        /// Orders a merged Relay+0-10V pool's modules relay-heavy first (pure-relay → mixes → pure-0-10V,
        /// empties last), so the panel presents as a clean gradient even after the amp-aware FFD fallback
        /// scrambled which circuits share a module. <see cref="Enumerable.OrderByDescending{T,TKey}"/> is
        /// stable, so a run of equally-relay modules keeps its built (circuit-number) order.
        /// </summary>
        private static List<ModuleResult> OrderMergedModulesRelayFirst(List<ModuleResult> modules)
            => modules.OrderByDescending(RelaySlotCount).ToList();

        private static int RelaySlotCount(ModuleResult module)
            => module.SlotModuleTypes.Count(p =>
                !string.IsNullOrWhiteSpace(p) && p.IndexOf("RELAY", StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>The distinct, valid location numbers present across these circuits' panels — the roster
        /// TurboDALI offers when the designer assigns a loop to a location. Reuses the same
        /// <see cref="ParseLocationNumber"/> the allocator groups by, so an assignable location is exactly a
        /// location the breakdown can place a panel in. DUMMY and unparseable panels are excluded.</summary>
        public static IReadOnlyList<int> DiscoverPanelLocations(IEnumerable<ZonesCircuitData> circuits)
        {
            var locations = new SortedSet<int>();
            foreach (var c in circuits ?? Enumerable.Empty<ZonesCircuitData>())
            {
                if (string.IsNullOrWhiteSpace(c.PanelName)) continue;
                if (string.Equals(c.PanelName, "DUMMY", StringComparison.OrdinalIgnoreCase)) continue;
                int location = ParseLocationNumber(c.PanelName);
                if (location > 0) locations.Add(location);
            }
            return locations.ToList();
        }

        /// <summary>
        /// The recommended name of a location's <paramref name="index"/>-th panel (0 → "{location}-A").
        /// Lighting panels take the first letters and shade panels continue the run. Shared with
        /// <see cref="ControlLinkPacker"/> so the one-line labels shade panels exactly as the breakdown does.
        /// </summary>
        public static string RecommendedPanelName(int location, int index)
            => $"{location}-{(char)('A' + index)}";

        /// <summary>
        /// Parses the location number from a circuit's panel name.
        /// The convention is "{Location}-{Panel ID}" (e.g. "1-A", "2-D") — the number before the
        /// first dash is the location, so every panel in a location (real or dummy, lighting or shade)
        /// resolves to it. The older "ZONE N" / "SHADE N" forms (case-insensitive) are still accepted.
        /// Returns 0 if the panel name matches none of these.
        /// </summary>
        /// <remarks>Public so the shim's <c>ControlsCircuitDemandProvider</c> can parse a repeater's
        /// location the same way the allocator and the packer do — one parse, no drift.</remarks>
        public static int ParseLocationNumber(string panelName)
        {
            if (string.IsNullOrEmpty(panelName))
                return 0;

            // Older "ZONE N" form (case-insensitive), still accepted.
            if (panelName.StartsWith("ZONE ", StringComparison.OrdinalIgnoreCase))
            {
                string numPart = panelName.Substring(5).Trim();
                if (int.TryParse(numPart, out int zoneNum))
                    return zoneNum;
            }

            // Older "SHADE N" form — shade locations share the location number space (SHADE 1 =
            // Location 1), so a shade panel merges into the matching lighting location. Under the
            // "{Location}-{Panel ID}" convention a shade panel is just the trailing letter (e.g. "2-D")
            // and resolves via the dash path below like any other panel.
            if (panelName.StartsWith("SHADE ", StringComparison.OrdinalIgnoreCase))
            {
                string numPart = panelName.Substring(6).Trim();
                if (int.TryParse(numPart, out int shadeNum))
                    return shadeNum;
            }

            // "{Location}-{Panel ID}" format (e.g. "1-A", "2-D") — the current naming convention.
            int dashIndex = panelName.IndexOf('-');
            if (dashIndex > 0 && int.TryParse(panelName.Substring(0, dashIndex), out int locNum))
                return locNum;

            return 0;
        }

        internal static int CalculateModuleCount(int circuitCount, int moduleCapacity)
        {
            if (circuitCount == 0) return 0;

            int requiredCapacity = (int)Math.Ceiling(circuitCount * (1.0 + SparePercentage));
            int modules = (int)Math.Ceiling((double)requiredCapacity / moduleCapacity);

            // Don't create a completely empty module
            if ((modules - 1) * moduleCapacity >= circuitCount)
                modules--;

            return Math.Max(modules, 1);
        }

        internal static List<ModuleResult> BuildModules(
            string dimmingType,
            List<ZonesCircuitData> circuits,
            int moduleCount,
            int moduleCapacity,
            BrandConfig brand)
        {
            var limits = brand.GetAmpLimitsForDimmingType(dimmingType);
            if (limits != null)
                return BuildModulesAmpAware(dimmingType, circuits, moduleCount, moduleCapacity, brand, limits);

            return BuildModulesCountBased(dimmingType, circuits, moduleCount, moduleCapacity, brand);
        }

        private static List<ModuleResult> BuildModulesCountBased(
            string dimmingType,
            List<ZonesCircuitData> circuits,
            int moduleCount,
            int moduleCapacity,
            BrandConfig brand)
        {
            var modules = new List<ModuleResult>();
            int circuitIdx = 0;

            for (int m = 0; m < moduleCount; m++)
            {
                var module = new ModuleResult
                {
                    DimmingType = dimmingType,
                    PartNumber = brand.GetModulePartNumber(dimmingType),
                    ModuleCapacity = moduleCapacity
                };

                int remainingModules = moduleCount - m;
                int remainingCircuits = circuits.Count - circuitIdx;
                int circuitsForThisModule = (int)Math.Ceiling((double)remainingCircuits / remainingModules);
                circuitsForThisModule = Math.Min(circuitsForThisModule, moduleCapacity);

                for (int c = 0; c < circuitsForThisModule && circuitIdx < circuits.Count; c++)
                {
                    module.CircuitNumbers.Add(circuits[circuitIdx].CircuitNumber);
                    module.SlotProtocols.Add(circuits[circuitIdx].DimmingProtocolDisplay);
                    module.SlotModuleTypes.Add(circuits[circuitIdx].DimmingType);
                    circuitIdx++;
                }

                modules.Add(module);
            }

            return modules;
        }

        /// <summary>
        /// Amp-aware allocation: chooses a layout for this panel's slice of one dimming type, inside the
        /// module count the count step reserved for the panel (<paramref name="moduleCount"/>).
        ///
        /// <b>Rearrange, never grow.</b> Candidates are filtered to that budget and the result is padded to
        /// it, so the module count is exactly the count step's (total-only FFD, unchanged). Within it the
        /// rule is: fewest red (<see cref="ModuleAmpLimits.OverloadCount"/> — red slots plus over-total
        /// modules, so a needlessly red circuit always loses), then fewest upgrade parts (4T20), then
        /// preference order: circuit order (the readable layout), the fewest-upgrade layout, slot-aware
        /// FFD, total-only FFD. Circuit order and total-only FFD are both today's candidates, so the result
        /// is never redder than before; a load that cannot be laid out clean in the budget stays red, for
        /// the designer.
        ///
        /// Each bin's part is resolved per bin: the brand's upgrade part (LQSE-4T5 → LQSE-4T20) exactly
        /// when the base part would show a slot overload. A bin over only its total keeps the base part.
        /// </summary>
        private static List<ModuleResult> BuildModulesAmpAware(
            string dimmingType,
            List<ZonesCircuitData> circuits,
            int moduleCount,
            int moduleCapacity,
            BrandConfig brand,
            ModuleAmpLimits baseLimits)
        {
            string basePart = brand.GetModulePartNumber(dimmingType);
            double voltage = baseLimits.Voltage <= 0 ? 120.0 : baseLimits.Voltage;

            string upPart = brand.GetUpgradePartNumber(basePart);
            var upLimits = upPart != null ? brand.GetAmpLimits(upPart) : null;
            if (upLimits == null) upPart = null;

            var resolve = PartResolver(basePart, baseLimits, upPart, upLimits);

            var withAmps = circuits
                .Select(c => (Circuit: c, Amps: c.ApparentLoadVA / voltage))
                .ToList();

            // Candidates in preference order (the last tie-break).
            var candidates = new List<List<List<(ZonesCircuitData Circuit, double Amps)>>>
            {
                PackSequentialBins(withAmps, moduleCapacity)
            };
            if (upPart != null && withAmps.Any(x => baseLimits.IsSlotOver(0, x.Amps)))
                candidates.Add(PackUpgradeBins(withAmps, moduleCapacity, baseLimits, upLimits, resolve));
            candidates.Add(PackFfdBins(withAmps, moduleCapacity,
                (bin, item) => resolve(Append(bin, item)).Limits.FitsSlots(bin, item, moduleCapacity)));
            candidates.Add(PackFfdBins(withAmps, moduleCapacity,
                (bin, item) => baseLimits.FitsTotal(bin, item, moduleCapacity)));

            // Circuit order is the densest layout by count, and the panel's slice was cut to fit its share,
            // so it is always eligible; the Max only guards a direct caller handing in a smaller budget.
            int budget = Math.Max(moduleCount, candidates[0].Count);

            List<ModuleResult> chosen = null;
            int bestRed = int.MaxValue, bestUpgrades = int.MaxValue;
            foreach (var bins in candidates)
            {
                if (bins.Count > budget) continue;
                var modules = BinsToModules(bins, dimmingType, moduleCapacity, resolve);
                int red = modules.Sum(m => m.Overloads.Count);
                int upgrades = upPart == null ? 0 : modules.Count(m => m.PartNumber == upPart);
                if (red < bestRed || (red == bestRed && upgrades < bestUpgrades))
                {
                    chosen = modules;
                    bestRed = red;
                    bestUpgrades = upgrades;
                }
            }

            // Pad with empty base-part modules to the reserved share (spare %, or amp headroom).
            while (chosen.Count < moduleCount)
            {
                chosen.Add(new ModuleResult
                {
                    DimmingType = dimmingType,
                    PartNumber = basePart,
                    ModuleCapacity = moduleCapacity
                });
            }

            return chosen;
        }

        /// <summary>
        /// The per-bin part resolver: the upgrade part and its limits exactly when the base part would show
        /// a slot overload for these amps, else the base part. Order-independent (promotion is applied
        /// inside <see cref="ModuleAmpLimits.HasSlotOverload"/>).
        /// </summary>
        internal static Func<IReadOnlyList<double>, (string Part, ModuleAmpLimits Limits)> PartResolver(
            string basePart, ModuleAmpLimits baseLimits, string upPart, ModuleAmpLimits upLimits)
            => amps => upPart != null && upLimits != null && baseLimits.HasSlotOverload(amps)
                ? (upPart, upLimits)
                : (basePart, baseLimits);

        private static IReadOnlyList<double> Append(IReadOnlyList<double> bin, double item)
        {
            var list = new List<double>(bin.Count + 1);
            for (int i = 0; i < bin.Count; i++) list.Add(bin[i]);
            list.Add(item);
            return list;
        }

        private static List<double> AmpsOf(List<(ZonesCircuitData Circuit, double Amps)> bin)
            => bin.Select(b => b.Amps).ToList();

        /// <summary>
        /// Packs circuits in their incoming (circuit-number) order, capping each bin at
        /// the module slot count. Does NOT enforce amp limits — overflows are flagged later.
        /// </summary>
        internal static List<List<(ZonesCircuitData Circuit, double Amps)>> PackSequentialBins(
            List<(ZonesCircuitData Circuit, double Amps)> items, int moduleCapacity)
        {
            var bins = new List<List<(ZonesCircuitData Circuit, double Amps)>>();
            for (int i = 0; i < items.Count; i++)
            {
                if (bins.Count == 0 || bins[^1].Count >= moduleCapacity)
                    bins.Add(new List<(ZonesCircuitData Circuit, double Amps)>());
                bins[^1].Add(items[i]);
            }
            return bins;
        }

        /// <summary>
        /// First-fit-decreasing: amps descending (stable, so equal loads keep circuit order), each item
        /// into the first bin where <paramref name="fits"/>(bin amps, item amps), else a new bin. One
        /// packer for every caller — the count step and each layout candidate differ only in the fit.
        /// </summary>
        internal static List<List<(ZonesCircuitData Circuit, double Amps)>> PackFfdBins(
            List<(ZonesCircuitData Circuit, double Amps)> items,
            int moduleCapacity,
            Func<IReadOnlyList<double>, double, bool> fits)
        {
            var sorted = items.OrderByDescending(x => x.Amps).ToList();
            var bins = new List<List<(ZonesCircuitData Circuit, double Amps)>>();
            var binAmps = new List<List<double>>();
            foreach (var item in sorted)
            {
                bool placed = false;
                for (int b = 0; b < bins.Count; b++)
                {
                    if (fits(binAmps[b], item.Amps))
                    {
                        bins[b].Add(item);
                        binAmps[b].Add(item.Amps);
                        placed = true;
                        break;
                    }
                }
                if (!placed)
                {
                    bins.Add(new List<(ZonesCircuitData Circuit, double Amps)> { item });
                    binAmps.Add(new List<double> { item.Amps });
                }
            }
            return bins;
        }

        /// <summary>
        /// The fewest-upgrade layout. Heavy circuits (over the base part's slot 1, so no base slot can hold
        /// one) cluster onto as few upgrade modules as fit; light circuits then backfill in circuit order,
        /// first-fit across all bins (heavy bins first), each fit judged against the part the bin would
        /// resolve to; else a new bin. Bins are ordered by their lowest circuit number.
        /// </summary>
        internal static List<List<(ZonesCircuitData Circuit, double Amps)>> PackUpgradeBins(
            List<(ZonesCircuitData Circuit, double Amps)> items,
            int moduleCapacity,
            ModuleAmpLimits baseLimits,
            ModuleAmpLimits upLimits,
            Func<IReadOnlyList<double>, (string Part, ModuleAmpLimits Limits)> resolve)
        {
            var heavy = items.Where(x => baseLimits.IsSlotOver(0, x.Amps)).ToList();
            var light = items.Where(x => !baseLimits.IsSlotOver(0, x.Amps)).ToList();

            var bins = PackFfdBins(heavy, moduleCapacity,
                (bin, item) => upLimits.FitsSlots(bin, item, moduleCapacity));

            foreach (var item in light)
            {
                bool placed = false;
                foreach (var bin in bins)
                {
                    var amps = AmpsOf(bin);
                    if (resolve(Append(amps, item.Amps)).Limits.FitsSlots(amps, item.Amps, moduleCapacity))
                    {
                        bin.Add(item);
                        placed = true;
                        break;
                    }
                }
                if (!placed)
                    bins.Add(new List<(ZonesCircuitData Circuit, double Amps)> { item });
            }

            return bins
                .OrderBy(bin => bin
                    .Select(b => b.Circuit.CircuitNumber)
                    .OrderBy(n => n, NaturalStringComparer.OrdinalIgnoreCase)
                    .First(), NaturalStringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Converts bins to <see cref="ModuleResult"/>s: the part and limits <paramref name="resolve"/>
        /// picks for each bin, circuit-number order within the module, slot-1 promotion by that part's
        /// rule, and the overloads judged by that part's limits (<see cref="ModuleResult.Overloads"/>).
        /// </summary>
        internal static List<ModuleResult> BinsToModules(
            List<List<(ZonesCircuitData Circuit, double Amps)>> bins,
            string dimmingType, int moduleCapacity,
            Func<IReadOnlyList<double>, (string Part, ModuleAmpLimits Limits)> resolve)
        {
            var modules = new List<ModuleResult>();
            foreach (var bin in bins)
            {
                var (partNumber, limits) = resolve(AmpsOf(bin));

                var ordered = bin
                    .OrderBy(b => b.Circuit.CircuitNumber, NaturalStringComparer.OrdinalIgnoreCase)
                    .ToList();

                int slot1Idx = limits.PromotionIndex(ordered.Select(b => b.Amps).ToList());
                if (slot1Idx > 0)
                {
                    var promoted = ordered[slot1Idx];
                    ordered.RemoveAt(slot1Idx);
                    ordered.Insert(0, promoted);
                }

                var module = new ModuleResult
                {
                    DimmingType = dimmingType,
                    PartNumber = partNumber,
                    ModuleCapacity = moduleCapacity
                };

                for (int i = 0; i < ordered.Count; i++)
                {
                    module.CircuitNumbers.Add(ordered[i].Circuit.CircuitNumber);
                    module.SlotAmps.Add(ordered[i].Amps);
                    module.SlotProtocols.Add(ordered[i].Circuit.DimmingProtocolDisplay);
                    module.SlotModuleTypes.Add(ordered[i].Circuit.DimmingType);
                }

                foreach (var o in limits.Overloads(module.SlotAmps))
                {
                    if (o.Kind == OverloadKind.Slot)
                        o.CircuitNumber = module.CircuitNumbers[o.SlotIndex];
                    module.Overloads.Add(o);
                }
                module.IsOverloaded = module.Overloads.Count > 0;
                modules.Add(module);
            }
            return modules;
        }

        /// <summary>
        /// The count step: how many modules the amps require, by total-only FFD at the base part's limits.
        /// Combined via Math.Max with the count-based result so we never go below today's module count when
        /// amps fit comfortably. Layouts rearrange within this count but never add to it.
        /// </summary>
        internal static int SimulateFfdModuleCount(
            List<ZonesCircuitData> circuits, int moduleCapacity, ModuleAmpLimits limits)
        {
            if (circuits.Count == 0) return 0;
            double voltage = limits.Voltage <= 0 ? 120.0 : limits.Voltage;
            var items = circuits.Select(c => (Circuit: c, Amps: c.ApparentLoadVA / voltage)).ToList();
            return PackFfdBins(items, moduleCapacity,
                (bin, item) => limits.FitsTotal(bin, item, moduleCapacity)).Count;
        }

        public static IEnumerable<(string PartNumber, int Count)> GroupModulesByPartNumber(
            IEnumerable<ModuleResult> modules)
        {
            int RankOf(string t)
            {
                for (int i = 0; i < ModuleTypeOrder.Length; i++)
                    if (string.Equals(ModuleTypeOrder[i], t, StringComparison.OrdinalIgnoreCase))
                        return i;
                return ModuleTypeOrder.Length;
            }

            return modules
                // Subsystem-placed modules (DALI) occupy a slot but are ordered by their subsystem's
                // job-wide demand, not this roll-up — including them here would double-count the part.
                .Where(m => !m.OrderedBySubsystem)
                .GroupBy(m => m.PartNumber ?? "", StringComparer.OrdinalIgnoreCase)
                .Select(g => new
                {
                    PartNumber = g.Key,
                    Count = g.Count(),
                    Rank = g.Min(m => RankOf(m.DimmingType))
                })
                .OrderBy(g => g.Rank)
                .ThenBy(g => g.PartNumber, StringComparer.OrdinalIgnoreCase)
                .Select(g => (g.PartNumber, g.Count));
        }

        internal static IEnumerable<string> GetOrderedTypes(IEnumerable<string> types)
        {
            var typeSet = new HashSet<string>(types, StringComparer.OrdinalIgnoreCase);

            foreach (string t in ModuleTypeOrder)
            {
                if (typeSet.TryGetValue(t, out string actual))
                    yield return actual;
            }

            foreach (string t in types.OrderBy(t => t, StringComparer.OrdinalIgnoreCase))
            {
                bool isKnown = false;
                foreach (string m in ModuleTypeOrder)
                {
                    if (string.Equals(t, m, StringComparison.OrdinalIgnoreCase))
                    { isKnown = true; break; }
                }
                if (!isKnown)
                    yield return t;
            }
        }
    }
}
