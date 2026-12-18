# Changelog

All notable changes to TurboSuite are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).
Version numbers follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.7.3] — 2026-12-18

### Added
- TurboTag: shade motors (Electrical Fixtures with Role ShadeMotor) are tagged with their Circuit Number.

### Changed
- Revit 2025: the channel now builds on .NET 10, the runtime Revit 2025.5 moved to. **Requires Revit 2025.5 or later** — this build will not load in an earlier Revit 2025 update.
- TurboSchedule: Sync workbook is replaced by a read-only **Export to Excel** — each export writes a fresh, dated `.xlsx` of the model's current schedule (clean numbers as real numbers, mixed values as "(varies)"); nothing is read back into the model.
- TurboBubble: shade motors can no longer be picked (a shade takes no switchleg).
- Installer: runs on .NET Framework 4.8, so it launches on a new Windows 10/11 machine with no other .NET runtime installed.

### Fixed
- TurboBubble: with dynamic driver tags off, a linear feed no longer fails with "The line is not in the plane of view" (seen in a Revit 2024 RCP).
- TurboDMX: the fixture read uses the same Dimming Protocol membership test as placement, circuiting and zone colors.

## [1.7.2] — 2026-12-09

### Added
- TurboDocs: cut sheets bind several PDFs per type from a Data Sheet URL whose entries are joined with `|`, in order under one stamp with a bookmark per sheet; local overrides take a multi-select.
- TurboSchedule: Data Sheet URL is edited one link per line, and the open button opens every link.
- TurboDocs: Zone Schedule adds a `{zone}.1 EMERGENCY` sub-row under a paneled zone where some, but not all, fixtures have Visibility_Emergency checked.

### Changed
- TurboDocs: a cut sheet that fails to load binds a notice page naming its source instead of a blank page, and the type's other sheets still bind.

### Fixed
- TurboDocs: Counts Cover date is a real formatted date, so typing a new date no longer prints as a serial number ("PRODUCT PRICING 46368") in the Quote/Phase subtitles.

## [1.7.1] — 2026-12-07

