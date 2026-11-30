using System;
using System.Collections.Generic;
using System.Linq;
using TurboSuite.Shared.Helpers;
using TurboSuite.Zones.Models;
using TurboSuite.Zones.Services;
using Xunit;

namespace TurboSuite.Tests.Zones
{
    /// <summary>
    /// Property tests for the amp-aware allocator's three guarantees, over a few hundred seeded random pools
    /// (0-10V, merged Relay+0-10V, standalone Relay, ELV, dedicated 4S8; single- and multi-panel, with random
    /// panel-size overrides):
    ///   1. counts never change — the module count is today's count step;
    ///   2. never redder than today — Σ OverloadCount ≤ today's choice scored at base limits;
    ///   3. conservation — every circuit in exactly one slot, per-slot lists parallel.
    /// Plus the 4T20 rule: an upgrade appears only where the base would show a red slot.
    /// </summary>
    public class PanelAllocationPropertyTests
    {
        private const int Seed = 20261130;
        private const int Iterations = 300;

        private static readonly string[] Types = { "ELV", "0-10V", "RELAY" };

        // Weighted toward the interesting boundaries: 4.2 / 5.0 / 6.6 / 16 / 20 A.
        private static readonly double[] AmpChoices =
            { 0.5, 1, 1.5, 2, 3, 4, 4.2, 4.5, 5, 5.5, 6, 6.6, 7, 8, 10, 12, 16, 17 };

        private static double PickAmps(Random rng)
            => rng.NextDouble() < 0.7 ? AmpChoices[rng.Next(0, 8)] : AmpChoices[rng.Next(AmpChoices.Length)];

        private static BrandConfig PickBrand(Random rng)
            => rng.Next(3) == 0 ? BrandConfig.CreateLutron(useDedicatedRelayModule: true) : BrandConfig.Lutron;

        private sealed class Case
        {
            public BrandConfig Brand = BrandConfig.Lutron;
            public bool Merge;
            public List<ZonesCircuitData> Circuits = new List<ZonesCircuitData>();
            public Dictionary<string, int> Overrides = new Dictionary<string, int>();
        }

        private static IEnumerable<Case> Cases()
        {
            var rng = new Random(Seed);
            for (int it = 0; it < Iterations; it++)
            {
                var c = new Case { Brand = PickBrand(rng), Merge = rng.Next(2) == 0 };
                int locations = rng.Next(1, 3);
                int n = 0;
                for (int loc = 1; loc <= locations; loc++)
                {
                    int count = rng.Next(1, 40);
                    for (int i = 0; i < count; i++)
                    {
                        n++;
                        string type = Types[rng.Next(Types.Length)];
                        c.Circuits.Add(new ZonesCircuitData
                        {
                            CircuitNumber = n.ToString(),
                            PanelName = $"{loc}-A",
                            DimmingType = type,
                            DimmingProtocolDisplay = type,
                            ApparentLoadVA = PickAmps(rng) * 120.0,
                        });
                    }
                    if (rng.Next(2) == 0)
                    {
                        var sizes = c.Brand.PanelSizes.Where(s => s > 0).ToArray();
                        c.Overrides[$"{loc}-A"] = sizes[rng.Next(sizes.Length)];
                        if (rng.Next(2) == 0) c.Overrides[$"{loc}-B"] = sizes[rng.Next(sizes.Length)];
                    }
                }
                yield return c;
            }
        }

        /// <summary>Today's count step, frozen. Never edit: a change to the live count step must fail
        /// guarantee 1 instead of moving with it.</summary>
        private static int FrozenTotalOnlyFfd(List<ZonesCircuitData> circuits, int moduleCapacity, ModuleAmpLimits limits)
        {
            if (circuits.Count == 0) return 0;
            double voltage = limits.Voltage <= 0 ? 120.0 : limits.Voltage;
            const double Eps = 1e-9;
            var sorted = circuits.Select(c => c.ApparentLoadVA / voltage).OrderByDescending(a => a).ToList();
            var bins = new List<(int Count, double Amps)>();
            foreach (double a in sorted)
            {
                bool placed = false;
                for (int i = 0; i < bins.Count; i++)
                {
                    if (bins[i].Count < moduleCapacity && bins[i].Amps + a <= limits.ModuleTotalAmpLimit + Eps)
                    {
                        bins[i] = (bins[i].Count + 1, bins[i].Amps + a);
                        placed = true;
                        break;
                    }
                }
                if (!placed) bins.Add((1, a));
            }
            return bins.Count;
        }

