#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;

namespace TurboSuite.Zones.Models
{
    public class ModuleAmpLimits
    {
        public double Slot1AmpLimit { get; }
        public double DefaultSlotAmpLimit { get; }
        public double ModuleTotalAmpLimit { get; }
        public double Voltage { get; }

        public ModuleAmpLimits(double slot1, double defaultSlot, double moduleTotal, double voltage = 120.0)
        {
            Slot1AmpLimit = slot1;
            DefaultSlotAmpLimit = defaultSlot;
            ModuleTotalAmpLimit = moduleTotal;
            Voltage = voltage;
        }

        public double GetSlotLimit(int slotIndex) => slotIndex == 0 ? Slot1AmpLimit : DefaultSlotAmpLimit;

        // ── The one overload rule ────────────────────────────────────────────────────────────────
        // Every amp comparison in the allocator goes through the members below, and everything downstream
        // (the tile, the Panel Schedule PDF, the BOM prompt) reads the ModuleOverload list the allocator
        // stored from Overloads — so the packer, the part resolver and every surface judge "red" identically.

        private const double Eps = 1e-9;

        /// <summary>True when <paramref name="amps"/> exceeds the limit of slot <paramref name="slotIndex"/>
        /// (0 = slot 1).</summary>
        public bool IsSlotOver(int slotIndex, double amps) => amps > GetSlotLimit(slotIndex) + Eps;

        /// <summary>True when a module carrying <paramref name="totalAmps"/> exceeds its total limit.</summary>
        public bool IsTotalOver(double totalAmps) => totalAmps > ModuleTotalAmpLimit + Eps;

        /// <summary>
        /// Slot-1 promotion: the index of the largest circuit over the default slot limit (it moves to
        /// slot 1, the module's heavier slot), or -1 when none is over. Index 0 means it is already there.
        /// </summary>
        public int PromotionIndex(IReadOnlyList<double> amps)
        {
            int idx = -1;
            double largest = DefaultSlotAmpLimit;
            for (int i = 0; i < amps.Count; i++)
            {
                if (amps[i] > largest + Eps)
                {
                    largest = amps[i];
                    idx = i;
                }
            }
            return idx;
        }

        /// <summary>The bin's amps in slot order: <paramref name="amps"/> with <see cref="PromotionIndex"/>
        /// moved to the front.</summary>
        public IReadOnlyList<double> InSlotOrder(IReadOnlyList<double> amps)
        {
            int idx = PromotionIndex(amps);
            if (idx <= 0) return amps;
            var ordered = new List<double>(amps);
            ordered.RemoveAt(idx);
            ordered.Insert(0, amps[idx]);
            return ordered;
        }

        /// <summary>
        /// The single overload judgement. Takes amps already in slot order (after promotion) and returns
        /// one <see cref="OverloadKind.Slot"/> entry per slot over its limit, plus one
        /// <see cref="OverloadKind.Total"/> entry (last) when the module total is over. These are exactly
        /// what the Panel Schedule paints red: red rows plus a red header. Empty when clean.
        /// <see cref="ModuleOverload.CircuitNumber"/> is left null; the allocator fills it.
        /// </summary>
        public IReadOnlyList<ModuleOverload> Overloads(IReadOnlyList<double> ampsInSlotOrder)
        {
            var result = new List<ModuleOverload>();
            double total = 0;
            for (int i = 0; i < ampsInSlotOrder.Count; i++)
            {
                double a = ampsInSlotOrder[i];
                total += a;
                if (IsSlotOver(i, a))
                    result.Add(new ModuleOverload
                    {
                        Kind = OverloadKind.Slot, SlotIndex = i, Amps = a, Limit = GetSlotLimit(i)
                    });
            }
            if (IsTotalOver(total))
                result.Add(new ModuleOverload
                {
                    Kind = OverloadKind.Total, SlotIndex = -1, Amps = total, Limit = ModuleTotalAmpLimit
                });
            return result;
        }

        /// <summary>Red slots plus an over-total module, for amps already in slot order.</summary>
        public int OverloadCount(IReadOnlyList<double> ampsInSlotOrder) => Overloads(ampsInSlotOrder).Count;

        /// <summary>
        /// Whether this module would show a red slot for <paramref name="binAmps"/> (any order — promotion
        /// is applied here). Exactly: two or more circuits over the default slot limit, or one over slot 1.
        /// </summary>
        public bool HasSlotOverload(IReadOnlyList<double> binAmps)
        {
            foreach (var o in Overloads(InSlotOrder(binAmps)))
                if (o.Kind == OverloadKind.Slot) return true;
            return false;
        }

