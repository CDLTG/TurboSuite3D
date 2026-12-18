# TurboSchedule

A page-per-Type-Mark, form-view spec editor for lighting fixtures (`OST_LightingFixtures`) and drivers (`OST_LightingDevices`) — one screen that unifies the two native Revit spec schedules.

Instead of scrolling a wide schedule grid, it shows **one Type Mark per page** with fields in labeled sections (Identity Data, Electrical, Mechanical, Photometric, Schedule Notes). An edit writes back to **every type sharing that Type Mark — placed or not** — and the whole save is one undo step.

**A Type Mark is one specification**: every type carrying it must agree. So a page reconciles and writes *all* loaded types with the mark, including unplaced ones — a type placed later (or swapped to via Type Selector, TurboRPS, or a TurboDriver redeploy) already carries the edit. A page exists only for a mark with at least one placed type; loaded-but-never-used types don't add pages, they only join a mark that's in use (and can turn its fields ⟨varies⟩/n/a — the tooltip names them, which is the cue to fix or purge them). Entry `ScheduleCommand.cs`; the field roster is the data-driven `FieldDef` set, cross-symbol reconciliation in `ScheduleTypeCollector`. Modeless — requires no open transaction at launch.

## Behavior

Pick a Type Mark from the **Type** dropdown or step with ◀ ▶; edit in place. The header lists the **types** behind the current Type Mark beside the page position, grouped by family (`Linear: 4ft, 8ft (not placed) · Cove: Std`), with the full one-per-line list on hover — read-only reference, never written back. These are exactly the types a Save writes to. A blue dot marks a field (and its page) with unsaved edits. **Save** flushes every dirty page in one transaction; **Discard** drops all unsaved edits. Close (footer / ✕ / Esc) prompts if edits are pending. Reopening within the same Revit session returns to the last type; a since-removed type falls back to the first page.

**Type Mark identity.** Marks that differ only by case or surrounding whitespace (`A1` / `a1` / `A1 `) are **one page** (`TypeMarkText.Comparer` in `SymbolsByTypeMark`, so a Save writes every one of them); the page shows the group's most common spelling. A page whose types carry more than one spelling gets an **amber dot** in the Type picker and an amber **`(!) N spellings`** note beside the page position; hovering either lists only the spellings, quoted one per line (`'A1'`, `'a1 '`). Nothing is written — fix the spelling in Revit Type Properties.

## Field states

Each field is reconciled across every symbol under the Type Mark and shows one of four states:

| State | Looks like | Meaning |
|-------|-----------|---------|
| **normal** | editable value | All symbols agree; edit freely. |
| **⟨varies⟩** | grey `⟨varies⟩` placeholder (or an indeterminate checkbox dash) | Symbols disagree. Left untouched it stays out of Save, so legitimate per-symbol differences are never flattened. Typing/clicking resolves it and applies your value to all. |
| **read-only** 🔒 | greyed, locked | Formula-driven or API-read-only on a symbol; shown but not writable. |
| **n/a** | grey `n/a` | The parameter is absent on a symbol in the group (a family-authoring mismatch). Never written. |

Hovering a **⟨varies⟩** field lists each type's value; hovering an **n/a** field names the type(s) missing the parameter (or the per-type parameter kind, when families disagree on storage type). Normal and read-only fields carry no tooltip, and a ⟨varies⟩ tooltip disappears once you type over it (Discard brings it back).

Yes/No parameters render as checkboxes; unit-bearing numbers display and parse through Revit's Project Units (so units and rounding match the rest of the model).

