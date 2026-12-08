# TurboDocs

Tabbed document generation utility. Eight output tabs: **Cover** (cover page and general/control notes PDF), **Schedule** (fixture schedule PDF), **Power Supplies** (RPS schedule, switch ID lookup table, and driver breakdown PDF), **Cut Sheets** (spec sheet PDF merging), **Control BOM** (control system bill of materials PDF), **Zone Schedule** (one row per controlled zone: number, description, dimming, fixtures, supply, watts), **Panel Schedule** (dimmer panel breakdown PDF), and **Counts** (fixture-quantity export for quoting). The footer's **Docs Info** button slides out a **Docs Information** drawer over the tabs (see below).

Entry `DocsCommand.cs`; PDF/render services in `Shim/Docs/`, pure builders/resolvers and workbook IO in `Core/Docs/Services/` (unit-tested). Font resolution via `Core/Docs/Services/PdfFontResolver.cs` (see Dependencies).

## Docs Information

The **Docs Info** footer button slides a **Docs Information** drawer over the tabs from the left: *what the documents print*. It closes via its ✕, a click on the dimmed tabs, Esc, or the button again; Generate is disabled while it is open. The values are **shared parameters on the model's Project Information element**, carried by the firm template, so each job keeps its own (the old per-user JSON printed the last job's location on the next job's cover). They are not facts about the building — Address/Phone/Email are the firm's, printed in the document footers.

Three sections:

- **Project** — **Name** and **Number** are Revit's own Project Information fields, shown **read-only** (they print on every page; tooltip: edit in Manage › Project Information). **Location** is ours. **Date** defaults to today and is never saved.
- **Company** — the firm's contact info and branding. Defaults come from the firm template; edit in the drawer only for an intentional per-job change, which affects that project alone (never the template or other jobs). The drawer itself doesn't say so — this is a convention, not a UI hint.
- **Counts** — the Counts workbook's branding, also from the template. A separate set because the Company images are **PDFs** (drawn as vectors in the PDF documents) and Excel can embed only **PNG/JPEG**: Browse offers only those, and any other extension shows a red *Must be PNG or JPEG*.

| Parameter | Type | Section | Feeds |
|-----------|------|---------|-------|
| `CDL Project Location` | Text | Project | cover page, Counts workbook |
| `CDL Company Address` | Text | Company | company footer on every PDF |
| `CDL Company Phone` | Text | Company | company footer |
| `CDL Company Email` | Text | Company | company footer |
| `CDL Company Website` | URL | Company | company footer |
| `CDL Company Logo` | URL | Company | header logo |
| `CDL Company VBanner` | URL | Company | cover vertical banner |
| `CDL Company FBanner` | URL | Company | cover footer banner |
| `CDL Counts Header` | URL | Counts | workbook print header (Quote, Phase 1/2/3) |
| `CDL Counts Footer` | URL | Counts | workbook print footer (Quote, Phase 1/2/3) + Cover bottom banner |
| `CDL Counts Banner` | URL | Counts | workbook Cover vertical banner (top-left) |

