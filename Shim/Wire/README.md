# TurboWire

Creates electrical circuits and routes wires between lighting/electrical fixtures. Entry `WireCommand.cs` (namespace collision — `using ElectricalWire = Autodesk.Revit.DB.Electrical.Wire;`, see CLAUDE.md); the shared circuit-info dialog + room-override live in `Shim/Shared` (`CircuitInfoService` / `CircuitInfoDialog`, decision logic in the unit-tested `Core/Circuits/CircuitRoomOverride`). Commit each wire in its own transaction (see "Wire end display" below).

## Entry Modes

1. **Pre-selected circuits** — Wires all fixtures on each selected circuit as one proximity-sorted (nearest-neighbor) run, regardless of category. No circuit creation. Opens the circuit-info dialog for the wired circuits (setting-gated; switched circuits excluded), even when a comment already exists.
2. **Pre-selected fixtures (2+)** — Creates or joins a **single** circuit for the whole selection (Lighting and Electrical fixtures can share one circuit — e.g. a relay-switched closet), wires one nearest-neighbor run through all of them regardless of category, then prompts for circuit comments. Rejects selections that already span multiple existing circuits, or whose fixtures have mismatched voltages (Revit can't form the circuit — surfaced as a plain-language "voltage mismatch" message instead of Revit's cryptic error).
3. **Pre-selected fixture (1)** — Creates a circuit if none exists and prompts for circuit comments. If the circuit already has a comment, silently deselects and does nothing.
4. **Manual pick** — If nothing is selected, prompts for first and second fixture. Wire only — no circuit creation or comments dialog.
5. **Shade mode** — A single pre-selected **shade motor** (Electrical Fixture carrying the `ShadeMotor` TurboSuite Role) is circuited **one shade per circuit** onto a shade **location**, then prompts. No wire routing (a lone shade has nothing to route to). Fires only for exactly one shade with nothing else selected — a shade mixed with any other fixture, or multiple shades at once, is rejected (shades are wired one at a time so each keeps its own comment/circuit). Takes precedence over modes 2–3 when a shade is in the selection. See [Shade Mode](#shade-mode).
6. **Keypad mode** — A single pre-selected **wireless keypad** (a Lighting *Device* with `Role=Keypad` that carries a **`Controls` connector**) is circuited **one at a time** onto a **hybrid-repeater "Control panel"**, then prompts. The twin of shade mode over a `Controls` circuit instead of a power one; the connector is the discriminator, so a wired keypad (no connector) is never collected. See [Keypad Mode](#keypad-mode).

## Circuit Creation

| Selection State | Action |
|---|---|
| All uncircuited | Create new circuit from all fixtures |
| Some circuited, some not | Add uncircuited fixtures to the existing circuit |
| All on same circuit | No circuit changes |
| Multiple circuits | Error — no changes made |

New circuits mirror the most recently set-up circuit's panel: the last-used panel in the document, or **left unassigned** when that circuit was deliberately set to `<None>` (DMX/DALI and other circuits that never live on a distribution board). "Switched" circuits are skipped when determining this default — they are unassigned by design and must not poison the remembered panel.

## Circuit Info Dialog

After circuit creation/wiring, the **shared circuit-info dialog** appears for every wired circuit (setting-gated), including circuits that already have a comment — so the room override and panel can be corrected on a re-wire, not just at first creation. The dialog is implemented once in `Shim/Shared` (`CircuitInfoService` + `CircuitInfoDialog`) and used by both TurboWire and TurboDriver; the room-override decision logic is the unit-tested `Core/Circuits/CircuitRoomOverride`. It can be disabled in TurboSuite Settings (`General > Show circuit info dialog`), which turns off the dialog for **both** commands.

The **Comment** field prefills **display-only** with each circuit's *effective* comment — its own Comments param when set, otherwise the fixture-derived comment TurboZones would fall back to (the distinct instance Comments of the circuit's fixtures, joined with `, `, shown raw/un-stripped). It offers autofill suggestions from all existing circuit comments. Because the prefill can be a fixture fallback, an **unchanged** field writes nothing — otherwise it would copy the fixtures' comment onto the circuit as a sticky override that stops tracking them. Only a genuine edit is written, and it applies to the whole batch (blank still means "keep existing"). Prefills blank when a batch's effective comments disagree.

The **Location** dropdown includes a `<None>` option so circuits that never belong on a panel (DMX/DALI, etc.) can be created unassigned in one step — picking it disconnects any auto-assigned panel via `ElectricalSystem.DisconnectPanel()`. The dropdown defaults to the last circuit's choice (a location, or `<None>` if the previous one was left unassigned); see [Circuit Creation](#circuit-creation).

It is labelled **Location** rather than **Panel** because that is what the choice means: the user is declaring which location the circuit belongs to, and TurboZones later *recommends* how many panels that location needs. (This is a physical location, **not** a DMX/DALI *Control Zone* — those remain a separate concept.) The mechanism is still Revit's Panel parameter — there is nothing else on a circuit to hold it — so the dropdown lists Electrical Equipment and the code keeps the API's vocabulary. **Shade panels are excluded** — a lighting circuit cannot live on them — identified by their **35 V distribution system** (`PanelClassifier`, driven off `RBS_FAMILY_CONTENT_DISTRIBUTION_SYSTEM`, not the panel name, so a blank-named shade panel is still filtered out). **Hybrid-repeater panels are also excluded**, by `Role=HybridRepeater` (they carry no distribution system, so fail-open would otherwise leak them in). The same rules stop a shade or repeater panel from becoming the remembered default in `CircuitService.FindLastPanelChoice`. Which family of panel a circuit targets is a single `CircuitService.PanelKind` enum (`Lighting` / `Shade` / `Control`) threaded through creation, the picker (`GetPanelsFor`), and the last-panel memory. `PanelAllocationService.ParseLocationNumber` takes only the location **number** off the selected name (`ZONE 3` → 3; legacy `3-A` → 3, letter discarded), so equipment should be named `ZONE N`.

The **Room Override** field prefills with the circuit's room — resolved from its first fixture the same way TurboZones does (linked Room, or a "Room Region" filled region in 2D drafting jobs), or an existing saved override — and offers project room names for autofill/search. Editing it stores a per-circuit room override in shared ExtensibleStorage (`RoomOverrideStorageService`, read by TurboZones for load naming); the base room is never written, so clearing the field falls back to the geometry. Leaving the field unchanged writes nothing. When a batch of circuits resolves to different rooms, the field shows `<varies>` and stays a no-op unless typed over.

## Shade Mode

Selecting a single shade motor and running TurboWire follows the **same gesture** as wiring a light — select → command → set comment/location → done — but routes to the shade subsystem instead of the lighting panels. It is deliberately thin: **one branch** in `WireCommand` (`HandleSingleShade`), and `PanelKind.Shade` threaded through the shared `CircuitService`/`CircuitInfoService`. Everything else — the "Location" label, the Comment and Room Override fields, the `<None>` option — is identical to lighting.

The **only** difference the user sees is which panels the Location dropdown lists: shade mode shows **only 35 V shade locations** (`CircuitService.GetShadePanels`, the inverse of the lighting filter), and the remembered default is the last shade location, not the last lighting panel (`FindLastPanelChoice(..., PanelKind.Shade)`). No naming guard — like lighting, it trusts the `SHADE N` convention (TurboZones groups shade circuits by the location's name).

Downstream is untouched: `ShadeDemandProvider` reads these per-shade circuits by motor family and groups them by location, and `ShadeSolver` recommends the QSPS-10PNL count (ceil each location's shade count ÷ 10, then sum) — so one Revit shade **location** can hold many shades (e.g. 52 → 6 physical panels). The **Room Override** is captured on the shade circuit but has **no TurboSuite consumer today** — it is staged for a future Lutron export (`ZonesCollectorService` drops shade circuits before load-naming, so it sits inert and collision-free).

Re-selecting an existing all-shade circuit batch (mode 1) likewise gets the shade picker, detected via `ShadeDemandProvider.IsShadeCircuit`.

## Keypad Mode

The wireless half of the control subsystem: a wireless keypad is circuited to a **hybrid repeater** so the repeater→keypad relationship is modeled explicitly, the same way a shade motor is circuited to a shade panel. `HandleSingleKeypad` is the twin of `HandleSingleShade` — **same gesture**, `PanelKind.Control` instead of `Shade`, and the circuit it creates is an `ElectricalSystemType.Controls` system (no electrical load) rather than a power circuit. The Location dropdown lists **only hybrid-repeater panels** (`CircuitService.GetRepeaterPanels`, Electrical Equipment with `Role=HybridRepeater`); the repeater's location comes from its panel name — named `{Location}-REP{N}` (e.g. `1-REP1`, `1-REP2`), so `ParseLocationNumber` reads the leading location number and the `REP` suffix reads as *repeater* rather than a panel-slot letter. A repeater is not an actual panel, so it deliberately does **not** use the `{Location}-{letter}` panel-ID form. The **Room Override** field is inert here (the eventual keypad fan reads each keypad fixture's own room), so it is shown for parity but nothing is persisted.

The discriminator is the **`Controls` connector**: only wireless keypads carry one, so a wired keypad is never collected (and `ElectricalSystem.Create` would refuse it). Re-selecting an existing all-`Controls` circuit batch (mode 1) gets the repeater picker, detected by `SystemType == Controls` (`DetermineCircuitKind`).

> **Status:** this is the designer-facing half (circuit authoring) of an in-progress feature. It is **dormant** until the production hybrid-repeater (Electrical Equipment + `Role=HybridRepeater` + `Controls` connector) and wireless-keypad (`Controls` connector) families are authored. The **TurboZones consumer** that reads these circuits to place keypads on their repeater's Clear Connect link is **not yet built** — so no counts/one-line change downstream yet.

## Wire Routing

| Condition | Routing | Details |
|---|---|---|
| Wall sconces (same orientation) | Spline | Wall-normal offsets, 2.5" connector offset, scaled to fixture distance |
| Receptacles (same orientation) | Spline | Wall-normal offsets, 3.0" connector offset |
| Remote Power Supply pairs | Straight | Chamfer wire, no arc |
| On-axis fixtures | 24° arc | Fixtures aligned horizontally or vertically |
| Off-axis, roughly diagonal | Corner arc | 4-point smoothed corner (dx/dy ratio ≥ 0.6) |
| Off-axis, elongated | S-spline | 4-point S-curve stepping along the longer axis |

When both fixtures share a non-axis-aligned rotation (e.g., fixtures on a rotated grid), the on-axis vs off-axis decision is evaluated in the fixtures' local coordinate frame. This ensures inline rotated fixtures receive the 24° arc rather than an incorrect S-curve.

For multi-fixture runs, arc direction is determined by: (1) existing tag positions, then (2) outward from the group centroid, then (3) default. Existing wires between two fixtures **in this view** (and its primary/dependent views, which share annotation) are deleted before placing new ones; wires between the same pair in other plans are left alone (`ViewAnnotationScope`).

### Linear fixtures (end-to-end)

A **linear** fixture — one whose long extent is at least `LinearRatioThreshold` (3×) its short extent **and** at least `MinLinearLength` (18″) long, e.g. a light bar — wires **end-to-end** rather than center-to-center. The length floor keeps tiny bar-shaped accent fixtures (e.g. 6.5″×1.8″, ratio 3.6) wiring center-to-center, where end-routing's sub-inch end offset would only look fussy. Each fixture's effective wiring point is relocated from its connector to a chosen **end**, then the *same* routing table above draws the wire between those points — so an end-to-end run picks its own shape (slight offset → arc, more → S-spline, corner offset → corner arc) exactly like the regular path. The connectors are never moved; the chosen ends ride a display-only vertex offset (`SetVertex`), so the electrical connection is untouched.

**Authoring requirement:** ends are measured as `connector ± half length`, so a linear family's connector must sit at its center. A line-based family with its connector at one end draws the wire half its length off the fixture. See [TurboBubble's custom-length fixtures](../Bubble/README.md#custom-length-linear-fixtures-line-based) for the `Connector Offset` formula.

**Known limitation at smaller view scales (accepted).** The test measures the fixture's nested annotation in the view. When a bar's `Symbol Length` divisor is re-mapped for a smaller scale (e.g. ÷96 at 1/8"), the long side stays at real length but the paper-width short side grows by the view-scale factor, so the ratio drops. A short bar can fall below 3× and route center-to-center: one that's at least 18″ long but under 6× its 1/4″ symbol width at 1/8″, e.g. a 20″ bar with a 4″-wide symbol (ratio 2.5). This is left as is. Revit clips the wire at the nested annotation's edge line, so in most configurations the wire still reads as leaving from the end. Shared with TurboBubble's bar-end anchor (`GeometryHelper.TryGetLinearLongAxis`).

End selection is **nearest ends**: the one-end-per-fixture pair that minimizes the gap between them (what a drafter wires by hand), with the arc **bulge** (tag → centroid → default) breaking the tie in the symmetric side-by-side case where both candidate pairs are equal. A non-linear partner (square downlight) keeps its connector as the routing point, so a linear→regular pair wires the bar from its end to the fixture's center. Two ends that collapse together (inline fixtures meeting/overlapping, within `MinEndGap`) fall back to center-to-center. A **switch** is never itself end-shifted (its per-fixture linear guard requires no switch offset), but its **linear partner still routes end-to-end**: the bar wires from its near end while the switch stays at its connector and keeps its usual 9″/0.01″ nudge, both applied in the same wire.

### Switch Handling

Switches are wired with an endpoint offset to prevent visual overlap. Wall-hosted switches offset 9" along the wall normal; unhosted switches offset 0.01" along their local Y axis. Switch selections create a single circuit across all fixture categories with the comment "switched" (no comments dialog).

### Wire end display

An `ElectricalWire` end vertex is pinned to the connector center (Revit puts it back there if moved). Whether Revit clips the wire at the family boundary or draws it on into the family (a "tail") is a display decision made during **post-commit regeneration**. The points passed to `ElectricalWire.Create` don't control it. So each connection is wired in its **own committed transaction**, like the manual workflow; the run is wrapped in a `TransactionGroup` for a single undo entry. Batching the wires in one transaction leaves the *last* wire's terminal end unclipped, drawn into the final element. TurboDriver's `DeploymentExecutor` wiring loop follows the same rule. The switch/sconce end nudge is in `WireCreationService`.

### Plan scale

The routing lengths above (spline offsets and the 4' spline baseline, the 9" wall-hosted switch offset, the 0.5" first step of the sconce end nudge, `EndTieEpsilon`/`MinEndGap`, and the 6" off-axis threshold) are 1/4" = 1'-0" reference values scaled by `K = view.Scale / 48` of the active view (`PlanScale`, see CLAUDE.md). `WireCommand` builds one `WireGeometry` (Core) per run and passes it down, so a wire keeps its printed shape at 3/16" or 1/8"; at 1/4" the output is unchanged. The spline baseline scales with the offsets, so the distance-proportional spline terms come out a small copy of the 1/4" drawing. Set the view scale **before** wiring; after a scale change, re-run TurboWire, which replaces the wires between each pair. Scaling the off-axis threshold keeps the arc-vs-S-curve choice paper-consistent: a pair 9" out of line at 1/8" gets the same 24° arc as its 4.5" twin at 1/4". Unscaled: the 24° arc and corner/S-spline shapes (angles and ratios, scale-free already), `MinLinearLength`, the unhosted switch's 0.01" direction nudge, and the connectors themselves. Connectors are model geometry, so a 2D switch's connector stays 9" from its origin at every scale while its symbol scales about the origin. TurboWire pushes the wire end out to the scaled symbol edge instead: the connector's measured offset from the origin × (K − 1), which is exactly zero at 1/4". `WireGeometryTests` pins every member to its pre-scale value at 1/4" and to linear scaling with `K`.

## Dependencies

### Required Custom Parameters

| Parameter | On | Type | Purpose |
|-----------|----|------|---------|
| `Scale Factor` | Fixture instances | Double | Scales spline offsets for wall sconces and receptacles |
| `Remote Power Supply` | Lighting Fixture types | Yes/No (Integer) | Read during circuit analysis |

### Recognized Fixture Families

These families trigger special wire routing (spline instead of arc), identified by their
`TurboSuite Role` type parameter (not by family name — see `Core/Shared/Constants/Roles.cs`):

- Role `Sconce` — wall-normal spline offsets
- Role `Receptacle` — wall-normal spline offsets (shifted 0.5" further from the wall than sconces)

### Other Requirements

- At least one **WireType** in the project
- Fixtures must have **electrical connectors** (MEP domain)
- At least one **Electrical Equipment** (panel) in the project for auto-assignment of new circuits
- Active view must support wire placement
