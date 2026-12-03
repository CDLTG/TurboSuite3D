# TurboZones

Modeless utility: circuit load names, shade load names, and dimmer-panel allocation. Entry `ZonesCommand.cs`; the allocation engine and BOM/link math are the Revit-free `Core/Zones/Services/` (`PanelAllocationService`, `ControlBomBuilder`, `ControlLinkPacker`, `ShadeSolver`, `DimmingModuleResolver`), all unit-tested. The window stays open during Revit work; all writes go through an `IExternalEventHandler` (see CLAUDE.md "Modeless pattern"). DALI loop *declaration* used to be a third tab here; it now lives in the standalone **TurboDALI** command, and TurboZones is a pure consumer of the persisted DALI state (placement + demand only). A **Shade Names** tab appears between Load Names and Panel Breakdown **only on jobs that have shade circuits**, so non-shade jobs keep the two-tab layout.

## Tab — Load Names

Scans every circuit connected to Lighting or Electrical Fixtures and resolves a load name using:

1. Circuit Comments (highest priority)
2. Fixture Comments (joined, deduplicated)
3. Load Classification full name (fallback)

The resolved label is combined with the room name of the first fixture: `ROOM NAME - label`. A per-circuit **Room Override** column lets you substitute a different room name for a single circuit; overrides are persisted in ExtensibleStorage (keyed by circuit) so they survive reopening the window, and apply only to the circuit they were set on. **Apply Load Names** writes all changes in a single transaction; **Select in Project** zooms to the active row's circuit in Revit's view without closing the window.

## Tab — Shade Names