All eleven are **instance** parameters bound to the Project Information category (names in `ParameterNames`; the field model, grouping, change rule and path normalization are the pure `Core/Docs/Models/DocsInfoFields.cs`, oracle-tested). The URL type only adds Revit's click-to-open "…" button; values are still `String`. Image paths point at the **network share** (each has a **Browse…** button); a value pasted with Explorer's "Copy as path" quotes or as a `file://` URI is reduced to a plain path (`ToImagePath`, applied when the drawer closes). TurboDocs works on the values in that display form (`Normalized`), so opening and closing the drawer never rewrites a template value stored in another spelling — only a real edit is written. Website and the six images show a status — *Not set*, *File not reachable*, *Must be PNG or JPEG* (Counts only), or *Not in Project Information*. Notes are styled by meaning: grey italic for an incomplete job (*Not set*, *Not in Project Information*), red only for a real problem (*File not reachable* — a path that points at nothing — or a Counts image the workbook can't embed; the extension check is cheap, so it runs as you type). The file check runs on drawer open and after Browse, never per keystroke (a share `File.Exists` can stall).

**Writes.** `DocsInfoParameterService` (`Shim/Docs/Services`) writes only the fields whose trimmed value changed: on drawer close and again on window close (the window's `Closing` handler, so the title-bar ✕ saves too). Each write borrows the `ProjectInformation` element (`WorksharingLease`), sets the fields in one transaction ("TurboDocs: Docs Information", one undo entry) and honors the commit (`CommitGuard`). The write runs from WPF handlers inside the modal `ShowDialog()`, which is still API context (TurboSpike-confirmed, Revit 2026), and `DocsCommand` returns `Succeeded`, which keeps it. Blocked or rolled back → the typed values still print for this session, the footer shows the error, and a failure at window close is reported in a TaskDialog after the window closes.

**Missing parameters.** There is no fallback: a job not started from the current template gets the parameters added by hand (Manage › Project Parameters → add from the shared parameter file → fill values). Until then each missing field is disabled with a "Not in Project Information" note (its tooltip names the parameter to add), nothing is written, and the PDFs (or the Counts workbook) go without that info. The values in the old JSON (`DocsSettings.LogoFilePath`, `CountsHeaderImagePath` etc.) are no longer read or migrated; they stay in the file, untouched, so a rolled-back build still finds them.

## Schedule Tab

Generates a fixture schedule PDF from lighting fixture type parameters.

**Layout overhaul (dev-only).** `SchedulePdfServiceV2` is an independent fork of `SchedulePdfService` (landscape pages so far) for reworking the format without touching the shipped layout. A **Layout: Current / New (experimental)** radio, shown only when `ExperimentalCommandsEnabled`, picks the renderer (persisted as `DocsSettings.ScheduleUseNewLayout`, ignored with the gate off); New defaults the file name to `… Fixture Schedule (New).pdf` so both can sit side by side.

### Layout

Each fixture entry is a card-style block:
- **Type Mark** in a bordered box on the left (font auto-shrinks for long marks)
- **Catalog Numbers** (pipe-separated, bold) on the first line — Counts length tokens (`{xx"…}`) collapse to a generic `[*]` placeholder here, since this consumer-facing type-level row has no single instance length
- **Manufacturer**, **Description**, **Description2** on lines 2–4
- Three spec sections to the right, each compacting independently (empty values shift remaining values up):
  - **Mechanical**: Finish, Listings, Mounting
  - **Electrical**: Dimming, Wattage, Voltage
  - **Photometric**: Lumens, CCT, CRI
- **Schedule Notes** below (en-dash bulleted, with word wrapping)

Spec columns are positioned globally — gaps adapt to the widest content across **all** entries so columns stay vertically aligned; Type Mark, Catalog Numbers, Manufacturer, and Descriptions auto-shrink to fit.

Entries are grouped by **Classification** (alphabetically, empty classification at bottom) with a header and rule line per group.

### Variant Collapsing

Multiple families that share a Type Mark (e.g. `Tape` / `Tape (Arc)` / `Tape (Hook)` for different geometric variants of the same spec) are collapsed to one row when every spec field matches. "Share" means Type Mark **identity** (`TypeMarkText`: trim + case-insensitive — `A1` and `a1 ` are one type, everywhere in TurboDocs); a merged row prints the group's most common spelling. The spec-field comparison itself (`SpecFieldsMatch`) stays raw on purpose — it exists to surface spelling differences. If any field differs, all variants stay as separate rows and are tinted amber in the grid with a tooltip — a hint to reconcile the parameters in Revit before generating the schedule.

A **Specification Notes** block is appended after all fixture entries — up to 6 numbered notes (e.g., contractor instructions, approval requirements). Notes are editable in the UI with sensible defaults and persist across sessions. Empty notes are omitted and the remaining notes renumber sequentially.

### Page Formats

- **8.5" x 28.5"** — construction document strip (default)
- **8.5" x 11"** — standard letter

Page breaks never split a fixture entry. Classification headers are kept with at least one entry. Headers (project name, subtitle, note, logo) repeat on every page. Footer (release date left-aligned in `yyyy.MM.dd`, company info centered, page numbers right-aligned) appears on letter format only — the 8.5" × 28.5" construction strip is a field reference, not a deliverable, so it ships unfooted. The release date (the shared `HeaderDate` cut sheets stamp in their header) is stamped on every footered deliverable — RPS schedule/lookup/breakdown, Control BOM, Zone Schedule, and Panel Schedule — mirroring the page-number position; the unfooted construction strips and the Cover/Notes package are unaffected.

### Parameter Mapping

| Schedule Field | Revit Parameter |
|---------------|-----------------|
| Classification | Classification (groups entries in PDF) |
| Type Mark | ALL_MODEL_TYPE_MARK (built-in) |
| Catalog #1–6 | Catalog Number1–6 |
| Manufacturer | ALL_MODEL_MANUFACTURER (built-in) |
| Description | ALL_MODEL_DESCRIPTION (built-in) |
| Description 2 | Description2 |
| Finish | Finish1 + Finish2 (concatenated) |
| Listings | Listings and Ratings |
| Mounting | Mounting |
| Dimming | Dimming Protocol |
| Wattage | Power (displayed as W; W/ft if Linear Power > 0; hidden if 0) |
| Voltage | Voltage (hidden if both Wattage and Lumens are 0) |
| Lumens | Lumens (displayed as lm/ft if Linear Power > 0; hidden if 0) |
| CCT | Correlated Color Temperature (CCT) |
| CRI | Color Rendering Index (CRI) |
| Notes 1–6 | Schedule Notes1–6 |
| (linear detect) | Linear Power (instance param; > 0 triggers W/ft and lm/ft display) |

Embedded line feeds (alt+0010) in parameter values are replaced with ", " for single-line display.

## Zone Schedule Tab

Generates a zone schedule from electrical circuit parameters, in one of five formats chosen by a single **Format** radio row: **By Zone**, **By Zone (Construction)**, **By Room**, **By Room (Construction)** (all PDF), or **Excel (By Zone)**. Contractor documents say **Zone** for the circuit number and **Description** for its load name (a contractor reads "circuit" as a breaker branch circuit); code identifiers (`LoadsFormat.ByCircuit`, `LoadsCircuitModel`, …) keep the old words. The tab always produces exactly one document, so page size stays folded into the one Format choice rather than a separate Page Size row — contrast the Power Supplies tab, whose checkboxes merge several outputs into one PDF and where Large applies to all of them.

### Layout

Seven-column table: **Zone | Description | Dimming | Fixtures | Qty | Supply | Watts**. The tab's on-screen grid shows the same seven columns in the same order (a preview of the export, not a separate summary), so a column change lands in all three places: `LoadsTab.xaml`, `LoadsPdfService.Headers`, and `LoadsWorkbookService`. The circuit's resolved room is not a column anywhere; it only drives By Room grouping. Columns are content-fit with **Description** taking the page remainder (ellipsis-truncated); headers repeat per page. Behavioral rules: `<unnamed>` circuits display as `<...>` (`ZoneNumberText.Display`, shared with the Power Supply Lookup and Driver Breakdown); `Feed Through Lugs` circuits are excluded; **shade circuits are excluded** (`ShadeCircuitClassifier.IsShadeCircuit` — the same drop TurboZones' lighting collector makes) — a shade is modeled only to carry a control circuit + BOM, not as a designed electrical load, so it has no accurate wattage and stays off the zone schedule. Shade breakers still appear on the **Panel Schedule**.

### Format options

- **By Zone** (default) — a single flat table on letter, natural zone-number sort, `<...>` pinned to the bottom. Default file name `{Project} Zone Schedule.pdf`.
- **By Zone (Construction)** — the same flat By-Zone list rendered as an **8.5" x 28.5" construction strip**, modeled on the Power Supplies lookup strip: **content-fit columns** (Description measured like every other column, no page remainder) so the strip width follows the data, a one-line "ZONE SCHEDULE" title over a rule (no logo, no verify note), condensed rows with alternating shading, and **no footer** — a flush field reference, not a branded deliverable. Overflow starts a fresh strip. Rendered by `LoadsPdfService.GenerateByCircuitConstruction`, deliberately independent of the letter path so shipped output is untouched. Default file name `{Project} Zone Schedule (Construction).pdf`.
- **By Room** — circuits grouped into room sections under gray subheader bands (room name + section total wattage), mirroring how the Lutron software groups its load schedule. Each room band is boxed (Panel-Schedule style, closed per page segment) with per-room column headers; the lighter column-header rule distinguishes it from By Zone's heavier one. Default file name `{Project} Zone Schedule by Room.pdf`, so the exports co-exist in one folder.
- **By Room (Construction)** — the same room sections in the By-Zone strip's layout (shared strip helpers in `LoadsPdfService`; `GenerateByRoomConstruction`). Utilitarian, not the letter version's bands and boxes: column headers **once per strip**; each room under a compact header row the height of a data row (bold uppercase room name left, room total in the Watts column, left-aligned with the row watts, a darker rule beneath; `(No Room)` prints no watts — the RPS strip's classification-header precedent); alternating shading **restarts per room**; a small gap between rooms; no boxes, bookmarks or footer. The Watts column also fits the bold room totals, and an over-long room name widens Description so it never runs into the total. **A room never splits across strips** — if it won't fit in what's left, it moves whole to the next strip; only a room taller than an entire strip splits, keeping its header with at least one row and continuing under a `ROOM (continued)` header. Expect more strips than By Zone for the same job: every room costs a header row plus the gap, and keeping rooms whole leaves blank space at strip ends. Default file name `{Project} Zone Schedule by Room (Construction).pdf`.
- **Excel (By Zone)** — the same By-Zone list and seven columns written to `.xlsx` (`LoadsWorkbookService`, ClosedXML): one `Zone Schedule` sheet, bold frozen header row with an autofilter, auto-fit columns, no branding. Cell types are explicit so Excel can't corrupt them: every column is text except **Watts**, a rounded number under a `0 "W"` format (reads like the PDF, still sums); **Zone** is also formatted `@` so a `1-12` stays text when re-typed, and its data range carries an `<ignoredErrors numberStoredAsText>` entry patched into the saved sheet XML (ClosedXML has no API for it), so a text `12` shows no green triangle without splitting the column into number/text halves for sort and filter. **Qty** is a number for point-only circuits (a bare count as text trips Excel's "Number Stored as Text" flag) and the display string for linear/mixed (`34.5'`, `12 + 34.5'`), with the whole column left-aligned so the two line up. A target workbook already open in Excel is caught up front (`FileLockHelper`) with a close-it status message. Default file name `{Project} Zone Schedule.xlsx`.

Persistence: the five states map onto three `DocsSettings` flags — `LoadsByRoom` (grouping), `LoadsUseLargeFormat` (construction strip), `LoadsExportExcel` (always written alone); all false = By Zone, `LoadsByRoom` + `LoadsUseLargeFormat` = By Room (Construction) — so each radio round-trips on its own. A build older than By Room (Construction) reads that pair as plain By Room, because it checks `LoadsByRoom` first.

Room order and grouping are pure/testable in `Core/Docs/Services/LoadScheduleSectioner.cs` (oracle suite in `Tests/Docs/`): sections run **project-wide Room Order** (the shared `RoomOrderStorageService` primitive) first, then resolved-but-unordered rooms alpha, then a trailing **(No Room)** for circuits with no resolvable room; within each section, natural circuit-number sort. Each circuit's room is stamped by `LoadsCollectorService` via the shared resolver (per-circuit override → first load-fixture's Space → 2D region), the same one TurboZones/TurboNumber use, so the three agree on room names. The `LoadsPdfService.ColumnHeadersPerRoom` field (`static readonly`, so flipping it leaves neither branch tripping CS0162) toggles the By-Room column headers between per-room (default) and once-per-page.

**Fixtures column** — smart Type Mark combining:
- All same Type Mark → show as-is
- Different Type Marks with shared alpha prefix → combine with `#` (e.g. `AS2, AS3` → `AS#`)
- Mixed prefixes → show all alphabetically (e.g. `AR3, AS2, AS3` → `AR3,AS#`)

**Qty column** — point-based fixtures sum to integer count; linear fixtures sum to total feet (e.g. `38.5'`)

**Emergency sub-row** — a zone where **some, but not all**, of its load fixtures (Lighting + Electrical Fixtures, Type Mark or not) have the `Visibility_Emergency` Yes/No instance parameter checked (the one that shows the emergency symbol; absent = not emergency) prints a marker row directly after it: **Zone** `{zone}.1`, **Description** `EMERGENCY`, **Dimming** `EM`, **Fixtures** the emergency fixtures' Type Marks only (same combining rules), and **Qty**, **Supply** and **Watts** blank (empty cells in Excel, not 0). A zone that is all emergency prints as a regular zone — the drawing carries that elsewhere — and an unpaneled `<...>` zone (local switching, DMX/DALI) never gets a sub-row (`HasSubRow`). Always on, in all five formats and the grid; zone-schedule only. The sub-row is an ordinary row (its own shade band on the strips, may split from its parent at a page break) and adds 0 W to room totals. It never sorts on its own number: every path sorts the real zones and then inserts sub-rows after their parents (`Core/Docs/Services/LoadsEmergencySubZones.Expand`, also applied inside `LoadScheduleSectioner`), so several `<...>` zones or a `102-1` sibling can't separate a sub-row from its parent. The collector stamps `LoadsCircuitModel.HasEmergencySubZone`; oracle suite in `Tests/Docs/LoadsEmergencySubZonesTests.cs`.

**Supply column** — Switch IDs from remote power supplies (`OST_LightingDevices`), with consecutive suffix combining (e.g. `X04a,X04b,X04c,X04d` → `X04a-d`). Headed "Supply" (not "Driver") because a remote power supply may be a transformer or other non-driver unit.

### Parameter Mapping

| Field | Source |
|-------|--------|
| Circuit Number | RBS_ELEC_CIRCUIT_NUMBER |
| Load Name | RBS_ELEC_CIRCUIT_NAME |
| Dimming | The control a load *needs* (a purchasing signal), not the module the BOM allocates. Raw Dimming Protocol aggregated across the circuit's fixtures (`MLV`, `ELV; 0-10V`) — **except `RELAY` dominates**: a Switch-type wall device (authored `Dimming Protocol = RELAY`, its Dimmer-type siblings left blank so the fixtures' protocol passes through) or a relay-authored fixture forces the whole circuit to read `RELAY`, so a dimmable fixture switched on/off shows `RELAY` ("buy a switch"), not its latent `ELV` ("buy an ELV dimmer"). Loads-only, via `Core/Docs/Services/LoadsDimmingResolver` — the control BOM and panel breakdown are unaffected (switched circuits are excluded there by `ZonesCircuitData.IsWiredToSwitch`). |
| Fixtures | ALL_MODEL_TYPE_MARK (from OST_LightingFixtures + OST_ElectricalFixtures) |
| Qty | Element count or Linear Length sum |
| Supply | Switch ID (from OST_LightingDevices on circuit) |
| Watts | RBS_ELEC_APPARENT_LOAD |
| Emergency sub-row | `Visibility_Emergency` (Yes/No instance param on the circuit's fixtures; read-only) |

## Panel Schedule Tab

Generates a dimmer panel schedule PDF from TurboZones panel breakdown data. Each panel starts on its own page so pages can be separated and distributed. The PDF outline is a two-level tree mirroring the Panel Breakdown grouping: a `Location {n}` parent node (opened, so viewers render it expanded) with each of that location's panels nested beneath as `Panel {name}` — lighting panels then shade panels, matching page order. Both are set before a panel's first `StartNewPage` and consumed there (`pendingLocationBookmark` non-null only on a location's first panel, where the parent is created and remembered in `currentLocationOutline`; `pendingPanelBookmark` on every panel); a panel spanning continuation pages is bookmarked once, at its first page (continuation `StartNewPage` calls leave both null).

### Layout

Hierarchical structure per panel:
- **Panel header** (dark band) — panel name, part number in brackets, total panel wattage
- **Module sections** (boxed) — module number, part number, total module wattage in header; per-slot load rows underneath with empty slots marked "— spare —"

**Overload flags** come from the allocator, never re-judged here: a row is red (bold red on pale red) when `ModuleResult.Overloads` has a slot entry for it, and a module over its **total** amp limit gets a pale red header, red text and a ` — exceeds {limit} A module total ({total} A)` suffix (` — over {limit} A total` when the long form would collide with the watts label; `ModuleTotalOverload`). Load names and displayed watts still resolve through the circuit-number lookup, which is first-wins on a duplicate number; the flags never do.

Five-column table per module: **# | Description | Zone | Dimming | Watts**

The **Dimming** column reports the slot's **load** protocol, not the module's type — the module header already names the module. These differ whenever the protocol→module map is not the identity: an MLV load on an `LQSE-4A5` reads `MLV`, because forward vs. reverse phase is a per-output decision that printing `ELV` on every slot would erase. Values come from `ModuleResult.SlotProtocols`, captured during allocation (parallel to `CircuitNumbers`, so slot-1 promotion reorders both together) rather than looked up by circuit number, which Revit does not guarantee unique.

Modules never split across pages. When a panel's modules span multiple pages, the panel header repeats with "(continued)". Panel wattage is calculated from rounded module totals to avoid rounding discrepancies.

A **subsystem-placed module** (the DALI DIN module, `ModuleResult.OrderedBySubsystem`) renders differently: its slot is a *loop*, not a circuit list, and its `ModuleCapacity` is a 64-address bus cap, not panel slots. So it draws one row (`Description = "Loop N (x/64 addresses)"`) with no spare padding, a dashed `Total Wattage: —`, and a red row when the loop exceeds one bus — never the 64-spare block a naive read would produce.

Each panel page leads with an **LV-compartment block** listing the interfaces the designer sited there (Processor / QSE-IO / QSE-CI-DMX) as part number + description. Interfaces only — no served-zones column (no compartment→zone linkage exists, and one-panel-per-page makes the page itself the location). Nothing draws for an Empty compartment.

### Shade panels

Each recommended **QSPS-10PNL** also gets its own page, appended within its location **after** the lighting panels and continuing the letter run (…`1-C` lighting, then `1-D`, `1-E` shades) — page order is location number, then lighting panels, then shade panels. Same dark header (`PANEL 1-D [QSPS-10PNL]`) but **no wattage** (a Sivoia QS motor is not a VA dimming load), and a **three-column** table — **# | Description | Zone** — one row per shade output, padded with "— spare —" to the fixed ten. The Dimming/Watts columns are dropped: a QS motor has neither. **Zone = output** — each shade circuit carries one motor, so `Description` is the shade circuit's load name (built in the TurboZones **Shade Names** tab, `ROOM - comment`) and `Zone` is the number Revit assigned when the shade was powered to its panel. A shade panel is always ≤10 rows, so it never needs a continuation page.

The outputs come from the shade circuits themselves, bucketed into panels of ten by `ShadeSolver.PanelFills` — the **same** per-location count the BOM sums (`PanelsForLocation`) and the visualizer tiles use — so the rows drawn, the tiles shown, and the QSPS-10PNL quantity ordered can never disagree (pinned by `ShadeCircuitBucketingTests`).

### Data Source

Built from `ControlAllocationSource.Build` (`Shim/Zones/Services`), the **same** re-derivation the Control BOM uses and the TurboZones window reads its inputs through, so none of them can disagree about what a panel holds: `PanelAllocationService.BuildPanelBreakdown` with saved TurboZones settings (brand via `BrandConfig.Resolve`, panel size overrides, the Relay+0-10V flag) plus the control-subsystem demands (`CollectDemands` — DMX/shades/DALI), the DALI placement map (`LoadDaliModulesByZone`), and the shade circuits (`ShadeCircuitCollectorService`, which drive the shade pages' rows), then `SpecialDeviceRestore` (Core) reapplies the saved LV-compartment device choices. Circuit wattage is read from `RBS_ELEC_APPARENT_LOAD`.

## Power Supplies Tab

Generates documentation for remote power supplies (`OST_LightingDevices`) with three independent output checkboxes — **RPS Schedule** (type-level specification schedule), **Lookup Table** (switch ID to circuit mapping), and **Driver Breakdown** (per-circuit sub-driver packing). Any combination merges into one PDF in that reading order.

### RPS Schedule

Same visual format as the fixture schedule but with two spec sections: **Capacity** (Power, Sub-Driver, Max Fixtures) and **Electrical** (Dimming, Voltage). Supports classification grouping, specification notes, and small/large page format. Like the fixture schedule, the 8.5" × 28.5" construction strip drops the footer (letter format keeps it).

### Lookup Table

Compact table with columns **Number | Type | Catalog Number | Description | Zone** (`<unnamed>` prints as `<...>`; **Type** is the driver's Type Mark as entered, and the column is dropped when no driver has one), sorted by Switch ID (numeric-aware), with alternating row shading. Honors the shared page-format toggle: on **8.5" x 11"** it carries the full branded header (project name + logo), a dark column-header band with white text, and a company/page-number footer. On the **8.5" x 28.5"** construction strip it goes fully utilitarian — just the "POWER SUPPLY LOOKUP TABLE" title (no project name, no logo), plain black column headers with no band, tighter rows, and no footer — a dense field reference that starts a fresh strip when it overruns (matching the fixture/RPS schedules). The strip's columns are **content-fit** (each width measured from its header and every cell) and the overall strip width follows, so wasted horizontal gaps collapse without clipping; the title and column headers hug the separator rule from either side. Letter starts from the same content-fit widths but must fill its fixed page width, so the leftover is shared out by column weight (most to Description); if the content can't fit, it falls back to plain weighted shares with per-cell font shrink. The strip's page border is also trimmed to near-zero (a `CompactMargin` constant) so the content sits flush when it is placed on a large construction sheet.

### Driver Breakdown

The recommended driver packing users see in the TurboRPS detail pane, as a formal paginated PDF (`RPSBreakdownPdfService`). One section per RPS circuit with a driver-number-centric header (bold driver Switch IDs + type on the left, `Zone N · description` on the right — `(unassigned zone)` when the driver has no circuit), then a two-column body: the sub-driver channels with their packed fixture segments (wattage + length + split labels) on the left, and the circuit's grouped fixtures on the right. Reuses the exact TurboRPS pipeline (`RpsCircuitDataBuilder` = `CircuitCollectorService` + `DriverSelectionService`) via `RPSCollectorService.CollectBreakdown`, so the packing matches the dashboard. Circuits are kept whole on a page whenever they fit; only a circuit too tall for one page flows across pages. Letter portrait only.

### Data Source

Collects from `OST_LightingDevices` family instances with valid driver parameters (`Power > 0`, `Sub-Driver Power > 0`, power evenly divisible by sub-driver). Circuit info is read from the electrical system connected to each instance. RPS cut sheets are appended after fixture cut sheets in the Cut Sheets tab.

## Cut Sheets Tab

Downloads spec-sheet PDFs and merges them into a single bookmarked PDF. A **Package** radio (like the Cover tab) switches between two modes that share one grid, download service, and local-PDF-override machinery but differ in what they collect and how they bind:

- **Fixture Package** (default) — fixture + RPS cut sheets, **stamped** with a company header/footer.
- **Control Package** — control-parts cut sheets bound **as-is** (no stamp), one page per distinct cutsheet.

### Fixture Package

1. **Collects fixture and RPS types** — Scans placed `OST_LightingFixtures` and valid `OST_LightingDevices` for unique types with a "Data Sheet URL" parameter. Multiple families sharing a Type Mark (by identity — `TypeMarkText`) collapse to one row showing the most common spelling; saved per-row PDF paths/selection are keyed `Family|TypeMarkText.Key(mark)` and also match keys saved under an older spelling; the "primary" variant is chosen by populated URL/CatalogNumber, then by base name (token-subset of all siblings — e.g. `Tape` is preferred over `Tape (Hook)` or `Bar Tape`).
2. **Downloads or loads spec sheets** — Resolves each "Data Sheet URL" by content (`DownloadService.FetchPdfAsync`): a web URL is fetched via HTTP, while a filesystem path (UNC share, rooted local path, or `file://` URI — Explorer "Copy as path" quotes are stripped) is read from disk. Alternatively a local PDF file browsed to in the grid is used. Users can set a **default local PDF** per catalog number (gold star) that persists across projects.
   - **Several sheets per type.** "Data Sheet URL" may hold several sources joined with `|` (`https://…/spec.pdf | https://…/trim.pdf`) — they bind in order as one type, all under the same stamp. The grammar has one owner, `Core/Shared/Helpers/SheetListText` (unit-tested): `|` because it can't occur in a URL or a Windows file name, where a comma can. The local override uses the same grammar: browsing accepts a multi-select, stored `|`-joined in the same `DocsSettings` string fields (no shape change; an older build sees a non-existent path and ignores it) and bound in natural **file-name** order, since the dialog doesn't report click order. An override applies only when **every** file exists, else the row falls back to its URLs. The grid lists one line per sheet.
   - **Per-sheet failure.** A sheet that can't be fetched (or is password-protected) binds a stamped notice page naming its source in its place; the type's other sheets still bind. The status line reports it as `A1 (2 of 3)` (bare `A1` for a one-sheet type). A type with no source at all still binds one blank stamped page.
   - **Fetch cache.** Within one Generate, every source is fetched once, keyed by its cleaned text — a sheet shared by several types downloads once, and a dead link costs one timeout. Failures are cached too; nothing outlives the run.
3. **Stamps header/footer** — Adds a company header (logo, project name, date, Type Mark) and footer (address, phone, website) to every page (`CutSheetPdfService.MergeAndStamp`).
4. **Merges into one PDF** — one output file, bookmarked at each type's first page, with a child bookmark per sheet (`1 of 3`, …) when a type has several. Password-protected PDFs render a placeholder page with the source URL.

### Control Package

The control BOM is a *recommendation* (derived hardware, no placed element to read a URL from), so its cutsheet URLs are **hard-coded** in `Core/Docs/Services/ControlCutSheetUrlResolver.cs`, keyed two ways:

- **BOM hardware** (panels, modules, processors, supply, interfaces, shade panel, DALI/Crestron parts) — keyed by **part number**. Sourced by reusing the already-collected `bomData` (`BomCollectorService`). Wire harnesses are deliberately cutsheet-less (`KnownNoCutsheet`) and dropped. The Clear Connect Type X gateway (`HQP7-RF`) is a placed family but single-SKU, so it rides this path off its Accessories BOM line.
- **Keypads / hybrid repeaters** — *placed* families with thousands of color/button/engraving SKUs that share one cutsheet, so keyed by the **`Model`** parameter (1:1 with the cutsheet). Collected as distinct Models by `ControlDeviceModelCollector`, not through the BOM tally.

Rows are built by the pure `Core/Docs/Services/ControlCutSheetRowBuilder` (resolve → **collapse identical URLs to one page** whose label lists every part it covers → order: closed by BOM category, then keypads alphabetically, then repeaters → derive a stable key), then mapped onto `FixtureSpecModel` so the shared grid/commands work unchanged. Binding is `CutSheetPdfService.MergePlain` — natural-size pages, per-part bookmarks, **no stamp**; a URL that fails to download or is password-protected renders a notice page.

A part with **no URL** (a keypad/repeater `Model` not in the map; a *blank* `Model` gets no row at all) shows a greyed "— no cutsheet —" row that is **omitted from the output** but still selectable to attach a local PDF; the DALI/DMX parts (`LQSE2-1DALUNV-D`, `QSE-CI-DMX`) are mapped and only appear when those experimental features place hardware. The URL map in `ControlCutSheetUrlResolver` is the only record of these URLs (add one there when a part is added); a completeness unit test asserts every part a `BrandConfig` can emit is mapped or explicitly no-cutsheet.

### Settings

Per-user tab state (selections, local-PDF overrides, page options) is saved to `%APPDATA%\TurboSuite\TurboDocsSettings.json` and reused across all projects; company info no longer lives there (see **Docs Information**). Legacy `TurboCutsSettings.json` files are automatically migrated on first load. The two Package modes persist selection and local-PDF overrides in **separate fields** (`SelectedControlKeys` / `ControlLocalPdfPaths` / `ControlDefaultPdfPaths` vs. the fixture fields), so they never clobber each other; both are written on every save.

## Control BOM Tab

Generates a control system bill of materials PDF from TurboZones panel breakdown data.

### Layout

Three-column table: **Qty | Part Number | Description**, grouped by category with bold category headers and rule lines. Categories include Processors, Panels, Modules, Accessories, Shades, and Keypads. The **Shades** header carries an inline red qualifier — "(Priced and furnished by shade contractor; shown for control coordination only.)" — PDF only (`BomPdfService.ShadesNote`); the TurboZones Panel Breakdown BOM shows no such note. The page header includes the brand name (e.g. "LUTRON BILL OF MATERIALS").

### Data Source

Built from `ControlAllocationSource.Build`, the same re-derivation the Panel Schedule uses (DALI placement included, so the panel count and the 4T20/4T5 split match the TurboZones window). Also collects keypad counts and hybrid repeater info from the Revit model. Line items come from `Core/Zones/Services/ControlBomBuilder.cs` — literally the same builder the TurboZones Panel Breakdown tab uses, not a parallel implementation of it. The only difference is `BomAudience.IssuedDocument`, which drops zero-quantity lines and their orphaned headers and prints no design-state commentary; quantities are identical either way.

**Overload prompt.** When the allocation has amp-overloaded modules, Generate first shows a Yes/No warning (default No) listing each one as `1-A, Module #2 (LQSE-4A5-120-D): Slot 2 (ckt 5): 5.0 A > 4.2 A` (`OverloadReport`, the same overloads the tiles and Panel Schedule show; `Module #N` matches the schedule page; capped at 15 lines plus `…and N more`). It is asked before the save dialog and never blocks: Yes continues, No generates nothing. DALI over-cap modules are left to their own BOM diagnostic.

**Quantities reflect the design, not the recommendation.** Processor (and power supply) counts follow what the designer placed in TurboZones compartments — so a job with no processor sited produces no Processors section at all, rather than an order for a processor nobody assigned. If that looks wrong, the fix is in the TurboZones Panel Breakdown, which flags the shortfall; this PDF reports it faithfully.

That rule holds for compartment devices too, including `QSE-CI-DMX`. TurboDMX solves how many interfaces the job *needs* (`DmxDemandProvider`), but that requirement surfaces in the TurboZones Panel Breakdown as `(1 of 4 placed)` — this PDF orders what was placed. So the BOM and the Panel Schedule can never disagree about how many interfaces exist. A DMX design that will not solve contributes no parts and no error: the BOM still generates, and the reason is shown in TurboZones rather than printed here.

## Cover Tab

Generates cover page and notes PDFs for lighting fixture and control system specification packages. Toggle between **Fixture Package** (General Notes) and **Control Package** (Control Notes). A cover page with project name, location, subtitle, date, project number, and branding images is prepended before the notes.

### Data Source

Notes are read from Revit key schedules: **Notes_General** and **Notes_Controls**. Each schedule has "Key Name" (note number) and "Comments" (note text) columns. If a schedule is not found, hardcoded defaults are used as a fallback. Notes are displayed read-only in TurboDocs — edits must be made in the Revit schedule.

### Layout

Letter-size PDF. Page 1 is a cover page with project name, location, subtitle, date, project number, and optional branding images (vertical banner top-left, footer banner bottom). Subsequent pages contain numbered notes with word wrapping. Notes pages have a header (project name, subtitle, logo) and footer (company info). The cover page has no header or footer. Project Number is read from Revit's Project Information; Project Location and the branding images come from the **Docs Information** parameters (see above).

## Counts Tab

Exports fixture quantities for quoting. Every lighting/electrical instance is collected and aggregated by **Type Mark** (`CountsCollectorService`), sorted, and carrying a per-Type instance `Count` plus the summed `Linear Length`.

**Generate** (and **Update Existing**) writes the full ClosedXML workbook — Cover, Worksheet, Quote, Changes, and Counts sheets — with Catalog Number expansion and pricing hooks. Its header/footer/cover images come from the drawer's **Counts** section (see **Docs Information**); the tab itself keeps only the per-user **Rep Directory** and **Notify Email**. See `Core/Docs/Services/CountsWorkbookService.cs` and `CatalogLengthTokenResolver.cs` for the Catalog Number length-token / Catalog-Qty grammar.

The Quote carries a **Client Ea. / Client Ext.** pair alongside Buy and Sell, driven by a single global **Client Markup** on the Dashboard (QUOTE ADJUSTMENTS): `Client = Sell × (1 + markup)` applied to line items, subtotal, tax, and Lutron — but **not** Freight, which reaches the client at the Sell figure (`FreightSell`) **unmarked**, so freight margin comes solely from the Freight Buy→Sell spread. Grand Total = `sub × (1 + markup) × (1 + tax) + Lutron × (1 + markup) + FreightSell`. Blank markup ⇒ Client mirrors Sell. The Client columns spill from their own hidden Worksheet helper pair (`QuoteClientHelperCols` BT/BU, a structure-aware footer parallel to Sell — see `ClientStack`/`clientValueFooter` in `CountsWorkbookService.cs`), so the freight row is excluded structurally rather than by blind-scaling the Sell spill. The `ClientMarkup` name only exists on workbooks built after this shipped, so a pre-feature workbook re-exported on the new build shows a cosmetic `#NAME?` in those two columns (hide them for existing jobs) — everything else on the Quote is unaffected.

**Tariff** (Worksheet col L) is a **flat dollar** surcharge per Type — the mfr's actual tariff number off their quote, entered once on the Type's canonical (first) row and mirrored to the rest. It is **not** a percentage and does **not** scale with quantity (a qty change means a re-quote, which brings a fresh mfr tariff). Each Type's tariff produces one line at the end of its group: **Sell** = `TariffFlat × (1 + Markup)` using the canonical row's Markup, and **Buy** = `TariffFlat` raw (the surcharge is a real buy cost, so it now adds to Buy totals too — it previously didn't). Subtotals count each Type's tariff exactly once (in-sheet via a `1/COUNTIFS` allocation across the Type's active rows; the Bid Compare static dedupes by Type in C#). **Migration:** existing workbooks hold a *percentage* in col L — after this build, re-enter each Type's tariff as the flat mfr dollar (the column now formats as currency). Bid Compare against a pre-migration snapshot will show a wrong tariff line until a fresh snapshot is taken. See `typeTariffFlatPerRow` / `typeMarkupCanonPerRow` and the `Gap` LAMBDA in `CountsWorkbookService.cs`.

**Unit Cost sentinels** let the pricing team type a keyword into a line's **Unit Cost** instead of a number, to display words on the quote while contributing **$0** to every subtotal/tariff/total (the numeric math falls through `IFERROR(J*1,0)` to zero). `NO BID` shows "NO BID" in all four money columns (a line not being bid); `INCLUDED` shows **INCLUDED** in the Ea. columns and **ABOVE** in the Ext. columns (a package's secondary line, priced together with the line above). Detection is trim + case-insensitive; sentinels round-trip through Update Existing and are valid catalog anchors. Adding another is a small, localized change — see `IsCostSentinel` / the `dispXxx` display wrappers in `CountsWorkbookService.cs`.

**Notes** (Worksheet col I) is a freeform per-row notes column for the pricing team, distinct from the per-Type **Note 1–6** columns (N–S) and from the Dashboard notes. It is unlocked on every row and preserved across **Update Existing** — read into `WorksheetRowData.LineNote` and re-written keyed by `(Type, Catalog)`, the same grain as Description, so a note follows its line item when rows re-sort. It is Worksheet-only: nothing on the Quote/Phase/Print sheets reads it. (This column was formerly a hidden gap holding the retired "Calc" dropdown.) Two rows sharing one `(Type, Catalog)` — only when the same catalog number is entered in two of a Type's six slots — share a single note, exactly as they already share one Description.

**Legacy Counts** is a stripped-down raw-CSV export for the transitional pricing workflow — a `Type Mark,Count` two-column list, no header row, no ClosedXML. It reproduces the old native-Revit-schedule + Excel ritual: linear fixtures carry a `-{ft}ft{in}in` suffix on the Type Mark (summed Linear Length, rounded to the nearest inch, feet always shown) and their Count is forced to `1` — the length token is the whole run to purchase, so emitting the instance count would make the reader multiply length × instances. Non-linear ones stay bare and keep their real count (`TL` with 443'-4" → `TL-443ft4in,1`; `FA` ×14 at 140'-4" → `FA-140ft4in,1`; `A2` ×24 → `A2,24`). Formatting only, no Catalog Number logic or validation. The pure transform lives in `Core/Docs/Services/LegacyCountsCsvService.cs` (oracle-tested). The button sits beside **Generate** in the footer and appears only while the Counts tab is front.

## Dependencies

### Revit Project
- Lighting fixture families with schedule parameters populated (see parameter mapping above)
- Lighting device (RPS) families with Power, Sub-Driver Power, and schedule parameters for the Power Supplies tab
- A **"Data Sheet URL"** shared type parameter on fixture/device types for Cut Sheets (direct URL or path to a PDF spec sheet; several joined with `|`). A multi-entry value can't be opened from native Revit's URL button — use TurboSchedule's ↗, which opens every entry

### Software
- **PDFsharp** 6.5+ (NuGet, used under its AGPL option; 6.2.4 and earlier were MIT) — PDF generation, reading, page stamping, merging, and bookmarks. Every `PdfDocument` constructor throws `PdfSharpLicenseException` ("The loaded license is not valid.") until a license is selected, so `Core/Docs/Services/PdfSharpLicensing.cs` selects it, called from `PdfFontResolver.EnsureRegistered` and directly by any code that builds a `PdfDocument` before a PDF service runs. Its core has no built-in font resolution, so `Core/Docs/Services/PdfFontResolver.cs` supplies a Segoe UI / Segoe UI Light `IFontResolver` (registered via a static ctor in each PDF service). Fonts are resolved from `%WINDIR%\Fonts` — a safe assumption inside Revit on Windows.