        /// <summary>
        /// The count-step fit: room for one more circuit and the module total stays within its limit.
        /// Slot limits are ignored. Used by the module-count step and the total-only layout candidate.
        /// </summary>
        public bool FitsTotal(IReadOnlyList<double> binAmps, double item, int capacity)
        {
            if (binAmps.Count >= capacity) return false;
            double sum = 0;
            for (int i = 0; i < binAmps.Count; i++) sum += binAmps[i];
            return !IsTotalOver(sum + item);
        }

        /// <summary>
        /// <see cref="FitsTotal"/> plus the slot rule, over the bin plus the item: with k = circuits over
        /// the default slot limit but within slot 1 (each needs slot 1 to be clean) and r = circuits over
        /// slot 1 (red wherever they sit), accept iff k == 0, or k == 1 and r == 0. So a circuit that could
        /// sit cleanly is never pushed into a red slot, while circuits that are red anyway may share a
        /// module. Used only by layout candidates, never by the count step.
        /// </summary>
        public bool FitsSlots(IReadOnlyList<double> binAmps, double item, int capacity)
        {
            if (!FitsTotal(binAmps, item, capacity)) return false;
            int k = 0, r = 0;
            void Tally(double a)
            {
                if (IsSlotOver(0, a)) r++;
                else if (IsSlotOver(1, a)) k++;
            }
            for (int i = 0; i < binAmps.Count; i++) Tally(binAmps[i]);
            Tally(item);
            return k == 0 || (k == 1 && r == 0);
        }
    }

    public class BrandConfig
    {
        public string Name { get; }
        public int ModuleCapacity { get; }
        public int[] PanelSizes { get; }
        public Dictionary<string, string> ModulePartNumbers { get; }
        public Dictionary<int, string> PanelPartNumbers { get; }

        private BrandConfig(string name, int moduleCapacity, int[] panelSizes,
            Dictionary<string, string> modulePartNumbers,
            Dictionary<int, string> panelPartNumbers,
            Dictionary<string, string> specialDevices = null,
            HashSet<int> specialCompartmentPanelSizes = null,
            HashSet<int> dualCompartmentPanelSizes = null,
            Dictionary<int, string> panelDisplayNames = null,
            Dictionary<int, string> wireHarnessPartNumbers = null,
            string powerSupplyPartNumber = null,
            Dictionary<string, int> moduleCapacityOverrides = null,
            Dictionary<string, string> partDescriptions = null,
            Dictionary<string, ModuleAmpLimits> ampLimits = null,
            Dictionary<string, int> devicePduDraw = null,
            int powerSupplyPdu = 0,
            Dictionary<int, int> powerSupplyCapacityByPanelSize = null,
            Dictionary<string, int> deviceSwitchLegs = null,
            Dictionary<string, string> moduleUpgrades = null)
        {
            Name = name;
            ModuleCapacity = moduleCapacity;
            PanelSizes = panelSizes;
            ModulePartNumbers = modulePartNumbers;
            PanelPartNumbers = panelPartNumbers;
            SpecialDevices = specialDevices;
            SpecialCompartmentPanelSizes = specialCompartmentPanelSizes;
            DualCompartmentPanelSizes = dualCompartmentPanelSizes;
            PanelDisplayNames = panelDisplayNames;
            WireHarnessPartNumbers = wireHarnessPartNumbers;
            PowerSupplyPartNumber = powerSupplyPartNumber;
            ModuleCapacityOverrides = moduleCapacityOverrides;
            PartDescriptions = partDescriptions;
            AmpLimits = ampLimits;
            DevicePduDraw = devicePduDraw;
            PowerSupplyPdu = powerSupplyPdu;
            PowerSupplyCapacityByPanelSize = powerSupplyCapacityByPanelSize;
            DeviceSwitchLegs = deviceSwitchLegs;
            ModuleUpgrades = moduleUpgrades;
        }

        public Dictionary<string, string> SpecialDevices { get; }
        public HashSet<int> SpecialCompartmentPanelSizes { get; }
        public HashSet<int> DualCompartmentPanelSizes { get; }
        public Dictionary<int, string> PanelDisplayNames { get; }
        public Dictionary<int, string> WireHarnessPartNumbers { get; }
        public string PowerSupplyPartNumber { get; }
        public Dictionary<string, int> ModuleCapacityOverrides { get; }
        public Dictionary<string, string> PartDescriptions { get; }
        public Dictionary<string, ModuleAmpLimits> AmpLimits { get; }