### Added
- TurboDocs: Power Supply Lookup Table adds a Type column (the driver's Type Mark), shown only when at least one driver has a Type Mark.

## [1.7.0] — 2026-12-04

### Added
- TurboSetup: Match Coordinates to Link acquires the architect's coordinates from an Origin-to-Origin link, moves the Project Base Point onto theirs and pins the link; also a "Match coordinates" checkbox in Project Setup (on by default).
- TurboDocs: Docs Information drawer (Docs Info button) for project location, the firm's contact info and branding, and the Counts workbook's header/footer/banner images, saved as parameters on Project Information. **Older jobs need the `CDL ...` parameters added by hand**; new jobs get them from the firm template.
- TurboDocs: Load Schedule adds a By Room (Construction) strip.
- TurboZones: overloaded 4T5 modules are upgraded to the 20 A LQSE-4T20, and red tiles explain why in their tooltip.

### Changed
- TurboDocs: contractor documents say Zone / Description / Zone Schedule instead of Circuit / Load / Load Schedule.
- TurboDocs: the Settings tab is gone; company info and branding no longer come from each user's own settings, so one job's Project Location no longer prints on the next job's cover. Counts header/footer/banner images moved from the Counts tab to the drawer.
- TurboDocs: Control BOM qualifies the Shades section as priced and furnished by the shade contractor.
- TurboDocs: Control BOM and Panel Schedule share TurboZones' module allocation; the Panel Schedule flags module overloads and the BOM warns before generating.
- TurboZones: amp-heavy circuits are spread over the panel's reserved modules with the fewest red slots.
- Voltage, Dimming Protocol, Manufacturer and Type Mark match regardless of spelling variants ("24 V"/"24VDC", case and spacing, "Pure Edge"/"Pure Edge Lighting"); TurboSchedule flags mixed Type Mark spellings and offers Dimming Protocol as a pick list.

### Fixed
- TurboName: labels follow the CAD's on-screen angle, so they no longer sit off-angle from the CAD, and descriptions no longer land above their labels.
- TurboMask, TurboSetup: levels with acquired (Survey Point based) elevations no longer lift the mask or reorder levels.
- TurboZones: a red module plus an empty spare (e.g. four 4.2 A ELV circuits) is now laid out without red.
- TurboZones: one-line bottom-aligns downstream panels by their own height, so a non-head LV21 sits on its caret.
- TurboDMX: driver types whose Voltage isn't a single number are reported instead of silently dropped.

## [1.6.5] — 2026-11-30

### Fixed
- TurboDMX, TurboDALI, TurboName: saving keeps stored data that a newer TurboSuite version added, instead of deleting it. Takes effect once everyone is on this version.
- TurboDALI: a later TurboSuite update, or a save from an older version, can no longer reset a locked job's numbering lock.

## [1.6.4] — 2026-11-25

### Added
- TurboDocs: Control Package cut sheet for Wireless Pico keypads (`Model` = `Wireless Pico`).
- Storage: a project saved by a newer TurboSuite whose stored data is incompatible now refuses this build's settings saves, with a notice, instead of splitting or overwriting that data. Nothing triggers it yet; model edits are never blocked.

### Changed
- TurboSchedule: reads and writes every type sharing a Type Mark, placed or not; the header lists those types, and varies/n/a fields show a per-type breakdown on hover.

### Fixed
- TurboDocs: hybrid repeater cut sheets appear in the Control Package again.
- TurboDMX, TurboDALI, TurboName: saved data that can't be read is no longer overwritten by the next save.
- TurboSchedule: warns when the workbook path couldn't be saved because of worksharing, instead of failing silently.

## [1.6.3] — 2026-11-20

### Added
- TurboRPS: Driver Match tab links a fixture type to a driver family, a per-project hard restriction that resolves ties between driver families the matcher can't tell apart.
- TurboRPS: circuits where two driver families tie on every ranking criterion are flagged TIE, with the families and fixture types to link listed in the detail pane.

### Changed
- TurboDriver: refuses a tied circuit before any dialog or destructive step instead of silently picking the alphabetically-first family.
- TurboBubble: boxed line-based fixtures without a remote power supply are tagged and wired like static linear fixtures (tag past the bar's end, wire from that end) instead of on the tape path.
- TurboName: layer rows drop their tooltips except on role tags; role toggles show a hand cursor.

## [1.6.2] — 2026-11-04

### Added
- TurboZones: one-line shows spare Ethernet links and a processor daisy chain.

### Changed
- TurboZones: one-line labels link rows and aligns the keypad terminus with its list.
- TurboZones: Draw One-Line button matches the suite's styling.

### Fixed
- TurboDocs: PDF exports no longer fail with "The loaded license is not valid", which began with the PDFsharp 6.5.0 update in 1.6.1. TurboSuite now selects PDFsharp's AGPL license.

## [1.6.1] — 2026-11-03

### Added
- TurboDocs: Excel (By Circuit) Load Schedule export alongside the PDF.
- TurboSetup: Project Setup creates a Spaces floor plan per level (when the `AL_Spaces` template exists).
- TurboSetup: Project Setup turns on Room Bounding for the Stage 1 arch link.
- TurboTag: fixtures a run skips are listed at the end and left selected.

### Changed
- TurboDocs: Load Schedule grid shows the export's seven columns, so it previews what gets exported.
- TurboDocs: Type column dropped from the lookup table; letter columns fit their content.
- Dependencies: ACadSharp 3.8.35, PDFsharp 6.5.0.

### Fixed
- TurboTag: wall-hosted and vertical LED tape now gets tagged.
- TurboName: Rectangle/Polygon region picks work in a view with no work plane, and clicks made while busy are disabled instead of silently dropped.

## [1.6.0] — 2026-10-27

### Added
- TurboDMX: shipped on the new Controls ribbon panel — DMX loops, decoder/driver packing and addressing, placement with per-zone circuits, one-line diagram, wire legend, and numbering lock.
- TurboDALI: shipped on the Controls panel — DALI loops, per-unit `L#-##` address write-back, and a job-wide numbering lock.
- TurboDALI: room-order auto-sort with a per-zone manual override for intra-zone addressing.
- Worksharing: every writing command borrows what it will change up front and, if a teammate holds it or the model is behind central, writes nothing and says who to ask or to Reload Latest.
- TurboFixtureFilter: Scripts keybind that narrows the current selection to Lighting Fixtures.
- TurboHighlight: Scripts keybind that toggles the active plan view's room highlight.
- TurboRPS: Driver Match tab for design-time driver↔fixture checks.
- TurboZones: Draw One-Line button enabled.
- TurboZones: HQP7-RF Clear Connect Type X gateway as a BOM accessory with cut sheet; CCX accepted as a Dimming Protocol.
- TurboSchedule: Dimming Protocol drop-down drawn from the accepted vocabulary.
- TurboNumber: Room Order sidebar clear button and drag auto-scroll.

### Changed
- TurboBubble, TurboTag, TurboWire, TurboMask, TurboDriver, TurboName, TurboDMX: placement offsets scale with the plan view scale (unchanged at 1/4" = 1'-0").
- TurboZones: one-line shade panels labeled with the panel breakdown's recommended names.
- TurboDMX: devices placed on the plan's level; warns when a placed decoder's driver is missing.
- TurboWire: linear end-to-end routing only for fixtures above a minimum length.
- App: TurboCompact moved into the Scripts pulldown; 16px ribbon icons remapped to first letters, with a shared Scripts icon.

### Fixed
- TurboBubble, TurboWire: re-run cleanup limited to the placement view, so a re-run in a duplicate view no longer deletes another view's tags and wires.
- TurboName: re-run no longer stacks a room name on a ceiling height.
- TurboSchedule: a save rolled back by worksharing is reported instead of shown as saved.

## [1.5.5] — 2026-10-15

### Added
- TurboZones: control one-line now lists located keypads and per-motor shades, fans wireless keypads per repeater, and draws repeater stamps.
- TurboZones: warns when a wireless keypad is circuited to no repeater.
- TurboMask: line-based family footprints (tape/linear fixtures) reconstructed as detail-line overlays.
- TurboWire: wireless keypads wired to hybrid repeaters via Controls circuits.
- TurboNumber: unanimous room locations lock, with a deliberate override escape hatch.
- TurboSchedule: the type header shows the current type's family name.

### Changed
- TurboSuite: circuit/loop "Zone" renamed to "Location" (the Control Zone parameter is unchanged).
- TurboZones: Clear Connect links sized per repeater-location, with CC-A links on their own processor.
- TurboZones: one-line node spacing unified on a measured per-gap center-to-center; 120V feed run lengthened to 2'-6".
- TurboZones: the DALI module and its warning filed under Modules, not Accessories.
- TurboZones: Draw lands on the one-line diagram (sheet 1) and persists one-line/legend view IDs across sessions.
- TurboZones: one-line references point at the Lutron reference sheets.
- TurboName: the pick-loop hint promoted to a prominent callout, with a note on view-scoped Escape.
- Shades: shade motors identified by the TurboSuite Role parameter instead of family name.

### Removed
- TurboZones: RF/WIRED line-style keys dropped from the wire legend.

### Security
- Core: System.Security.Cryptography.Pkcs pinned to the patched 8.0.2.

## [1.5.4] — 2026-10-02

### Added
- TurboZones: Lutron control one-line diagram (Section 2) — discrete-symbol renderer with per-head panel routing, 42" × 30" pagination, per-head Ethernet stubs, and a wire legend.
- TurboDocs: Counts Worksheet freeform per-row Notes column.

### Changed
- TurboDocs: Load Schedule "Driver" column renamed to "Supply".
- TurboSchedule/TurboDocs: Data Sheet URL opens local and UNC paths like native Revit.
- TurboName: auto-generate warns before under-seeding a multi-building view, and refuses actions issued from a view other than the launch view.

### Fixed
- TurboDocs: Freight is excluded from the Counts Quote client markup.

## [1.5.3] — 2026-09-23

### Added
- TurboDocs: Load Schedule now offers three formats via a single **Format** radio — By Circuit, By Circuit (Construction) 8.5" × 28.5" strip, and By Room.
- TurboDocs: INCLUDED/ABOVE Unit Cost sentinel on the Counts Quote.

### Changed
- TurboZones: convention-based link packing (Section 1).
- TurboDocs: Counts tariff is a flat manufacturer dollar amount, not a percentage.

### Fixed
- TurboNumber: prune stale room names from the Room Order on open.

## [1.5.2] — 2026-09-18

### Added
- TurboNumber: project-wide room order — edited in a window sidebar and seeded from every Space/region — that sorts the keypad grid and drives a Circuit Numbers **Sort by Room** reordering of a switchboard panel's slots.
- TurboDocs: Control Package cut sheets on the Cut Sheets tab.
- TurboDocs: Client Ea./Ext. columns on the Counts Quote, with a global markup.

### Fixed
- TurboNumber: by-design unpaneled circuits are excluded from the Circuit Numbers summary.

## [1.5.1] — 2026-09-15

### Added
- Guide: Lighting Family LOD reference page; Pages restructured into a documentation hub.

### Changed
- TurboSchedule: Counts syntax help link points at `counts.html` after the Pages hub move.

### Fixed
- TurboDocs: Legacy Counts export forces the qty to `1` for linear Type Marks — the `{ft}ft{in}in` length token is the whole run to purchase, so the instance count no longer multiplies it (e.g. 14 × 140'-4").
- TurboDocs: Counts Worksheet matches previous qty by catalog number instead of slot.

## [1.5.0] — 2026-09-11

### Added
- TurboNudge: new command — slides a point-based keypad family to exactly 5" from a picked corner; first entry in the Tools panel Scripts pulldown, with a TN shortcut.
- TurboSchedule: per-project Excel round-trip (one Sync workbook button) so non-Revit designers can author fixture/driver specs in `.xlsx`; the workbook is source-of-truth for spec fields.
- TurboWire: end-to-end wire routing for linear fixtures.

### Changed
- Family classification is now driven by a `TurboSuite Role` type parameter authored into each family, replacing all name-matching — families can be renamed and reorganized without breaking classification. **Requires the updated families (carrying the Role parameter) to be reloaded into each project; a family without a Role is no longer recognized.**
- TurboBubble: dedicated wall-aware switchleg placement for picture lights, with the wire anchored to the measured room depth; switchleg wire also anchored at the linear-fixture end.
- TurboSetup: landing menus replaced with a suite-styled launcher window.
- TurboDriver: prefers the smallest-rated driver on a packing tie.
- TurboDocs: shade circuits dropped from the Load Schedule (shared shade-circuit classifier).
- Dependencies: bumped ClosedXML, ACadSharp, and the test SDK; pinned System.Text.Json to the net8 line.

### Fixed
- TurboName: fixed a modeless-window lock on Revit 2024 (a null `Application.Current` dropped completion callbacks).
- TurboMask: places a per-type stamp for multi-type fixture families.
- TurboSchedule: treats ratio units (lm/W, W/ft) as bare scalars in the Excel round-trip.

### Removed
- Settings dialog: removed the family-name classification section — classification now lives in the families via the `TurboSuite Role` parameter. The `FamilyNameSettings` subsystem (model, cache, storage service) is gone.

## [1.4.3] — 2026-08-24

### Added
- TurboSnoop: selection-aware host report — select a hosted family to see what it is hosted to, with a churn/orphan risk tier.
- TurboSchedule: remembers the last-selected Type Mark across reopens; adds a footer Close button.
- TurboDocs: stamps the release date (yyyy.MM.dd) on footered deliverables.
- TurboDALI (experimental, gated off in shipped builds): drag-to-reorder a loop's member zones; driver/decoder device coloring in the Control-Zone overlay.

### Changed
- TurboDocs: two-level Panel Schedule PDF bookmarks (Location > Panel).
- TurboDocs: Load Schedule reads RELAY for switched loads.
- TurboDocs: revised default Power Supplies spec notes.
- TurboZones: shorter BOM subsystem warnings so they fit unscrolled; full-row highlight for the active circuit in Load/Shade Names.
- TurboDALI (experimental, gated off): addresses per addressable unit rather than per circuit.
- TurboDMX (experimental, gated off): one electrical circuit per Control Zone.

### Fixed
- TurboDMX (experimental, gated off): suppress the expected over-amp warning on zone circuits.

### Security
- TurboDocs: migrated PDF generation from PdfSharpCore to PDFsharp 6.2.4, dropping the transitive SixLabors.ImageSharp 1.0.4 dependency and its 7 GHSA advisories; the build's audit suppressions are removed. A new updater retire manifest sweeps the stale PdfSharpCore/ImageSharp DLLs from already-installed clients on their next update.

## [1.4.2] — 2026-08-18

### Added
- Revit 2026 support: a new net10.0-windows shim channel alongside the 2024 (net48) and 2025 (net8) channels; the combined installer and per-version auto-update discover it automatically.
- TurboWire/TurboZones/TurboDocs: shades as a wired subsystem — one shade per circuit onto a 35 V location, shade panels drawn per location in the Panel Breakdown, and shade panel pages plus a Shade Names tab in the Panel Schedule.
- TurboDocs: PDF outline bookmark at each Panel Schedule panel.
- TurboDALI (experimental, gated off in shipped builds): standalone DALI command — addressing engine, per-circuit `L#-##` write-back, Control-Zone overlay, a job-wide numbering lock, and its own Controls ribbon panel; DALI declaration moved off the TurboZones tab.

### Changed
- TurboWire/TurboBubble/TurboTag: derive wall and vertical-face normals and face-hosted tag offsets from the instance transform, retiring the host-face reference path — correct placement on wall- and vertical-face-hosted fixtures.
- TurboZones: pack RELAY + 0-10V loads onto one LQSE-4T5 module, with consistent module-type label casing on the pack toggle.
- TurboWire/TurboDriver: exclude shade panels from the circuit panel picker.

## [1.4.1] — 2026-08-13

### Added
- TurboZones: DALI as a panel-slot subsystem — loop declaration + storage, `DaliSolver` (loops → control-subsystem demand), a DALI loop tab, per-circuit DALI load counts, and `LQSE-2-1DALUNV-D` DIN modules + LV compartment rendered on the Panel Schedule.
- TurboZones: shades as a subsystem with QSE-IO legs; QS-link power supplies sized from the PDU budget per processor slot.
- TurboName: rebuilt as a single modeless job-setup window — CAD layer list (visibility, per-layer Line Graphics, hide-by-picking, multi-select), click-to-tag layer roles, watershed region auto-generate into FilledRegions with a Preview toggle, and per-link room-name/ceiling-height scoping.
- TurboDocs: Legacy Counts raw-CSV export beside Generate.
- TurboDocs Counts: `min=` length-token floor for made-to-length cuts.
- TurboDriver: shared circuit-info dialog; honors a `<None>` panel.
- TurboNumber: Select in Project on the Keypads and Power Supplies tabs.
- TurboWire: `<None>` panel selection, remembered as the default.

### Changed
- TurboZones: derive control links from one packer; derive module type from Dimming Protocol; unify the control BOM builder across the window and PDF; a subsystem may only silence circuits it accounted for.
- TurboDMX: route fixture membership on Dimming Protocol (not DMX channel count); cap QSE-CI-DMX interfaces at 16 per QS link; order QSE-CI-DMX by placement from the solve.
- Room detection: source runtime lookups from owned Spaces, not architect Rooms.
- TurboDriver: host drivers on the view's level and pin elevation authoritatively.
- TurboDocs: branding banners on the Counts cover sheet; logos shrunk so one fits every sheet; RPS schedule footer stripped; content-fit 8.5×28.5 lookup-table strip; Counts length tokens collapsed to a `[*]` placeholder on the Fixture Schedule; whole-foot length cuts round up to the ordered foot.
- TurboBubble: ZC chandelier bubble nudged horizontally off the fixture by default.

### Fixed
- TurboBubble: electrical switchleg placement on wall-hosted fixtures.
- Settings: cache doc-keying, missing-field defaults, atomic save, and family-list labels.
- TurboName: re-run duplicate notes (split TextNote lines on CR), door-swing arc wrap, ceiling heights rounded to the nearest inch, and auto-generate's clear scoped to the crop box.
- TurboDriver: stop naming a circuit the abort is about to discard; keep the committed split when the circuit is lost mid-run.

## [1.4.0] — 2026-07-09

### Added
- TurboSetup: graduated from experimental to a shipped command — copies levels from the linked arch model, creates Floor/RCP views with firm templates, and configures RVT link display (link-graphics path is Revit 2025-only; 2024 sets up levels/views/templates and leaves links manual).
- TurboDocs: Power Supplies driver breakdown output.
- TurboWire: circuit Room Override, single mixed-category circuits, and a voltage-mismatch guard.
- TurboSchedule: DMX type params (Channels, Bundle Size, Amps Per Channel).
- TurboRPS: recognizes DMX-decoder-controlled circuits and excludes decoders from the driver candidate pool, flagging them green as "DMX — not driver-managed".

### Changed
- TurboSetup: sweep Toposolid visibility off across all AL_ lighting templates.
- TurboMask: filter-aware wire overlays, raise selected detail lines, and a dependent-view guard.
- TurboSchedule: shared blue header bar and content background.
- Shared: SemiBold GroupBox headers across Docs, Settings, and Name; consolidated right-angle checks into `ViewOrientationHelper`.
- Deps: batch dependabot bumps (ACadSharp, System.Memory, test tooling).

### Fixed
- TurboMask: orient the masking region to the selection and fix annotation stamps in rotated views.
- TurboName: align room labels to the view crop rotation.
- TurboBubble: keep the switchleg bubble offset consistent for rotated fixtures.
- TurboDriver: stack power supplies relative to view crop rotation.

## [1.3.0] — 2026-06-30

### Added
- TurboSnoop: new read-only reporter that names the Visibility/Graphics Category → Subcategory checkboxes a linked arch family's geometry draws under, so you know which box to uncheck.
- TurboMask: new command for masking regions + per-fixture annotation stamps, with view-only detail-line overlays of the masked devices' wires drawn above the mask (real wires stay connected/hidden underneath).
- TurboSchedule: new page-per-Type-Mark form-view spec editor for lighting fixtures and drivers, unifying the two native spec schedules — with live Notes character count, Yes/No checkboxes, and clickable URL fields.
- TurboNumber: live name filter for the Keypads Room Order sidebar.

### Changed
- Ribbon: dropped the "Turbo" prefix from button labels (one line each).
- Settings: reports the loaded assembly version instead of a stale `version.txt`.
- Icons: refreshed all ribbon icons.

## [1.2.2] — 2026-06-12

### Fixed
- Auto-update: a cold network share at Revit launch (SMB connect/auth can take ~30–60 s on first touch) made the version check time out at 3 s and silently skip the update for the whole session. The check now waits up to 30 s per attempt and retries up to 3× before giving up, distinguishing a transient miss from "already current". All waiting stays off the Revit UI thread.

## [1.2.1] — 2026-06-12

### Added
- TurboRPS: rebuilt as a modeless staleness dashboard with an in-place driver-type corrector for batch-fixing stale circuit configs.
- TurboRPS: Switch ID (Number) column with search, and right-click **Defer circuit** to flag an intentionally-"wrong" config (resurfaces as REVIEW if the snapshotted config later drifts).
- TurboName: in-app CAD Room Source discovery in Settings — no AutoCAD required.
- TurboName: Pick from view shows the picked room's `value=tag` attribute pairs.
- TurboNumber: suffix co-circuit power supplies a/b/c by plan position.
- Counts: `N @ft`/`N @in` Length mode for Catalog Qty (stock-cut quantities).
- Counts: explode length-token catalogs into per-length rows on the Bid Compare sheet.

### Changed
- Counts: merged the Calc column into Catalog Qty.
- Counts: flow Qty Override into the Bid Compare baseline; Worksheet Δ stays raw-vs-raw.
- Unpinned ClosedXML to 0.105.0 and rewrote Counts IIFE LAMBDAs as LET.
- Bumped ACadSharp to 3.6.12.

### Fixed
- TurboDriver: snap the first driver's Z to the view's display plane so annotation-only supplies stay visible.
- TurboZones: persist room overrides per-circuit and fix region bleed.
- TurboZones: sort circuits naturally in panel allocation (E1, E2, … E10).
- Counts: fix Bid Compare ΔQty for CatalogQty slots.

## [1.2.0] — 2026-06-05

### Added
- Multi-version Revit support: TurboSuite now builds and ships for **Revit 2024 (.NET Framework 4.8)** alongside Revit 2025 (.NET 8) from a single shared source tree. Version-agnostic logic lives in `TurboSuite.Core`/`TurboSuite.Abstractions`; thin per-version shim projects (`Revit2024`/`Revit2025`) each emit their own `TurboSuite.dll`. Existing Revit 2025 behavior, ExtensibleStorage schemas, and parameter names are unchanged.

### Changed
- Deployment is now **per Revit version**: each version installs to `Addins\{ver}\` and isolates its auto-update state under `%LOCALAPPDATA%\TurboSuite\{ver}\`, so multiple Revit versions coexist on one machine without interfering. The network share gains per-version subfolders (`\2024\`, `\2025\`), each independently versioned and rolled back; `publish.ps1` takes a `-RevitVersion` parameter and is run once per version.
- A single combined installer auto-detects installed Revit versions and installs the matching add-in(s). **One-time migration for existing 1.1.0 users:** run the new installer's Uninstall, then Install, to move from the old flat layout to the per-version layout (see `PUBLISHING.md`).

### Fixed
- Counts: Reel/Channel Qty under-counted when stock length was fractional (e.g. 5m reels = 16.404 ft). Removed inner `CEILING` on stock length so the user-entered value is trusted as the actual usable length.

## [1.1.0] — 2026-05-29

### Added
- TurboZones: amp-aware module allocation with overload flagging — per-part-number limits (`LQSE-4A5`, `LQSE-4T5`, `LQSE-4S8`), slot-1 promotion, FFD bin-packing fallback when sequential order overloads, red overload rendering in Panel Breakdown and Panel Schedule PDF.
- TurboNumber: persist Room Order click-order badges across sessions.
- Counts: `pool=` length-token modifier for cross-instance offcut reuse (18" min reusable offcut).

### Changed
- TurboZones: default Relay loads to the `LQSE-4T5` 0-10V module; toggle for dedicated `LQSE-4S8`.
- TurboMask: extend supported categories, re-run safety, tag draw order, grouping (still gated behind `ExperimentalCommandsEnabled`).
- Counts: widen EL rep-mismatch flag to include CS-channel SKUs.
- Counts: preserve pricer cell highlights across Worksheet regeneration.

### Removed
- Counts: drop Slot column from the hidden Waste audit sheet.

### Fixed
- Counts: Worksheet freeze-column pane and Changes-sheet Type Mark sort.
- TurboNumber: drag-down index bug in Room Order.

### Infrastructure
- `publish.ps1`: pre-flight check that CHANGELOG.md has an entry for the publishing version.

## [1.0.3] — 2026-05-27

### Changed
- Counts: revamp length tokens — unit-suffix format (`{xx"}`, `{xxIN}`, `{xx'}`, `{xxFT}`, `{xx'-xx"}`, `{xxFT-xxIN}`) with feet-only variants that truncate (integer divide by 12).

### Fixed
- Counts: `sizes=` length-token modifier bug in stock-stick coverage.

## [1.0.2] — 2026-05-27

### Changed
- Counts: simplify length token syntax — `{xx}` replaces the verbose `{L:in}` form.

### Infrastructure
- `publish.ps1`: tag the release commit with `v<version>` and push to origin.

## [1.0.1] — 2026-05-26

### Infrastructure
- `publish.ps1`: add UTF-8 BOM and CRLF line endings to fix a PowerShell 5.1 parse error.
- `PUBLISHING.md`: add post-1.0.0 SemVer versioning guidance.

## [1.0.0] — 2026-05-26

First public release. Eleven Revit 2025 commands plus a Settings dialog, shipped as a single `TurboSuite.dll` add-in with auto-update via a network share.

### Added

**Commands panel**
- TurboCompact (`Ctrl+Shift+S`) — remove unused materials and compact-save the active family.
- TurboTag (`TT`) — batch-place type tags on selected lighting fixtures, devices, and electrical fixtures.
- TurboWire (`WW`) — create electrical circuits and route arc/spline wires between fixtures.
- TurboBubble (`TB`) — place switchleg tag and stub wire on a fixture.
- TurboDriver (`TD`) — deploy power supplies for selected RPS fixtures.

**Utilities panel**
- TurboName — assign CAD room names and ceiling heights to filled regions, with optional region auto-generation from CAD wall lines.
- TurboZones — manage circuit load names and visualize dimmer-panel load distribution.
- TurboNumber — modeless window for managing circuit numbers, keypad Switch IDs, and power-supply Switch IDs.
- TurboRPS — review power supply assignments across all RPS circuits.
- TurboDocs — tabbed document generation: fixture/RPS schedules, cut-sheet PDF merging, control BOM PDF, load schedule PDF, panel schedule PDF, cover/notes PDF.

**Settings panel**
- Settings — configure family-name / CAD-source / general settings stored in project ExtensibleStorage.
- TurboTab — toggle document tab coloring per project.

**Workflow support**
- All commands support both 3D hosted-family workflows and 2D drafting (unhosted families placed over linked CAD).

### Infrastructure
- Auto-update on Revit launch via `%LOCALAPPDATA%\TurboSuite\config.json` → network share → staged install applied by `TurboSuiteUpdater.exe` after Revit exits.
- Standalone `TurboSuiteInstaller.exe` for first-time install and uninstall.
- .NET 8.0-windows, x64. Requires Revit 2025.

### Known limitations
- Switch Systems (`OST_SwitchSystem`) cannot be created or modified via the public Revit API. TurboDriver sets the `Switch ID` parameter; users create switch systems manually.
- `PanelScheduleView.IsSlotGrouped` is read-only — no `GroupCircuits`/`UngroupCircuits` API exists.
- `SixLabors.ImageSharp 1.0.4` (transitive via `PdfSharpCore`) carries known unfixed CVEs. Accepted for 1.0.0 — only user-chosen logo files are processed. Upgrade tracked post-1.0.
- Single Revit version. 1.0.0 targets Revit 2025 only. Multi-version support (2024/2026) is post-1.0.

### Install
See [README.md](README.md#installation).

### Security
See [SECURITY.md](SECURITY.md).

[1.7.3]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.7.3
[1.7.2]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.7.2
[1.7.1]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.7.1
[1.7.0]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.7.0
[1.6.5]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.6.5
[1.6.4]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.6.4
[1.6.3]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.6.3
[1.6.2]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.6.2
[1.6.1]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.6.1
[1.6.0]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.6.0
[1.5.5]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.5.5
[1.5.4]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.5.4
[1.5.3]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.5.3
[1.5.2]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.5.2
[1.5.1]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.5.1
[1.5.0]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.5.0
[1.4.3]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.4.3
[1.4.2]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.4.2
[1.4.1]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.4.1
[1.4.0]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.4.0
[1.3.0]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.3.0
[1.2.2]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.2.2
[1.2.1]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.2.1
[1.2.0]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.2.0
[1.1.0]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.1.0
[1.0.3]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.0.3
[1.0.2]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.0.2
[1.0.1]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.0.1
[1.0.0]: https://github.com/CDLTG/TurboSuite3D/releases/tag/v1.0.0