The **same grid and machinery as Load Names**, fed shade circuits instead of lighting ones (`ShadeCircuitCollectorService`, the mirror of the lighting collector's shade drop). A shade circuit is one shade motor by convention — **circuit = output** — so each row is one QSPS-10PNL output, named exactly like lighting: `ROOM NAME - comment`, room from owned Spaces (region fallback in 2D, override as the escape hatch), comment typically supplied at wire-time by TurboWire. `LoadNameTabViewModel` is reused verbatim (only the header and the fed circuit list differ); **Apply Shade Names** writes `RBS_ELEC_CIRCUIT_NAME` back per circuit. The dimming/load-classification columns are dropped — a QS motor has none.

**Separate override store.** Shade room overrides live in their **own** ExtensibleStorage schema (`ShadeRoomOverrideStorageService`, a distinct GUID) rather than the lighting store. This is load-bearing: a Load-Names "Apply" does a full-overwrite `Write` built from *its* circuit snapshot, pruning any key it didn't enumerate — so a single shared store would have each tab's Apply prune the other's overrides. The lighting `RoomOverrideStorageService` and the shade one share one instance core (`RoomOverrideStore`, injected GUID/name); TurboWire routes a shade circuit's wire-time override to the shade store by its `shadePanels` mode. (New schema, so no migration — nothing stale to clear.)

## Tab — Panel Breakdown

Visualizes how dimmer modules (Relay, 0-10V, ELV) slot into panels for the selected brand.

- **Brands:** Lutron or Crestron (persisted per-document)
- **Lutron relay module (default):** Relay loads share the `LQSE-4T5-120-D` 0-10V/switching module with 0-10V loads. Toggle "Dedicated relay module (LQSE-4S8)" in the top bar to allocate the switching-only `LQSE-4S8-120-D` for Relay loads instead.
- **Pack RELAY + 0-10V together** (Lutron, non-dedicated only): by default Relay and 0-10V loads split onto separate `LQSE-4T5` modules even though they share the part, which can leave half-empty spares. Enable this toggle to pack both into one pool — pure-relay modules, a single mixed *seam* module at the boundary (labeled `RELAY / 0-10V`), then pure-0-10V — reclaiming the spares. Greyed out when *Dedicated relay module* is on (the `LQSE-4S8` is a physically distinct module the two can't share); the allocator enforces the same precondition by part-number equality (`PanelAllocationService.BuildPanelBreakdown`), so the flag is a silent no-op for the dedicated module and for Crestron. Under amp pressure an amp-aware layout (or a 4T20 upgrade) may produce more than one mixed module, re-sorted relay-first so the panel still reads as a gradient. The mixed tile derives its label from its slots' resolved module-type keys (`ModuleResult.TypeLabel` over `SlotModuleTypes`), not the `0-10V` sort key — the split and packed views therefore read the same configured vocabulary (`RELAY`, `0-10V`), independent of how fixtures were authored.
- **Panel allocation:** Circuits grouped by location (the `{Location}-` prefix of the panel name, e.g. `1-A`; older `ZONE N` still parses); recommends minimum panels per location and distributes modules across them. Each panel supports a compartment slot for Processor, Digital I/O, or DMX. LV21 panels (dual-compartment, no modules) are supported.
- **Control subsystems:** A subsystem that solves its own hardware reports it through `IControlSubsystemDemandProvider` (`Core/Zones/Services/`), and the BOM plus the QS-link roll-up consume that count rather than re-deriving one. **TurboDMX** is the first: `DmxDemandProvider` re-solves the persisted DMX design headlessly and reports the `QSE-CI-DMX` interfaces the job needs from real channel math, plus the QS device and switch-leg budgets they consume (1 device and 0 zones per interface; 1 leg per DMX channel).
- **A subsystem states a requirement; placement still decides the order.** `QSE-CI-DMX` is a compartment device, so its BOM quantity follows the dropdown exactly as the processor's does, and the solve becomes the `(1 of 4 placed)` annotation telling the designer to go site the rest. That is always actionable: overriding a panel to **LV21** frees two compartments, and the allocator adds a panel to re-home the displaced modules. A part with no compartment (the DALI DIN module) has no compartment placement to defer to and is ordered at its solved quantity.
- **Shades (Sivoia QS)** are the second subsystem, treated like lighting: **a recommendation off the circuits, not placed hardware.** `ShadeDemandProvider` (`Shim/Zones/Services/`) finds shade circuits — a circuit is a shade circuit when a connected fixture carries the **`ShadeMotor` TurboSuite Role** (`ShadeCircuitClassifier`, the shared role-not-name identity) — groups them by **location** (parsed from the circuit's panel name — the shade panel follows the `{Location}-{Panel ID}` convention, e.g. `1-D` / `2-D`; the older `SHADE N` form still resolves; circuits split across several real shade panels at one location pool as one — `ShadeSolver.PoolByLocation` — exactly as the Panel Schedule's circuits path pools them), and `Core/Zones/Services/ShadeSolver.cs` recommends `ceil(shades / 10)` **QSPS-10PNL per location, summed** (33 shades in location 1 + 4 in location 2 → 4 + 1 = five panels). The order is `DemandMount.External` (ordered, competing for no compartment) and prints under its own **Shades** BOM section, apart from Accessories. **Link accounting:** a shade is 1 QS device + 1 switch leg and each recommended panel is 1 more device (a full panel → 11 devices / 10 legs), riding the same link budget as the lighting; the QSPS-10PNL's Link terminals carry no V+, so shades draw **0 PDU** and never touch the QSPS-DH supply — the panel powers its own outputs from mains. Shade circuits are dropped from the lighting collector (`ZonesCollectorService`, same shade-motor test) so their Electrical-Fixture motors don't become spurious lighting zones.
- **Shades in the visualizer.** The recommended QSPS-10PNL are also **drawn** in the Panel Breakdown, per location. Shade locations share the lighting **Location N** space — a shade panel named `1-D` parses to the same location number as the lighting panels in location 1 (`PanelAllocationService.ParseLocationNumber` reads the `{Location}-` prefix; the older `ZONE N` / `SHADE N` forms resolve the same), so a location's shade panels merge in after its lighting panels, continuing the letter run (…`1-C` lighting, then `1-D`, `1-E` shades). A shade number with no matching lighting spawns its **own** (pure-shade) location column with zero lighting panels. A shade with no resolvable location panel is **not drawn** — it is neither counted nor given a column; it surfaces as a **shade BOM warning** (`ShadeSolver` emits a diagnostic, "*N motors not on a shade panel*"), the same way unassigned loads are handled everywhere else. Each shade panel is an **LV21-sized, pastel-gray, read-only** card (no size/compartment controls — a shade panel is a fixed ten-output device) whose footer shows the **shade fill** (`1-D  10/10`) instead of a module count. Shade panels get their **own columns** beside the lighting and stack **among themselves in bottom-aligned groups of three** (`LocationResult.ShadeColumns`), mimicking the field — they never share a column with a dimmer panel. The tiles come from `ShadeSolver.PanelFills`, the **same** per-location count the BOM sums (`PanelsForLocation`), so the panels drawn always total the panels ordered. They stay out of the location's module/overcapacity math (their own `LocationResult.ShadePanels`).
- **DALI (Lutron LQSE2-1DALUNV-D)** is the third subsystem, and the first whose module lands in a **dimming-panel DIN slot** (`DemandMount.DinSlot`), not a compartment. Its grain is **loops**, not circuits: the designer declares loops (named groupings of `Control Zone` values, persisted in `DaliStorageService`), and `DaliDemandProvider` (`Shim/Dali/Services/`) counts DALI **addresses** per loop — `Dimming Protocol = DALI`, and **one address = one DALI circuit**, not one fixture (so several tape runs on one shared-driver circuit collapse to a single load/leg; the driver/decoder that shares that circuit is a lighting *device*, not a fixture, so it is ignored). The pure `Core/Dali/Input/DaliLoadCounter.cs` does the collapse; an uncircuited DALI fixture counts one-each until wired. Per-loop tallies go to `Core/Dali/DaliSolver.cs`. The solver gives **module count = loop count** (one DALI bus per module), `LinkDevices` = module count (the module is the only QS device; its loads ride the DALI bus downstream), `LinkLoads` = total loads, PDU 0; over **64 addresses/bus** is a warning, not an auto-split. The module is **ordered job-wide** from that demand (single BOM/link authority). **Placement** into a specific location's panel is the designer's required per-loop location assignment (declared in **TurboDALI**, read once at window open from the persisted loops via `Core/Dali/Input/DaliPlacementMapper.cs`), fed to `PanelAllocationService` as a `daliModulesByZone` map; a placed DALI slot occupies a panel module-slot (counting toward the panel-count recommendation) but is tagged `ModuleResult.OrderedBySubsystem` so it is **excluded from the BOM roll-up and the link budget** — otherwise the job-wide demand and the placed slot would double-count. DALI circuits are created **unassigned** (like DMX) and, now that DALI resolves `HandledBySubsystem` in `DimmingModuleResolver`, are silenced from Unassigned exactly when the subsystem accounts for them. On the BOM the module — and any over-64 diagnostic — files under the **Modules** section (it is a DIN-rail module beside the dimming modules; `ControlBomBuilder` routes a `DinSlot` subsystem part and its diagnostic there), whereas a compartment device like DMX's interface stays in **Accessories**.
- **DMX warnings never fail a document.** A design that will not solve, or one solved over partly zoned tape, contributes a warning line naming the reason — including *"N fixtures have no Control Zone"*.
- **A subsystem only earns silence by speaking.** DMX circuits are excluded from Unassigned Circuits because TurboDMX owns them — but only when it actually accounted for them, with parts or with a reason. A circuit whose fixtures declare `Dimming Protocol = DMX` yet carry no `DMX Channels` is invisible to TurboDMX, so it falls back into Unassigned Circuits instead of disappearing from every surface at once.
- **Panel size overrides:** Users can force any panel to a different size; modules auto-redistribute to accommodate.
- **Processor links** (Lutron): two per placed processor, packed by `Core/Zones/Services/ControlLinkPacker.cs`. See "Control links" below — this is a recommendation surface. The bars are *arranged* by the firm's link conventions (a location's panels pool onto a processor in that location; keypads isolate onto a spare QS link), but there is still no manual panel→link assignment. The one input is the **orphan-location → pool** dropdown (a location with panels but no processor of its own), which supplies geography the tool cannot derive, not a link choice.
- **Amp-aware allocation** (Lutron): Module limits enforced per part number — ELV `LQSE-4A5` 6.6/4.2/16 A (slot 1 / slots 2-4 / module total), 0-10V `LQSE-4T5` 5.0/5.0/20 A, its 20 A upgrade `LQSE-4T20` 16/16/20 A (single feed), switching `LQSE-4S8` 8.0/8.0/16 A. Circuits over the slot-2-4 limit auto-promote to slot 1. One overload rule lives on `ModuleAmpLimits` (`Overloads` / `FitsTotal` / `FitsSlots`); every amp comparison goes through it.
  - **Rearrange, never grow.** The module count comes from the count step (total-only first-fit-decreasing, unchanged) and is split per panel. Layouts may rearrange circuits and swap a part 1:1 within that count but never add a module: a load that needs more hardware stays red, for the designer to fix (split circuits, or accept more hardware).
  - **Layout selection** (`BuildModulesAmpAware`), bounded by the panel's reserved share: fewest red (`OverloadCount` — red slots plus over-total modules, so a needlessly red circuit always loses) → fewest upgrade parts → preference order: circuit order, the fewest-upgrade layout, slot-aware FFD (keeps circuits that could sit clean out of red slots), total-only FFD. Circuit order and total-only FFD are both the old candidates, so a layout is never redder than before (property-tested in `PanelAllocationPropertyTests`).
  - **4T5 → 4T20 upgrade**, automatic, no toggle: a module is swapped to `LQSE-4T20-120-D` exactly when the 4T5 would show a red slot (a load over 5 A, relay loads included). A module over only its 20 A total stays a 4T5 (both share that limit). The fewest-upgrade layout clusters the heavy loads onto as few 4T20s as fit, per panel. The 4T20 is 1 QS device, 4 zones, 0 PDU (same link cost as the 4T5) and tiles a darker orange. Never applied to the dedicated `LQSE-4S8` or to Crestron.
  - Overloaded modules render with a red background in Panel Breakdown, and their tooltip lists each overload (`ModuleResult.Overloads`, written once by the allocator: `Slot 2 (ckt 14): 5.0 A > 4.2 A`, `Total: 16.8 A > 16 A`). In the Panel Schedule PDF overloaded rows render in bold red on a pale red highlight, and a module over its total gets a pale red header with `— exceeds {limit} A module total ({total} A)`.
- **BOM:** Categorized bill-of-materials with part numbers, built by `Core/Zones/Services/ControlBomBuilder.cs` — the **same builder** the TurboDocs Control BOM PDF uses, so the two cannot disagree about what to order. The only per-consumer difference is `BomAudience`, which governs presentation and never quantities: this tab renders as `DesignSurface`, keeping zero-quantity lines and annotating a shortfall.
- **Processor count follows what is placed**, not what is recommended — over *or* under. A processor's location can't be derived; it is an assignment the designer makes to a specific panel, so this tab is the single source of truth for the count. The recommendation stays advisory: placing fewer than recommended flags the BOM line with `(N of M placed)` rather than silently inflating the order. Processors are counted **per compartment slot**, so an LV21 with a processor in each of its two compartments is two processors — two sidebar blocks, four link bars, and two supplies.
- **Power supply** (Lutron `QSPS-DH-1-75-H`) is sized from the QS-link **power-draw budget (PDU)**, not one-per-processor: each supply gives +75, the processor draws −8 on its first QS link and each device its own draw (keypad −1, QSE-IO −3, QSE-CI-DMX −2; modules and panels 0), and the order is `ceil(|net| / 75)` summed over the QS links, plus one per all-wireless processor. The signed draws ride the same packer that fills the bars (`Core/Zones/Services/ControlLinkPacker.cs` → `PackedLink.ConsumedPdu`); the −8 and the sizing live in `ControlBomBuilder`. Feasibility is a **global** check — total supplies needed vs the supply positions the placed panels provide (LV21→2, PD4→1, PD8→1, rest→0) — so a design-surface warning names a shortfall when the panel mix cannot hold the count.
- **Unassigned circuits:** Circuits without a recognized location panel name are flagged. Switch-wired circuits are excluded from this warning.

## Control links

The sidebar answers two things at once: **do I need another processor?** and **how is the wiring
arranged?** The Panel Breakdown is a recommendation surface — the designer makes two decisions (panel
sizes, and where processors, I/O and DMX interfaces go) and everything else is derived. There is **no
manual panel→link assignment and will not be**: if the derived layout does not fit, the answer is
another processor, and the bars are how that is said. Downstream the design is imported into Lutron's
own software, which is what the BOM's "Verify bill of materials with official control system
documentation" is for.

**One packer, two modes.** `ControlLinkPacker` both recommends a processor count (`Pack(demand, null)`
— pack into unlimited links, divide by two) and fills the capacity bars (`Pack(demand, processors)` —
pack into the links the placed processors provide). They were separate algorithms until they were
merged, and they disagreed — the BOM pooled every device in the job and divided, which assumes a
panel's modules can be split across two links. They cannot. The **sizing** mode is a plain first-fit
collapse and owns the count; the **arrange** mode adds the firm conventions (below) *within* that fixed
budget. Fan-out is **fit-preserving** — every preference falls back to the collapse rather than
overflowing a link — so it can never redden a bar the sizing pass would not. The invariant holds by
construction: **if a bar is over capacity the BOM recommends more processors, and if it recommends
more, some bar is over.**

**The arrange conventions (bars only, never the count).**

- **Location pooling.** A location's indivisible units (dimmer *and* shade panels) prefer a QS link on
  a processor **in that location**; if that pool is full the link **spans** to spare capacity on
  another processor rather than adding one. Location is parsed from the panel name (`1-A` → 1).
- **Keypad isolation.** Keypads pour last, preferring an emptiest **located-unit-free** QS link (to
  keep keypad lag off the module link) and collapsing onto a shared link when no spare QS link exists
  — the text-block case, where Link 2 is RF so there is nowhere to isolate. Keypads are **QS-only**;
  they never ride a Clear Connect link.
- **Orphan-location → pool (the one input).** A location with panels but no processor is an *orphan*;
  the designer assigns it to a processor-bearing location's pool via a header dropdown. This is applied
  as a pure **relabel pre-pass** (`RelabelLocations`) that rewrites the orphan's location to its host's
  before the pack, so the packer only ever knows "prefer a matching location," never the word "orphan."
  The map is `orphan → host`, both location numbers (processors have no stable identity), reconciled
  against the live allocation every rebuild (stale entries self-heal) and persisted in the panel-
  settings ES schema. `OrphanLocationService` computes the orphan/host sets; unassigned orphans float
  freely, so the solve never blocks on the input.

**A link has three budgets, and they are different kinds of thing** (Lutron 3691127f p.2):

| Budget | QS link | Clear Connect Type A |
|--------|---------|----------------------|
| Devices | 99 | 99 |
| Switch legs | 512 | 100 |
| Hybrid Repeaters | — | 4 |

So a Clear Connect link shows **three** bars where QS shows two. The repeater cap is a cap on one
*kind* of device, not on devices — a wireless keypad consumes the 99 exactly as a wired one consumes a
QS link's, and can run well past four. Reading the two as one number makes every wireless device past
the fourth look like an overflow on a link with 95 slots free.

**A switch leg is the smallest controllable output** — *"dimmed or switched circuits, HomeWorks
Digital or DALI addressable devices (ballasts, drivers, and interfaces), a single DMX channel, contact
closure outputs, and Sivoia QS shade drives."* Devices are counted at **nameplate**: a four-output
module holding one circuit still presents four legs, and a QSE-IO presents its **five** flexible I/O
terminals as five legs (`BrandConfig.DeviceSwitchLegs`), whatever a job configures. **Sivoia QS shade
drives** are counted through the shades subsystem above (one leg + one device each, via the placed
QSPS-10PNL panels) rather than this nameplate table — a shade's leg rides its circuit, not a fixed
per-device count.

**Wireless takes whole links, sized per location.** One repeater converts a link to Clear Connect, so a
job that would run on one processor can need two purely to carry wireless. CC-A links are budgeted **per
repeater-location** — `Σ_loc ceil(repeaters_loc / 4)` with the 99-device cap as the backstop — the same
located grain as shade/dimmer panels, so two repeaters in location 1 and two in location 2 are **two**
links, not one (a repeater cannot share a link across locations). A location orphaned to another's
processor (the orphan→host assignment) **folds** its repeaters into that host's pool, so it does not force
an extra link. Wireless keypads ride their repeater's location's links and consume the device budget;
wired keypads never do. A job with no located repeater data falls back to global pooling, byte-identical
to before. The reader is `ControlsCircuitDemandProvider` (repeaters by `{Location}-REP{N}` panel name,
wireless keypads by their `Controls` circuit); the sizing is `ControlLinkPacker.PlanClearConnectByLocation`.
When the link budget is fixed, CC-A stops one link short of consuming every link that has QS work, so the
overflow shows as an over-capacity bar rather than hiding the panels. *(CC-A **slot placement** — pinning
each link to its own location's processor Link 2 — is the remaining piece, deferred with the keypad
expansion's render work; the link count and BOM are already correct.)*

**Packing is over indivisible units.** A panel is one unit — its modules plus any compartment device
sited in it all ride the same link, and it can never be split across two. In sizing mode this is plain
first-fit decreasing; in arrange mode the units pool by location (above). **Shade panels are units
too:** each recommended QSPS-10PNL is one indivisible located unit (its motors a fill *inside* it, like
a dimmer panel's circuits), so a shade panel never straddles two links — the physical truth the one-
line depends on. The device/leg totals are identical to the old divisible pour (a shade contributes
`motors + panels` devices either way), so the count is unchanged; only the divisibility differs.
`BuildDemand` names each shade unit with the Panel Breakdown's **recommended** name (the location's
letter run continued after its lighting panels, `PanelAllocationService.RecommendedPanelName`), never
the real Revit panel its circuits sit on — so the one-line labels shades as the preview does. It is
renamed in the demand, not the planner, because unit names break packing ties: every consumer must
see the same names or the one-line could pack differently from the bars.
Interfaces a subsystem requires but nobody has sited yet float and pack anywhere; keypads are one
device each and pour last (isolated onto a spare QS link where one exists, per the conventions above).

## Control One-Line (Section 2 — in progress)

A **Draw One-Line** button (Panel Breakdown top bar, Lutron only) generates the Lutron control one-line
into an owned Drafting View — a wipe-and-redraw off the **same pack the capacity bars use**
(`LinkAssignmentService.PackForOneLine`), so the diagram and the bars can't disagree. Clean Core-planner →
shim-renderer split modeled on TurboDMX: `Core/Zones/OneLine/` holds the pure geometry
(`ControlOneLineGeometry` — the source of truth, tuned in-Revit), the drawing model, `ControlOneLinePlanner`
(**row-per-link** layout — every processor's two links flatten into rows top-down at a **28' pitch**, ≤4
rows/sheet; the **head enclosure** — identified by processor **panel name** (so a module-less LV21 is seen, and
its two processor compartments merge into **one** drawn head) — sits bottom-aligned in the left column and fans
its QS links off its **right edge** as separate, crossing-free **dogleg lanes** (deepest row = leftmost lane +
lowest exit) across a widened head→column-1 gap, each dropping into its row's spine; a completely **dead (0/0)
link is dropped** so live rows stay consecutive; each row a QS **spine 1' below the panels with a caret up to
each panel origin**, nodes at a **measured per-gap center-to-center** (a 12' floor, widened only to clear a wide fan); every node **bottom-aligned by its own height** (so a shorter non-head LV21 sits on its caret like a PD9); shades with a top **`n MOTORS`** tap;
rule-#5 node order; keypad + wireless stubs; each head draws its own **Ethernet-to-Home-Network stubs** out its
left edge — live + spare, Lutron-style, no shared switch node — and consecutive heads are tied by a **spare
Ethernet daisy chain**), and
`ControlRenderDataFactory` (PanelResult + BrandConfig →
per-panel render data; module tiles **bottom-up**, part-number-labeled). The packer exposes per-link
composition via `PackedLink.Units` (Section 2a). `Shim/Zones/Services/ControlOneLineService.cs` replays it
into per-page owned views: panels are **family-composed** — a branded enclosure family (resolved by the
node's `EnclosureRole`: `ControlPanelDetail` PD8/PD9, `ControlLv21Detail`) filled with the shared
`ControlModuleDetail` + `ControlLvSlotDetail` tiles, plus `ControlSmartPanelDetail` shades,
`ControlRepeaterDetail` hybrid-repeater stamps (CC-A chain), the `ControlKeypadGlyph` / `ControlShadeGlyph`
/ `ControlWirelessGlyph` row glyphs, and `ControlWireMarkAnnotation` markers. A **missing family
warns-and-skips** (no box-and-text fallback — the families are authored, so a missing one is a config error
to surface, not a look-alike to draw).

The renderer-drawn head-end glyphs follow the firm's sheet style: each processor head draws its own
**Ethernet-to-Home-Network stubs** — two CAT6 runs LEFT out of its left edge, the live link (inline with the
bottom-row exit) and a labeled **spare** inline with the next exit up, each with a two-line label + a CAT6 marker (per the
Lutron reference sheet), **no shared switch node or trunk**. That is **per panel, not per processor**: an LV21's two
processors share the pair. The 120 V feed draws as a Lutron-style **L to a terminus square** (a
plain glyph, **not** a wire marker/legend key).

**Spare Ethernet daisy chain.** All processor panels are chained so processors can talk while the network is down
or not yet installed; the chain is disconnected once the network is live, which is why it is labeled a **spare** and
carries no further note. It is an **open chain in drawn order** (N heads, N−1 links; a lone head, none) running straight
down the head column's centerline, bottom of one head to top of the next, clear of the Ethernet stubs and the QS lanes.
An LV21's two processors are jumpered inside the enclosure with no wire to pull, so that jumper is deliberately not
drawn. A full run carries its marker and note at its midpoint, the note left of the wire. **It is the one wire that can
cross a sheet:** a break draws a stub on each side labeled with the head at the other end (`SPARE ETHERNET DAISY CHAIN
TO 2-A` / `FROM 1-B`), by panel name because the planner's page index need not match the titleblock's sheet number. A
stub's marker stays by the head, and its center-aligned note sits in line with the wire, just past the free end.

**Link labels.** Each row is labeled `PROC n LINK m`, hung just below its spine, right of the lane drop. `n` counts
processors **job-wide in pack order** — the capacity bars' order — so an LV21 takes two numbers, and adding a processor or
reordering panels renumbers the ones after it on the next draw. `m` is the processor's real link number, so a dead link
drops its row without closing up the numbering (a sheet can show `LINK 2` with no `LINK 1`). A keypad tail's terminus and
note sit one glyph→text step right of the list's glyph column, so the note lines up with the row text; a keypads-only
link further pushes its tail right only when its lane would otherwise land the terminus on this label.

Prominent labels (Ethernet-link, 120V, keypad / wireless /
motor stubs) render in the firm `AL_Annotation_4.5"` text style, resolved by name and falling back to the
generic note type when absent (`ControlNote.TextTypeName`).

**Located keypad & per-motor lists.** The `ALL KEYPADS` / `n MOTORS` stubs become itemized lists when the
data exists. Keypads carry a **location** from a room→location map edited in the **TurboNumber** sidebar
(auto-seeded from circuits + DALI, explicit picks persisted in `RoomLocationStorageService`); `ControlLinkPacker`
pours a location's keypads onto *its own* links (location-affinity — the processor/link **count is unchanged**,
only the distribution) and tags each `KeypadRecord` to the link it lands on (`PackedLink.KeypadRecords`). The
planner draws one row per keypad — `[Switch ID] Room - Model`, a keypad glyph — in a **bottom-up, column-wrapped**
list (homeruns of 10, three stacked per column with a break) off the keypad tail; a link whose keypads have no
mapped location (or are wireless) keeps the legacy stub. Shades carry per-motor records the same way
(`ShadeSolver` slices a location's circuits into each QSPS-10PNL → `PackedLinkUnit.Motors`), drawn one row per
motor — `[circuit #] <load name>`, a shade glyph — rising from a lengthened motor tap offset left to
align with the 120V label so it clears the keypad columns. Both lists share one pure renderer
(`Core/Zones/OneLine/ControlListLayout.cs`) and the `[number] Room - Description` label format; text aligns to
geometry via `ControlNote.VAlign` (Middle), not nudge offsets.

**Row glyphs are authored families.** The keypad (▽), shade, and wireless (Lutron RF) row symbols are
**authored Detail Item families** (`ControlKeypadGlyph` / `ControlShadeGlyph` / `ControlWirelessGlyph`),
each a **4.5" center-origin** stamp the renderer drops at a `ControlGlyphNode` point — not renderer-drawn
line figures. This keeps every symbol on the sheet an authored family (like the enclosures, stamps, and
wire marker), and let the curved RF glyph be drawn as geometry rather than code (no arc primitive). A
missing glyph family warns-and-skips like the others; the row **text stays a `TextNote`** beside the glyph.

**Family-authoring convention:** all power panels are the one fixed **9-rung** 59″ enclosure — PD9 = 9 modules
(never hosts a processor), PD8 = 8 modules + the LV compartment on the **bottom rung**; the 9-rung fixed height
falls out of the data model (`ModuleTiles.Count == PanelCapacity`), so a single `ControlPanelDetail` serves both.
Families are authored with a **bottom-center origin, artwork expanding upward**; the renderer places each at its
band bottom (`ControlOneLineService.PlaceFamilyGrowUp` for enclosures/shades/repeater stamps) while the
planner/geometry keep reasoning in band centers. The repeater stamp (`ControlRepeaterDetail`, measured
3'-8 1/16" × 4'-9 3/8", `PartNumber`-only) follows the same convention and hangs off the link's carets like
a panel, spaced by the link's **measured per-gap c-c** — the first at `Layout.HeadColumnCenterToCenter` (15'-0")
off the head, then a `Layout.PanelCenterToCenter` (12'-0") floor between repeaters, widened to clear a stamp's
keypad fan (`Layout.FanGapPad`). Tiles anchor their origin to authored per-rung Y offsets (`Panel.RungOffsets` for power panels,
`Panel.Lv21RungOffsets` for the LV21, measured up from the enclosure bottom origin, picked by tile count), so
anchors are per-panel-relative (no diagram-wide rung grid);
cross-panel alignment among power panels is emergent from their identical fixed height. The wire marker stays
a centered glyph.

**Wire legend + wire styles.** A per-job **`ControlWireLegend`** (`Core/Zones/OneLine/`) draws into its own owned
view (`TurboControl - Wire Legend`), chained after the pages on one Draw click, with a **marker-tied dense roster
— numbered cables only: QS=1, CAT6=2, Shade=3** (Shade present only when the job has shade panels). The planner
stamps every marker with `legend.NumberFor(t)`, so the legend and the sheet markers are 1:1 by construction.
**Clear Connect is not a cable:** an RF link is QS wire to a Hybrid Repeater, so the wireless leg draws as
**QS wire with a QS marker** on the **same spine + carets as a QS link** — each repeater (≤4) hangs off a
caret as a bottom-aligned `ControlRepeaterDetail` stamp (labeled with the job's repeater catalog), the
`WIRELESS KEYPADS` stub tailing the spine. A wireless keypad on **no** Controls circuit (or a repeater whose
panel name carries no readable location) is dropped from the located CC-A sizing — mirroring an unassigned
shade — and surfaces as a design-surface BOM warning (*"N wireless keypads with no repeater"*, in the Keypads
section), computed as the global connector-wireless count minus the per-location assigned sum. Swapping a
repeater for a dimmer/shade along the link changes only what is drawn **above the caret**, never the link. On the
located path each repeater **fans its own keypads** above its stamp (120V-anchored, like the shade motor list, so
every fan clears its neighbor by the same c-c rule); the `WIRELESS KEYPADS` stub is the count-only fallback. `ClearConnect` / `PanelControlLink` /
`DaliLoop` stay **benched** `ControlWireType` members, never rostered (panel links are QS; DALI/DMX are never
drawn here). Everything drawn is a WIRED run, so every segment is **solid** (solid `<Medium Lines>`); wireless is
shown by the keypad **glyph**, not a dashed RF line, so the legend carries **no** `RF CONNECTION` / `WIRED
CONNECTION` line-style sample keys — only the numbered cable rows. The shade row reads **"SHADE WIRING BY OTHERS"**
(control context only). Head-sourced markers sit at `Layout.MarkerExitOffset` off the head edge — QS/wireless
right, CAT6 left, a daisy-chain stub below/above — while a full daisy-chain run's marker sits at its midpoint and the
shade-link marker stays on its motor stub. Legend title is the larger
`AL_Annotation_6.75"` over 4.5" body rows.

**Status:** the 10 families are authored (the 6 panel/tile/shade/marker families + the `ControlRepeaterDetail`
repeater stamp + the 3 row glyphs), the box fallback is removed, and the measured family geometry (outer
sizes, rung anchor offsets incl. the LV21's) is transcribed into `ControlOneLineGeometry`; spine/caret,
bottom-aligned shades, the row-per-link 28' layout, the **head-panel dogleg fan + one-head LV21 placement**
(name-identified head, dead-link row compaction, LV21 tile offsets), per-head **Ethernet stubs**, **42×30
pagination**, and the **wire legend** are in. Pagination packs whole processor enclosures onto pages
(**indivisible, ≤4 rows each**, greedy in packer order) and prunes orphaned sheets on shrink; every tie but the
spare daisy chain is enclosure-local, so its labeled stubs are the **only continuation** a sheet carries. **Cross-session ViewId persistence** is now in:
the per-page one-line view ids + the wire-legend view id are stored in a **dedicated** ES schema
(`ZonesOneLineViewStorageService`, `OneLineViewState` — its own GUID, not the panel-settings schema, so it
never re-bumps that one), read at window open and written on Draw via the work queue; redraws still also find
views by deterministic name, so the persistence is a restart-surviving fast path, not a correctness
dependency. The **Draw One-Line button** shows on Lutron jobs only (`PanelTab.ShowDrawOneLine`).

## Dependencies

### Required Custom Parameters

**On Lighting/Electrical Fixture types:**

| Parameter | Type | Purpose |
|-----------|------|---------|
| `Dimming Protocol` | Text | Drives module assignment, via the protocol→module map in `Core/Zones/Services/DimmingModuleResolver.cs` |

Module type is resolved from the fixtures' **Dimming Protocol**, not the connector-level `Load Classification Abbreviation` this used to read. That value lived on a connector inside each family, printed on nothing, and was easy to leave unset — and a blank silently dropped the circuit out of allocation. Dimming Protocol carries the same information, prints on the fixture schedule (so it gets proofread), and already drives TurboDriver.

Every read goes through `DimmingModuleResolver.Canonical` — the one owner of the field: **case-insensitive and blind to all whitespace, literal on hyphens** (`0 - 10 V` and ` relay ` are `0-10V` and `RELAY`; `010V` is off-list). A circuit carrying two spellings of one protocol resolves as that one protocol, and the display (Loads PDF, slot tooltips) shows the standard spelling; an off-list value is shown as authored so the Unassigned flag names what's on the fixture. The DMX/DALI membership tests across the suite (`ParameterHelper.IsDmx` / `IsDali`) use the same rule.

Protocols fall into three categories:

| Protocol | Behavior |
|----------|----------|
| `ELV`, `0-10V`, `MLV`, `RELAY` | Allocates. Note **MLV → ELV module** — the mapping is not the identity |
| `WIFI` | Network-controlled, rides no module. Excluded **silently**, like a switch-wired circuit |
| `CCX` | Lutron Clear Connect Type X wireless fixtures (via the HQP7-RF gateway), rides no module. Excluded **silently**, like `WIFI`. The gateway is counted from its placed family's Role, not from this protocol |
| `DMX` | Rides no DIN module — the `QSE-CI-DMX` is a QS-link interface in the LV compartment, and **TurboDMX** counts them. Excluded **silently, but only while TurboDMX accounts for it** (reports parts *or* a reason). If TurboDMX saw no matching fixtures at all, nothing is counting the circuit and it surfaces in **Unassigned Circuits** rather than vanishing |
| `DALI` | Subsystem-owned (`LQSE2-1DALUNV-D` DIN module), like DMX. Excluded **silently while the DALI subsystem accounts for it**; DALI fixtures modeled with no loops declared surface the *"declare loops in TurboZones"* warning instead of vanishing |
| blank / unrecognized | Authoring gap → **Unassigned Circuits** |

A circuit whose fixtures declare more than one protocol resolves to one module type (first in sorted order, so it does not depend on Revit's element enumeration order).

**On Keypad families (Lighting Devices) and Hybrid Repeaters (Electrical Equipment, `Role=HybridRepeater`):**

| Parameter | Type | Purpose |
|-----------|------|---------|
| `Two Gang` | Yes/No (Integer) | **Link math only.** A two-gang keypad is two addressed devices in one backbox, so it counts twice against a link's 99. It does *not* split the BOM — see below |
| `Catalog Number1`–`6` | Text | The parts to order. One device is often several: base unit + button kits + faceplate |
| `Catalog Qty1`–`6` | Text | How many of that slot per device — blank ⇒ 1 each, `N` ⇒ N each, `1/N` ⇒ 1 per N, `N @type` ⇒ N per type |
| `Description`, `Description2` | Text | Words for `Catalog Number1` and `Catalog Number2` respectively |

**Wireless vs wired is a `Controls` connector, not a parameter.** A keypad is wireless iff it carries an
electrical connector of the `Controls` system type (`ParameterHelper.HasControlsConnector`) — the same
connector that lets it circuit to a hybrid repeater in TurboWire. This replaced the retired `Wireless`
yes/no param. A wireless keypad rides its repeater's Clear Connect link and consumes that link's device
budget; a wired keypad (no `Controls` connector) never does.

**A type answers two independent questions, and neither derives from the other.** How many *devices*
it occupies on a link (`Two Gang`, the wireless `Controls` connector, instance count) and what it *costs to buy* (the catalog
slots). "Button kit qty 2" is not "2 gangs"; "2 gangs" is not "2 of everything". So the BOM groups
purely by catalog number — a two-gang keypad is a different model with its own number, and the lines
separate on their own — while the link math never sums order rows to get a device count.

The quantity grammar is `CatalogQtyParser` / `CatalogQtyRule.Evaluate`, borrowed from the Counts
module; `Core/Zones/Services/CatalogSlotTally.cs` is the only other consumer and takes **nothing else**
from Counts, where Lutron control devices are not declared at all. `N @ft` / `N @in` are rejected here:
stock-cut divides Linear Length, which a control device does not have. An unparseable token falls back
to one-per-device and is flagged in this tab with the type and slot named — never dropped, because a
part nobody can parse is still a part somebody has to buy.

**Clear Connect Type X gateways (Electrical Equipment, `Role=ClearConnectGateway`, e.g. `HQP7-RF`)** read
the same catalog slots and land in **Accessories**, one per placed instance (default description
"HomeWorks Wireless Gateway"); the TurboDocs control cut sheets pick it up off that line by part number.
That is all it does. A gateway joins the home network directly, not a processor link, so it never enters
the link math, the CC-A pool, or the one-line.

A type with no catalog number is still ordered, with the part column falling back to the generic word
(`Keypad`, `Hybrid Repeater`, `Clear Connect Gateway`) and an amber flag here. Descriptions pair with slots by position and
stop at two, because a family carries two description fields and six catalog slots. Slots 3–6 print
without words; nothing in the library uses them yet.

**On Panel families (Electrical Equipment):**

| Parameter | Type | Purpose |
|-----------|------|---------|
| `Catalog Number1` | Text | Panel part number for brand-specific lookups |

## DALI — consumed here, declared in TurboDALI

DALI loop *declaration* (grouping Control Zones into loops, assigning each a ZONE) moved out to the standalone **TurboDALI** command (`Shim/Dali/`). TurboZones no longer edits DALI — it **reads** the persisted loops (`DaliStorageService`) once at window open and consumes them two ways: the placement map (`DaliPlacementMapper`) drives the Panel Breakdown's DALI slots, and `DaliDemandProvider` supplies the job-wide module/link demand. In the Panel Breakdown a placed DALI slot renders pastel purple and shows **loads / 64** (red when over one bus). To change a loop or its ZONE, open TurboDALI; the edits reflect on the next TurboZones open.

### Built-In Parameters Used

| Parameter | On | Access |
|-----------|----|--------|
| `RBS_ELEC_CIRCUIT_NAME` | Circuits | Read/Write — load name updated to `ROOM NAME - label` |
| `RBS_ELEC_CIRCUIT_NUMBER` | Circuits | Read |
| `RBS_ELEC_CIRCUIT_PANEL_PARAM` | Circuits | Read — panel assignment |
| `ALL_MODEL_INSTANCE_COMMENTS` | Circuits | Read/Write — circuit comments |

### Other Requirements

- Circuits must be connected to **Lighting Fixtures** or **Electrical Fixtures**
- Fixtures should have resolvable **room names** (from host room or filled region Comments)
- Panel Breakdown tab assumes **Lutron** or **Crestron** brand configurations