        /// <summary>
        /// Signed QS-link power draw of each device that has one, keyed by the name the compartment
        /// dropdown and <see cref="ControlSubsystemDemand.Subsystem"/> use ("Processor", "Digital I/O",
        /// "DMX") plus "Keypad" for the poured keypads. A supply <i>contributes</i> PDU
        /// (<see cref="PowerSupplyPdu"/>, positive); everything here <i>draws</i> it (negative).
        ///
        /// <b>What is deliberately absent, and why it must stay absent.</b> Lutron's PDU budget is a
        /// <i>terminal-2</i> (V+) fact: a device draws PDU only if it takes bus power off the link's V+
        /// rail. The dimming modules (LQSE-*) are line-powered and take nothing from V+ — their whole
        /// job is downstream of the panel's own supply — so they draw <b>0 PDU</b> and are not in this
        /// table. That is not an omission to be "fixed" by adding the LQSE at some guessed value: a
        /// module's presence on a link is a <i>terminal-3/4</i> (MUX/data) fact, which is what the
        /// device/leg budgets in <see cref="ControlLinkPacker"/> count, and is independent of PDU.
        /// Panels are likewise 0 (they are enclosures, not bus loads). If a future device belongs here,
        /// it belongs because it draws V+ bus power, not because it sits on the link.
        /// </summary>
        public Dictionary<string, int> DevicePduDraw { get; }

        /// <summary>PDU a single QS-link power supply contributes (QSPS-DH-1-75-H → 75). Zero when the
        /// brand has no PDU model, which is the signal to skip PDU sizing entirely.</summary>
        public int PowerSupplyPdu { get; }

        /// <summary>How many QSPS supply positions a panel of each module capacity provides — the
        /// denominator of the <b>global</b> feasibility check (total supplies needed vs the sum of this
        /// across every placed panel). LV21→2, PD4→1, PD8→1, the rest→0. Not a per-link check: there is
        /// no physical panel→link assignment in the model, so a shortfall means "the panel mix cannot
        /// hold the count", answered by a different panel rather than another placement.</summary>
        public Dictionary<int, int> PowerSupplyCapacityByPanelSize { get; }

        /// <summary>
        /// Switch legs a named device contributes to its QS link's load budget, keyed like
        /// <see cref="DevicePduDraw"/>. A leg is the smallest controllable output; unlike PDU (a
        /// V+/terminal-2 fact), legs are <i>real load-bar demand</i> that every surface must show, so the
        /// packer folds these into a link's load count on <b>all</b> paths — bars, recommendation, and
        /// the supply sizer alike — not just the sizer.
        ///
        /// <b>QSE-IO → 5.</b> The QS Contact Closure interface has five flexible I/O terminals; by the
        /// nameplate precedent the modules set, we count the outputs it <i>has</i>, not the subset a job
        /// configures (Lutron 3691127f p.2 enumerates its outputs as switch legs). Most devices have no
        /// legs of their own and are simply absent (a keypad's legs are its programmed loads, not a
        /// fixed nameplate count). <b>This table is also the seam a future Sivoia QS shade plugs into</b>
        /// — a shade drive is one device and one leg — once a shade-collecting family and its PDU value
        /// (submittal 085335) land; see the plan's Open Data.
        /// </summary>
        public Dictionary<string, int> DeviceSwitchLegs { get; }

        /// <summary>Signed PDU draw of a named device, or 0 when it has none (modules, panels, and any
        /// brand with no PDU model all land here).</summary>
        public int GetDevicePduDraw(string deviceName)
            => DevicePduDraw != null
               && !string.IsNullOrEmpty(deviceName)
               && DevicePduDraw.TryGetValue(deviceName, out var pdu) ? pdu : 0;

        /// <summary>Switch legs a named device contributes, or 0 when it contributes none.</summary>
        public int GetDeviceSwitchLegs(string deviceName)
            => DeviceSwitchLegs != null
               && !string.IsNullOrEmpty(deviceName)
               && DeviceSwitchLegs.TryGetValue(deviceName, out var legs) ? legs : 0;

        /// <summary>Supply positions a panel of the given module capacity provides, 0 when unlisted.</summary>
        public int GetPowerSupplySlots(int panelSize)
            => PowerSupplyCapacityByPanelSize != null
               && PowerSupplyCapacityByPanelSize.TryGetValue(panelSize, out var slots) ? slots : 0;

        /// <summary>
        /// Amp limits are keyed by module part number so that a dimming type sharing
        /// another module (e.g. Lutron Relay loads riding on LQSE-4T5) inherits the
        /// limits of the actual physical module.
        /// </summary>
        public ModuleAmpLimits GetAmpLimits(string partNumber)
            => AmpLimits != null
               && !string.IsNullOrEmpty(partNumber)
               && AmpLimits.TryGetValue(partNumber, out var limits) ? limits : null;