**Dimming Protocol** is a **pick-only drop-down** (`FieldDef.Choices` = `DimmingModuleResolver.AcceptedProtocols`; `SpecField.DisplayChoice`). A stored **off-list** value appears as an extra **amber** entry, with a hover note, until you pick a real one (Discard brings it back). A stored **recognized variant** (`dmx`, `0-10 V`) shows its standard entry selected with a `Stored as 'dmx'` hover note and is **not** marked unsaved — the model keeps the variant until someone edits the field (TurboSuite reads it correctly either way, so there's no fix-up button). The setter ignores a pick that canonicalizes to the current value and ignores null, so the ComboBox's own write-back on load can never rewrite a variant or dirty the page.

**Manufacturer** is an **editable autocomplete** box (`FieldDef.SuggestFromModel`): free entry, completing from every distinct Manufacturer already on a loaded Lighting Fixture or Lighting Device type (`ScheduleTypeCollector.SuggestionPool`, case-insensitively distinct) — so designers reuse an existing spelling rather than inventing a near-duplicate. Each field's list carries its **own** stored spelling in place of any case-variant (`SpecField.SetSuggestionPool`), so the editable ComboBox's load-time text match can't re-case the value and mark it unsaved. The list is gathered when the window opens.

## Copy / Paste

An in-app clipboard (not the OS clipboard) copies a whole type or a single section:

- **Copy Type** then **Paste** — same kind only (fixture→fixture, driver→driver).
- **Copy / Paste \<Section\>** (right-click a section header, or the **Copy ▾** menu) — works across kinds where the fields overlap.

⟨varies⟩ and locked fields are excluded at copy time, so a paste never overwrites a target with a non-value.

## Export to Excel

The **Export to Excel** footer button writes the model's current fixture schedule to an `.xlsx`, for preservation or for use in other programs. It is **one-way and read-only**: nothing in the file is ever read back into the model, and the export makes no model write (no transaction, no ExtensibleStorage, nothing leased). Pure Core `ScheduleWorkbookExport` (ClosedXML) builds the workbook; the shim `ScheduleExportService` does the Save-As and the collect.

It replaced the former bidirectional **Sync workbook**. That feature's workbook-path schema (`a1b2c3d4-e5f6-4711-8a2b-9c0d1e2f3a4b`) is no longer read or written, so projects that used it still carry a dead `DataStorage`. It is harmless and safe to leave in place.

Each press prompts a Save-As (default `<project>_Schedule_<yyyy-MM-dd>.xlsx`, beside the `.rvt` the first time, then the last export folder for the rest of the Revit session) and builds a **fresh** workbook from a re-collect of the model, replacing any file at that path. The button is disabled while the form has unsaved edits (Save or Discard first), since those wouldn't be in the file.

### Workbook layout

- Two sheets, **one row per Type Mark** in the form's page order: `Fixtures` and `Drivers` (sheet = Kind).
- Three-row header: colored **section band** / **field label** / **units**. Type Mark column and the header rows are frozen. The sheet is unprotected, so sort, filter and copy freely.
- Catalog #, Catalog Qty, and Notes are **collapsible column groups** (`[+]/[−]`). `Remote Power Supply` shows as **`RPS`**.
- Numbers are written as **real numbers** where the model display is a clean scalar, including ratio units like `W/ft` and `lm/W` (the unit is in the header row). Lengths/fractions (Ceiling Thickness: `0' - 3"`, `1 1/2"`) stay verbatim text. Yes/No reads `Yes`/`No`.

| Cell | Meaning |
|------|---------|
| `(varies)` on amber | the types under this Type Mark disagree |
| blank on grey | parameter **missing** on a type under this Type Mark (n/a) |

## Worksharing

On a workshared model the window takes a **session lease** before it opens: it borrows a TurboSchedule lock store plus **every** lighting fixture/driver type (placed or not). If any of it is held by a teammate — or the local copy is behind central — the window doesn't open, and one message says who to ask ("…being edited by *sam.k* — ask them to sync") or to **Reload Latest**. Nothing is written in that case.

- The borrows are **held until you sync**, even after you close the window — teammates editing lighting Type Properties in native Revit see Revit's own "borrowed by" message until then. Sync when you finish a TurboSchedule session.
- A successful **Sync with Central** or **Reload Latest** closes the window (the lease is gone / the snapshot is stale); reopen to continue. If the form has unsaved edits, the sync (or a project close) first asks whether to cancel it.
- If a save's transaction still comes back rolled back (Revit borrowed something the lease didn't name), the status line says *"Revit rolled back the change — nothing was saved"* and every field stays dirty.
- On a non-workshared model none of this applies — no lock store is created.

## Dependencies

| Requirement | Purpose |
|-------------|---------|
| Placed lighting fixture and/or driver instances with a non-blank **Type Mark** | The Type Mark is the page key; types with no Type Mark are skipped |
| The spec parameters on those families (see the `FieldDef` roster) | Each roster field maps to a built-in or shared/custom type parameter; an absent one shows as **n/a** |

## Notes

- **Save is by Type Mark, re-resolved at save time.** The writer re-collects every loaded symbol by Type Mark + category when you Save (placed or not), so it writes the current membership.
- **You can't blank a ⟨varies⟩ field to unify it.** Its baseline is empty, so clearing it isn't an edit and nothing is written — unify to a value, or clear each type in Revit. A value Revit can't parse (`SetValueString` fails) is skipped, reported in the status line, and left dirty — it doesn't abort the rest of the batch.
- **Discard can't be undone by Revit.** Discarded edits were never committed to the model, so Revit's Undo can't bring them back. Discard restores each field to its loaded value — including the ⟨varies⟩ placeholder/dash for fields that started mixed.
- **Catalog # / Qty** fields accept the same Counts grammar used by TurboDocs — the **Counts syntax ↗** link on the page opens the cheat sheet.
- **Data Sheet URL** is edited one link per line (Enter, paste the next) and stored `|`-joined (`SheetListText`) — TurboDocs binds every entry as the type's cut sheet. Its **↗** opens every entry. Native Revit's URL button can't open a multi-entry value. The box grows to five lines, then scrolls; the window grows (never shrinks) to keep the Catalog rows on screen.
- **Schedule Notes** rows show a live character count to the right of each field, turning red at 80 characters to flag entries that may overrun the schedule column.
- The Fixture and Driver pages share most sections but diverge: Photometric is fixtures-only; Sub-Driver Power / Maximum Fixtures / Derating Factor / Amps Per Channel are drivers-only; DMX Bundle Size is fixtures-only. The DMX group (DMX Channels, DMX Bundle Size, Amps Per Channel) sits at the bottom of Electrical and shows as **n/a** on non-DMX families.