        /// <summary>The allocator's packing pools for a location: by dimming type, Relay folded into 0-10V when
        /// merging is on and both resolve to the same part.</summary>
        private static Dictionary<string, List<ZonesCircuitData>> Pools(Case c, IEnumerable<ZonesCircuitData> loc)
        {
            bool merge = c.Merge && string.Equals(c.Brand.GetModulePartNumber("Relay"),
                c.Brand.GetModulePartNumber("0-10V"), StringComparison.OrdinalIgnoreCase);
            return loc
                .GroupBy(x => merge && x.DimmingType == "RELAY" ? "0-10V" : x.DimmingType, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void Guarantee1_ModuleCountsAreTodaysCountStep_AndPanelsWithinCapacity()
        {
            foreach (var c in Cases())
            {
                var result = PanelAllocationService.BuildPanelBreakdown(
                    c.Circuits, c.Brand, c.Overrides, allowRelayZeroTenPacking: c.Merge).Result;

                foreach (var loc in result.Locations)
                {
                    var locCircuits = c.Circuits.Where(x => PanelAllocationService.ParseLocationNumber(x.PanelName) == loc.LocationNumber);
                    var modules = loc.Panels.SelectMany(p => p.Modules).ToList();
                    foreach (var kv in Pools(c, locCircuits))
                    {
                        int cap = c.Brand.GetModuleCapacity(kv.Key);
                        int expected = PanelAllocationService.CalculateModuleCount(kv.Value.Count, cap);
                        var limits = c.Brand.GetAmpLimitsForDimmingType(kv.Key);
                        if (limits != null) expected = Math.Max(expected, FrozenTotalOnlyFfd(kv.Value, cap, limits));

                        int actual = modules.Count(m => string.Equals(m.DimmingType, kv.Key, StringComparison.OrdinalIgnoreCase));
                        Assert.Equal(expected, actual);
                    }
                    Assert.All(loc.Panels, p => Assert.True(p.Modules.Count <= p.PanelCapacity));
                }
            }
        }

        [Fact]
        public void Guarantee2_NeverRedderThanToday_AndPaddedExactlyToBudget()
        {
            var rng = new Random(Seed + 1);
            for (int it = 0; it < Iterations; it++)
            {
                var brand = PickBrand(rng);
                string type = Types[rng.Next(Types.Length)];
                int count = rng.Next(1, 13);
                var circuits = Enumerable.Range(1, count).Select(i => new ZonesCircuitData
                {
                    CircuitNumber = i.ToString(), DimmingType = type, ApparentLoadVA = PickAmps(rng) * 120.0
                }).ToList();

                int cap = brand.GetModuleCapacity(type);
                var baseLimits = brand.GetAmpLimitsForDimmingType(type)!;
                string basePart = brand.GetModulePartNumber(type);
                var items = circuits.Select(x => (Circuit: x, Amps: x.ApparentLoadVA / 120.0)).ToList();

                // Today's choice: circuit order, or total-only FFD at the same count with fewer red modules.
                var baseOnly = PanelAllocationService.PartResolver(basePart, baseLimits, null!, null!);
                var seq = PanelAllocationService.BinsToModules(
                    PanelAllocationService.PackSequentialBins(items, cap), type, cap, baseOnly);
                var ffd = PanelAllocationService.BinsToModules(
                    PanelAllocationService.PackFfdBins(items, cap, (b, a) => baseLimits.FitsTotal(b, a, cap)), type, cap, baseOnly);
                int seqRedModules = seq.Count(m => m.IsOverloaded);
                var today = seqRedModules > 0 && ffd.Count == seq.Count && ffd.Count(m => m.IsOverloaded) < seqRedModules
                    ? ffd : seq;
                int todayScore = today.Sum(m => m.Overloads.Count);

                int budget = seq.Count + rng.Next(0, 3);
                var chosen = PanelAllocationService.BuildModules(type, circuits, budget, cap, brand);

                Assert.Equal(budget, chosen.Count);
                Assert.True(chosen.Sum(m => m.Overloads.Count) <= todayScore,
                    $"it {it}: {type} [{string.Join(",", items.Select(x => x.Amps))}] scored {chosen.Sum(m => m.Overloads.Count)} > today {todayScore}");
            }
        }

        [Fact]
        public void Guarantee3_Conservation_AndParallelSlotLists()
        {
            foreach (var c in Cases())
            {
                var result = PanelAllocationService.BuildPanelBreakdown(
                    c.Circuits, c.Brand, c.Overrides, allowRelayZeroTenPacking: c.Merge).Result;
                var modules = result.AllPanels.SelectMany(p => p.Modules).ToList();

                var placed = modules.SelectMany(m => m.CircuitNumbers).OrderBy(x => x, NaturalStringComparer.OrdinalIgnoreCase).ToList();
                var all = c.Circuits.Select(x => x.CircuitNumber).OrderBy(x => x, NaturalStringComparer.OrdinalIgnoreCase).ToList();
                Assert.Equal(all, placed);

                foreach (var m in modules.Where(m => m.SlotAmps.Count > 0 || m.CircuitNumbers.Count > 0))
                {
                    Assert.Equal(m.CircuitNumbers.Count, m.SlotAmps.Count);
                    Assert.Equal(m.CircuitNumbers.Count, m.SlotProtocols.Count);
                    Assert.Equal(m.CircuitNumbers.Count, m.SlotModuleTypes.Count);
                    Assert.True(m.CircuitNumbers.Count <= m.ModuleCapacity);
                }
            }
        }

        [Fact]
        public void Upgrades_OnlyWhereBaseWouldShowRedSlot_NeverWithoutHeavyLoad()
        {
            foreach (var c in Cases())
            {
                var result = PanelAllocationService.BuildPanelBreakdown(
                    c.Circuits, c.Brand, c.Overrides, allowRelayZeroTenPacking: c.Merge).Result;

                foreach (var loc in result.Locations)
                {
                    var locCircuits = c.Circuits.Where(x => PanelAllocationService.ParseLocationNumber(x.PanelName) == loc.LocationNumber);
                    var pools = Pools(c, locCircuits);
                    foreach (var m in loc.Panels.SelectMany(p => p.Modules))
                    {
                        string basePart = c.Brand.GetModulePartNumber(m.DimmingType);
                        string? upPart = c.Brand.GetUpgradePartNumber(basePart);
                        if (upPart == null || m.PartNumber != upPart) continue;

                        Assert.True(c.Brand.GetAmpLimits(basePart)!.HasSlotOverload(m.SlotAmps));
                        var baseLimits = c.Brand.GetAmpLimits(basePart)!;
                        Assert.Contains(pools[m.DimmingType], x => baseLimits.IsSlotOver(0, x.ApparentLoadVA / 120.0));
                    }
                }
            }
        }
    }
}