        public ModuleAmpLimits GetAmpLimitsForDimmingType(string dimmingType)
            => GetAmpLimits(GetModulePartNumber(dimmingType));

        /// <summary>
        /// A base module part → the heavier part the allocator swaps in 1:1 for a module whose loads would
        /// show a red slot on the base (Lutron LQSE-4T5 → LQSE-4T20). Same footprint, outputs and QS cost;
        /// only looser amp limits. Null when the brand has none.
        /// </summary>
        public Dictionary<string, string> ModuleUpgrades { get; }

        /// <summary>The upgrade part for <paramref name="partNumber"/>, or null when it has none.</summary>
        public string GetUpgradePartNumber(string partNumber)
            => ModuleUpgrades != null
               && !string.IsNullOrEmpty(partNumber)
               && ModuleUpgrades.TryGetValue(partNumber, out var up) ? up : null;

        /// <summary>
        /// The one brand switch: the saved brand name (case-insensitive) → its config. Anything other than
        /// Crestron, including null, is Lutron, with or without the dedicated relay module.
        /// </summary>
        public static BrandConfig Resolve(string brandName, bool useDedicatedRelayModule)
            => string.Equals(brandName, "Crestron", StringComparison.OrdinalIgnoreCase)
                ? Crestron
                : CreateLutron(useDedicatedRelayModule);

        public int DefaultPanelSize => SpecialCompartmentPanelSizes?.Max() ?? PanelSizes.Max();

        public string GetModulePartNumber(string dimmingType)
            => ModulePartNumbers.TryGetValue(dimmingType, out var pn) ? pn : dimmingType;

        public int GetModuleCapacity(string dimmingType)
            => ModuleCapacityOverrides != null
               && ModuleCapacityOverrides.TryGetValue(dimmingType, out var cap) ? cap : ModuleCapacity;

        public string GetPartDescription(string partNumber)
            => PartDescriptions != null
               && PartDescriptions.TryGetValue(partNumber, out var desc) ? desc : partNumber;

        public string GetPanelDisplayName(int size)
        {
            if (PanelDisplayNames != null && PanelDisplayNames.TryGetValue(size, out var name))
                return name;
            if (PanelPartNumbers.TryGetValue(size, out var pn))
                return pn.Split('-')[0];
            return size.ToString();
        }

        public static BrandConfig Lutron { get; } = CreateLutron(useDedicatedRelayModule: false);

