# TurboMask

Draws a white masking region over the selection's combined bounds, overlays a view-level annotation "stamp" at each lighting fixture so the fixture's footprint graphics stay readable on top of the mask, redraws any wires connected to masked devices as detail lines on top, and groups region + stamps + wire overlays as `TurboMask N`. Entry `MaskCommand.cs`; selection bounds in `Services/SelectionBoundsService.cs`, stamp extraction/loading in `Services/StampFamilyService.cs`. Floor plan, RCP, or drafting view. Re-selecting a `TurboMask N` group and re-running refreshes it in place.

Existing TurboMask stamps/regions covering the same fixtures are cleaned up before new ones are placed. Tags on the masked fixtures are raised above the stamps so they stay visible. Detail lines in the selection are likewise raised — and kept **outside** the `TurboMask N` group, so refreshing or ungrouping never deletes the user's own linework. The stamp for each fixture family is extracted once from the family's nested **Generic Annotation** and loaded as `Stamp_<FixtureFamilyName>`; later runs reuse it.

The stamp is resolved **per fixture type**, not per family. A multi-type family whose types show different footprints (e.g. a receptacle with duplex / duplex-hot / quadruplex / quadruplex-hot) type-swaps its nested annotation via a `<Family Type>` family parameter; `LoadFamily` brings *all* the nested symbol types into `Stamp_<Family>`, and `StampFamilyService` reads the family's `fixtureType → nested-symbol-type` map (`FamilyManager.Types` + `FamilyType.AsElementId`, discovering the driving parameter structurally — the `ElementId` param whose per-type values resolve into the nested annotation's own symbols — never by name) to place the right one for each type. Single-graphic families skip that read. An unmapped type falls back to the first symbol and is reported.

## Line-based families (tape / linear fixtures)

A point stamp can't stand in for a line-based family: its plan graphic is authored as **stretchable symbolic lines**, which Revit does **not** return from `get_Geometry` on a placed instance, and a single symbol dropped at the midpoint loses the whole run (a tape's connector circle floating alone in the mask; a fixture's rectangle frozen at the nested family's default size, since extracting the nested annotation severs the host→nested parameter mapping that sized it). So line-based families (`Location is LocationCurve`) skip the stamp and **reconstruct the footprint as detail lines** on top of the mask — model-space geometry, so it tracks the crop with no angle compensation. The two shapes are told apart purely by parameters (`ClassifyLineBased`), no role or naming needed:

- **Fixture** — carries a usable `Symbol Length` + `Symbol Width` (its nested masking-region graphic is sized by them; the `… 1/4"` variants are the family's own paper-scale ÷48 and are ignored). Redrawn as a **solid rectangle** of that size, centered on the LocationCurve midpoint and oriented along the curve, in the **`Lighting Fixture`** line style.
- **Tape** — no usable `Symbol Width`. Redrawn as a **dashed centerline** along the full LocationCurve plus a **2" end-cap bar** perpendicular to the run at each end, both in the **`Symbolic Tape`** line style, plus the nested connector symbol stamped at the **real connector location** (`GeometryHelper.GetElectricalConnector().Origin`; falls back to the `Connector Offset` distance from the curve start, then the midpoint).

Both line styles resolve by Lines subcategory name and fall back to the view default if absent. The detail lines join the `TurboMask N` group, so refresh/ungroup cleans them up like the stamps and wire overlays.

## Plan scale

Two lengths are 1/4" = 1'-0" reference values scaled by `K = view.Scale / 48` of the masked view (`PlanScale`, see CLAUDE.md): the mask's **3.5" outward margin** (`SelectionBoundsService.OutwardOffsetRefFeet`, padding view-measured extents) and the tape **2" end-cap bar** (`TapeEndCapRefLengthFt`, which stands in for the tape's only end cap, its nested Generic Annotation). At 1/4" the output is unchanged. Unscaled: the line-based fixture rectangle (`Symbol Length` × `Symbol Width`, the family's true-size masking graphic) and the stamps (annotation, which Revit already scales). Set the view scale **before** masking; after a scale change, re-select the `TurboMask N` group and re-run to refresh it.

## Dependencies

| Category | Role |
|----------|------|
| Lighting Fixtures / Devices, Electrical Fixtures / Equipment | Masked + stamped |
| Any other selected element | Contributes to masked bounds, not stamped |

| Requirement | Purpose |
|-------------|---------|
| Nested **Generic Annotation** sub-family | Source of the footprint stamp; a fixture family without one is skipped and reported |
| At least one **Filled Region** type | Duplicated into the `Masking Region` type (solid white, masking) on first run |
| A solid-fill **drafting** pattern | Background fill for the masking region |
| Line subcategory `Lighting Fixture` / `Wiring` (optional) | Applied to the region boundary / wire-overlay detail lines when present |

> The nested annotation loads under its original name (commonly `Symbol`). If an unrelated family already owns that name, the fixture is skipped to avoid overwriting it — rename/remove the conflict and re-run.

## Notes

- Region, stamps, and group are created in a single undo step. The extracted `Stamp_*` families load **outside** that step, so they survive an undo and are reused next run.
- Masked bounds come from each element's view bounding box. Geometry hidden in some family types (e.g. internal masking regions in a tag family) can still widen the box; adjust the family or resize the region afterward.
- The region's outline sits at the view level's `ProjectElevation` (internal-origin frame, like every bounding box), not `Level.Elevation`, which reads ~1360' high on a project with acquired coordinates (Survey-Point-based level heads). Same frame rule as TurboDriver's `PlanDisplayElevation`.
- The region orients to the selection's dominant rotation — a diagonal run of rotated devices (e.g. a driver stack) gets a snug rectangle that runs with it. No shared rotation ⇒ axis-aligned box.
- **Dependent views aren't supported.** Their annotations live in the primary view, so TurboMask points to the parent view (named in the prompt) — run it there and the mask shows through every dependent.
- **Wire overlays are visual stand-ins.** Real wires are never modified — they stay fully connected, just hidden under the mask, with a detail-line copy drawn on top. The overlay uses the `Wiring` line style if present, else the default. When a V/G filter restyles the wire (e.g. DMX wires as `Dot` by Wire Type), the overlay picks up that same override to match; if several filters match, the highest-priority one wins. The override is a snapshot at mask time — no tick marks, home-run arrows, or wire tags, and it won't follow the wire or a later filter retune; re-run to refresh.