        public static BrandConfig CreateLutron(bool useDedicatedRelayModule)
            => new BrandConfig("Lutron", 4, new[] { 0, 2, 4, 5, 8, 9 },
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "ELV", "LQSE-4A5-120-D" },
                { "0-10V", "LQSE-4T5-120-D" },
                { "Relay", useDedicatedRelayModule ? "LQSE-4S8-120-D" : "LQSE-4T5-120-D" }
            },
            new Dictionary<int, string>
            {
                { 0, "HQ-LV21-120" },
                { 2, "PD2-16F-120" },
                { 4, "PD4-36F-120" },
                { 5, "PD5-36F-120" },
                { 8, "PD8-59F-120" },
                { 9, "PD9-59F-120" }
            },
            new Dictionary<string, string>
            {
                { "Processor", "HQP7-2" },
                { "Digital I/O", "QSE-IO" },
                { "DMX", "QSE-CI-DMX" }
            },
            specialCompartmentPanelSizes: new HashSet<int> { 0, 4, 8 },
            dualCompartmentPanelSizes: new HashSet<int> { 0 },
            panelDisplayNames: new Dictionary<int, string> { { 0, "LV21" } },
            wireHarnessPartNumbers: new Dictionary<int, string>
            {
                { 2, "PDW-QS-4" },
                { 4, "PDW-QS-4" },
                { 5, "PDW-QS-5" },
                { 8, "PDW-QS-8" },
                { 9, "PDW-QS-9" }
            },
            powerSupplyPartNumber: "QSPS-DH-1-75-H",
            partDescriptions: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "HQP7-2", "HomeWorks QSX 2-Link Processor" },
                { "HQ-LV21-120", "LV Compartment Panel (2-slot)" },
                { "PD2-16F-120", "2 Module Feed-Through DIN Rail Power Panel" },
                { "PD4-36F-120", "4 Module DIN Rail Power Panel with LV compartment" },
                { "PD5-36F-120", "5 Module Feed-Through DIN Rail Power Panel" },
                { "PD8-59F-120", "8 Module DIN Rail Power Panel with LV compartment" },
                { "PD9-59F-120", "9 Module DIN Rail Power Panel" },
                { "LQSE-4S8-120-D", "DIN Rail Power Module (Switching)" },
                { "LQSE-4T5-120-D", "DIN Rail Power Module (0-10V and Switching)" },
                { "LQSE-4T20-120-D", "DIN Rail Power Module 20A (0-10V and Switching)" },
                { "LQSE-4A5-120-D", "DIN Rail Power Module (LED+ Adaptive)" },
                { "QSPS-DH-1-75-H", "DIN Rail Power Supply with Wire Harnesses" },
                { "PDW-QS-4", "QS Wire Harness (4-Module)" },
                { "PDW-QS-5", "QS Wire Harness (5-Module)" },
                { "PDW-QS-8", "QS Wire Harness (8-Module)" },
                { "PDW-QS-9", "QS Wire Harness (9-Module)" },
                { "QSE-IO", "QS Contact Closure Input/Output Interface" },
                { "QSE-CI-DMX", "QS DMX Output Control Interface" },
                { "QSPS-10PNL", "QS Smart Panel (shades)" }
            },
            ampLimits: new Dictionary<string, ModuleAmpLimits>(StringComparer.OrdinalIgnoreCase)
            {
                { "LQSE-4A5-120-D", new ModuleAmpLimits(slot1: 6.6, defaultSlot: 4.2, moduleTotal: 16.0) },
                { "LQSE-4T5-120-D", new ModuleAmpLimits(slot1: 5.0, defaultSlot: 5.0, moduleTotal: 20.0) },
                // Single feed: 16 A per output (LED drivers, relay loads included), 20 A module breaker.
                { "LQSE-4T20-120-D", new ModuleAmpLimits(slot1: 16.0, defaultSlot: 16.0, moduleTotal: 20.0) },
                { "LQSE-4S8-120-D", new ModuleAmpLimits(slot1: 8.0, defaultSlot: 8.0, moduleTotal: 16.0) }
            },
            // Signed QS-link PDU draws. Processor −8 is billed by the BOM-side supply sizer, not the
            // packer (it is a per-processor fact, and the packer is identity-blind); it lives here so
            // the magnitude is data, not a literal in the sizer. Keypad −1 (two-gang is −2 by counting
            // as two keypads). QSE-IO −3, QSE-CI-DMX −2. Modules and panels are absent by design — see
            // DevicePduDraw's summary. Quoted from Lutron 369405ab (QS Link Power Draw Units).
            devicePduDraw: new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "Processor", -8 },
                { "Digital I/O", -3 },
                { "DMX", -2 },
                { "Keypad", -1 }
            },
            powerSupplyPdu: 75,
            // Supply positions per panel: LV21 holds two, PD4 and PD8 one each, the feed-through panels
            // none. The global feasibility denominator — not a per-link capacity.
            powerSupplyCapacityByPanelSize: new Dictionary<int, int>
            {
                { 0, 2 }, { 2, 0 }, { 4, 1 }, { 5, 0 }, { 8, 1 }, { 9, 0 }
            },
            // Switch legs a compartment device contributes to its link's load bar. The QSE-IO has five
            // flexible I/O terminals, counted as five legs (nameplate precedent — see DeviceSwitchLegs).
            // The QSE-CI-DMX is absent here: its legs are its DMX channels, which the subsystem reports
            // per-job (LinkLoads), not a fixed nameplate count.
            deviceSwitchLegs: new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "Digital I/O", 5 }
            },
            // A 4T5 module whose loads would show a red slot becomes a 4T20 (cut sheet 3691278): same DPM
            // slot, 4 outputs, 1 QS device, 0 PDU. Never applied to the dedicated LQSE-4S8.
            moduleUpgrades: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "LQSE-4T5-120-D", "LQSE-4T20-120-D" }
            });

        public static BrandConfig Crestron { get; } = new BrandConfig("Crestron", 8, new[] { 7 },
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "ELV", "CLX-2DIMU8" },
                { "0-10V", "CLX-2DIMFLV8" },
                { "Relay", "CLX-4HSW4" }
            },
            new Dictionary<int, string>
            {
                { 7, "CAEN-7X1" }
            },
            moduleCapacityOverrides: new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "Relay", 4 }
            },
            partDescriptions: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "CAEN-7X1", "7 Module Automation Enclosure" },
                { "CLX-4HSW4", "4 Channel High-Inrush Switch Module" },
                { "CLX-2DIMFLV8", "8 Channel 0-10V Dimmer Module" },
                { "CLX-2DIMU8", "8 Channel Universal Dimmer Module" }
            });
    }
}
