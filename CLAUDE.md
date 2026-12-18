# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Release Status

In production to ~5 users at CDLTG (current shipped version in git tags). Those users update **only when a release is published** to the per-version network-share auto-update channel (via `publish.ps1`) — they pick it up on their next Revit launch. A commit/push to `main` by itself reaches **no one**: it updates the public GitHub repo (outward-facing there) and the solo dev's own next local build, but does not deploy to the ~5 users until a release is cut (see `/release`). Breaking changes to ExtensibleStorage schemas, parameter names, or settings shapes require a coordinated rollout (see "ExtensibleStorage Schema Changes" below).

## Project Overview

TurboSuite is a unified Autodesk Revit add-in for electrical/lighting automation, written in C#, supporting **Revit 2024, 2025, and 2026**. A per-version `TurboSuite.dll` (.NET Framework 4.8 for 2024, .NET 10.0-windows for 2025 and 2026 — Revit 2025.5 moved Revit 2025 from .NET 8 to .NET 10, so the 2025 channel requires 2025.5+) implements `IExternalApplication` and registers twenty shipped commands (TurboDriver, TurboRPS, TurboName, TurboBubble, TurboTag, TurboWire, TurboZones, TurboNumber, TurboCompact, TurboTab, TurboDocs, TurboMask, TurboSnoop, TurboSchedule, TurboSetup, TurboNudge, TurboHighlight, TurboFixtureFilter, TurboDMX, TurboDALI) plus a Settings dialog across five ribbon panels (Settings, Tools, Commands, Utilities, Controls). Only the TurboSpike diagnostic bench (Debug panel) is still gated behind `ExperimentalCommandsEnabled` in `App/TurboSuiteApplication.cs`.

## Build Commands

```bash
dotnet build TurboSuite.sln
```

Platform target is **x64**. All Revit-coupled add-in source lives **once** in `Shim/` (a Visual Studio Shared Project — `Shim/Shim.projitems` imported by every shim csproj; `Shim/Shim.shproj` is the VS node, never built by the CLI). It compiles into **three thin per-version shims** — `Revit2024/TurboSuite.Revit2024.csproj` (net48, Revit 2024 API), `Revit2025/TurboSuite.Revit2025.csproj` (net10.0-windows, Revit 2025.5+ API), and `Revit2026/TurboSuite.Revit2026.csproj` (net10.0-windows, Revit 2026 API) — each emitting `TurboSuite.dll` via `AssemblyName` into its own `Addins\{year}\` folder. **The shared source carries no version constant: the Revit year comes from the running Revit at runtime** (`UIControlledApplication.ControlledApplication.VersionNumber`, captured in `OnStartup`), so compile-time divergence is confined to the csproj TFM/API refs plus two seam patterns:

- **Single shared file** (`Shim/.../ElementRefConversions`, the `.Value`↔`.IntegerValue` boundary): compiles for all shims because the member exists in each API, just differently typed (2025/2026 are `long`-based, 2024 is `int`-based).
- **Per-shim split file** (`Revit{year}/Setup/LinkGraphicsSeam.cs`): same namespace + class declared once under each `Revit{year}/`, each picked up only by its own shim's default globbing. Use this when an API member exists in *only some* versions — e.g. the 2025+-only RVT link *Custom* display settings, whose real implementation is shared verbatim by the 2025 and 2026 files while the 2024 file stubs it out.

Supporting these: version-agnostic `Core/` (multi-targeted `net48;net8.0-windows;net10.0-windows` — net8 now only for the test project) and `Abstractions/` (netstandard2.0), no Revit refs, plus `Updater/` (multi-targeted to match each channel's runtime) and `Installer/` (net48 — runs on any Windows 10/11 with nothing else installed; keep it free of package/project references). Tests live in `Tests/TurboSuite.Core.Tests.csproj` (xUnit, net8.0-windows; run `dotnet test`) — oracle suites over the pure, Revit-free logic in `Core/`, expanding as more lands; the shims are validated by manual in-Revit testing. Core exposes internals to the test assembly via `<InternalsVisibleTo>` (compile-time only) so internal helpers can be pinned directly. No linting configs.

To build just one channel (e.g. in CI or a quick check): `dotnet build Revit2025/TurboSuite.Revit2025.csproj` (or `Revit2024/...`, `Revit2026/...`). In Visual Studio, set the desired shim as startup project and F5 to launch that Revit.

**IMPORTANT**: Always use `dotnet.exe` (not `dotnet`) when running from WSL — the `.exe` suffix is required to invoke Windows executables. Pass Windows-style **relative** paths from the repo root (e.g., `'Revit2025\TurboSuite.Revit2025.csproj'`, backslash separators) — WSL interop resolves them against the current directory. Never use WSL-style `/mnt/c/...` absolute paths — they cause `MSB1001` errors.

## Git Repository

- **Remote:** GitHub (CDLTG/TurboSuite3D), default branch `main`, **public repo** (GPL v3)
- **Ignored:** `Specs/` (local-only), `Installer/publish/` (build output), `bin/`, `obj/`, `.vs/`, `.idea/`
- Do NOT commit files from `Specs/` — they are historical reference documents kept locally only.
- Always commit and push `.gitignore` changes so they take effect on GitHub.

### Public Repository Security

**This repository is public (GPL v3).** Never hardcode secrets, credentials, real server paths/UNC paths, internal infrastructure details, or sensitive data. Use placeholders or environment variables.

## Deployment

Each shim's post-build target deploys the dev build into its own channel: `TurboSuite.addin` + `TurboSuite.dll`/`.pdb` to `%APPDATA%\Autodesk\Revit\Addins\{year}\` (and its `TurboSuite\` subfolder), and the version-matched `TurboSuiteUpdater` to `%LOCALAPPDATA%\TurboSuite\{year}\`. Channels are fully isolated — same DLL name, per-version folders, per-version local state.

Releases go out with `publish.ps1`, run **once per `-RevitVersion`** from a **non-admin** PowerShell (admin sessions can't see mapped network drives); rollback is per channel. Bump the version each release. Full syntax, share layout and rollback: `PUBLISHING.md`. Installer: `Installer/README.md`. Auto-update flow: `Updater/README.md`.

## Workflow Rules

### 3D and 2D Drafting Support
**IMPORTANT**: All TurboSuite commands MUST work in both workflows:
- **3D Model**: Hosted families (ceiling, wall, floor, line-based) with 3D geometry in plan/RCP views. Walls, ceilings, floors, and other host elements are **always in a linked model** (RevitLinkInstance) unless otherwise indicated. Do NOT check `Host is Wall` etc. — use `HostFace != null` to detect hosted families.
- **2D Drafting**: Unhosted families with no 3D geometry, placed in Floor Plan views over linked 2D CAD files. Same parameters/connectors, but no hosting and no Room elements.

When implementing new features or modifying existing commands:
1. Handle `fixture.Host == null` and `fixture.HostFace == null` (unhosted families).
2. Do NOT assume fixtures have a host, a host face normal, or a LocationCurve.
3. Room resolution returns null in 2D projects — callers already handle null gracefully.

### Fixture Transform and Direction Offsets
When converting fixture-local offsets to global coordinates:
- **Use `BasisX` rotation angle only** — do NOT use the full transform with `BasisX * localX + BasisY * localY + BasisZ * localZ`. BasisY/BasisZ are inverted for ceiling-hosted fixtures, causing direction flips.
- **Pattern**: `Math.Atan2(transform.BasisX.Y, transform.BasisX.X)` → 2D rotation. See `TagPlacementService.TransformToGlobal`.
- **RCP views do NOT reflect the X axis**. Do NOT negate X for RCP views.

### Explain Before Acting
When asked to explain something, provide the explanation only. Do not assume a code change, behavior modification, or memory update is wanted unless explicitly requested.

### Never Commit or Push Without Approval
**IMPORTANT**: Do NOT run `git commit` or `git push` unless explicitly asked. Finishing a change is not permission to commit it — make the edits, build, run the tests, report what changed, and stop. Approval is per-request and does not carry over to the next change. This applies even mid-task, and even when the work is obviously complete and green.

Every push updates the **public** GitHub repo (see "Release Status"), so a commit is an outward-facing action, not a bookkeeping step — even though it does not by itself deploy to the ~5 production users (only a published release does). `/send` (the project command — not Claude Code's built-in `/ship`, which opens a PR) is the explicit approval to commit and push.

### Revit API Parameter Safety
**IMPORTANT**: Before implementing anything that reads or writes a Revit parameter:
1. Verify the parameter is writable via the Revit API (some are read-only or computed).
2. List any known restrictions, limitations, or alternative approaches.
3. For `ElementId` storage type parameters, probe valid `ElementId` values rather than assuming string or integer assignment will work.
4. Only proceed to implementation after confirming feasibility.

### ExtensibleStorage Schema Changes
**Templates propagate stored data:** every job starts from a firm template, and a new project is a full copy of its template — any `DataStorage` saved into a template reaches every job created from it. Never test schema changes in a template.

**Why it's dangerous (TurboSpike-confirmed, Revit 2025):** a schema's field set is fixed per GUID for the whole Revit session. Changing fields under an existing GUID either makes `Entity.Set` throw `ArgumentException` (the file's old schema loaded first) or makes Revit show a **"Data Conflict - Add-Ons"** dialog on open whose *Continue* **deletes that schema's data from the file** (the new schema loaded first). A **replacement GUID** is safe from that but **resets and splits**: the new build can't see the old store, and while old and new builds coexist each writes its own store, stranding edits (this happened to ZonesPanelSettings, CadRoomSource and GeneralSettings). So:

- **Add fields → sibling schema** (new GUID, new fields only) on the **same `DataStorage` element** as the original; never touch the original. Sibling fields must be independent of the original's (no arrays parallel-by-index to an original array). Tolerate the sibling being absent (an older build saved last).
- **Remove fields →** stop reading them, keep writing a default. No GUID change.
- **JSON payloads (DMX, DALI, CadRoomSource):** every DTO derives from `JsonExtensible` (`Core/Shared/Storage`), so an older build writes back the fields a newer one added instead of dropping them. That only holds where the object round-trips — a save that **rebuilds** a DTO from view state must carry the loaded one's `ExtensionData` (`JsonExtensionCarry.CarryByKey`, stable keys only). Renaming a JSON property is a breaking change (old data silently resets): keep the old name via `[JsonPropertyName]`. Never write a `PayloadVersion` below the one loaded (`DaliPayload.VersionForSave`).
- **Retype / re-encode a field, change what a field's string means, or make a non-backward-compatible JSON payload change →** replacement GUID (or PayloadVersion bump) **plus**: a legacy reader via `DataStorageHelper.FindCurrentOrLegacy` (carry-forward — reads the old store when the new one is absent, writes nothing at load), **and** a `StorageGeneration.Current` bump (`Core/Shared/Storage/StorageGeneration.cs`).
- **Every ES save goes through `DataStorageHelper.SaveEntity`** (per-element / in-caller-transaction stores call `StorageGenerationService.AuthorizeWrite` directly). It runs the **storage-generation guard**: a project stamped by a newer generation refuses this build's ES saves (`StorageSaveOutcome.Blocked`, one notice per document per store per session; model edits still go through), and a JSON store whose saved payload won't parse is never overwritten. Callers report only `RolledBack` as a worksharing failure. The stamp is append-only (no borrow), read as the max over all stamps, never written in a `.rte`, and its schema **must never change**. DEBUG builds confirm before raising a project's generation. `ModuleLockStorageService` is exempt.
- **Test schema changes on detached copies only.**

**Recovery (dev) →** `Shim/Shared/Services/STORAGE.md`: deleting one named store, un-stamping a project, and the ES inventory probe. Never delete every `DataStorage` in a document.

### TurboSpike — Diagnostic Bench
`Shim/Spike/SpikeCommand.cs` is a throwaway diagnostic command, gated behind `ExperimentalCommandsEnabled` so it surfaces every dev session and ships disabled. Rules:
1. **Spike over guessing.** When the running model can answer a question you'd otherwise trial-and-error or assume (a parameter's `StorageType`/writability, whether an API member exists on this version, a family's connectors/geometry), write a probe into `SpikeCommand.Execute`, have the user build and run it, and read the dialog — before writing the targeted code.
2. **Overwrite-safe by design.** Everything in `SpikeCommand.Execute` is diagnostics-only scratch. Never store logic there that anything else depends on, and never treat its contents as worth preserving.
3. **Clobber freely.** When you need TurboSpike, overwrite whatever probe is already in the `Execute` body without asking — no prior spike is worth keeping.

### Specification Documents
Versioned spec `.txt` files are in `Specs/`. Historical reference only — do NOT use them unless the user explicitly asks.

## Architecture

### Entry Point

`TurboSuite.App.TurboSuiteApplication` (IExternalApplication) registers ribbon panels under a "TurboSuite" tab. `SettingsCommand` opens a WPF dialog for general settings stored in ExtensibleStorage. (Family classification is no longer configured here — families carry a `TurboSuite Role` type parameter; see `Core/Shared/Constants/Roles.cs`.)

### Namespace / Folder Structure

Each shipped module keeps its own `Shim/<Module>/README.md` — workflow, design rationale, and gotchas live **there**, not in this table. Read the module README before working in a module. The table is a routing index only.

| Namespace | Purpose |
|-----------|---------|
| `TurboSuite.App` | Entry point, `SettingsCommand`, ViewModels, Views |
| `TurboSuite.Shared.Constants` | `ParameterNames` — custom Revit parameter names; a shared parameter's meaning is on its constant's doc comment |
| `TurboSuite.Shared.Converters` | WPF value converters shared across windowed commands |
| `TurboSuite.Shared.Filters` | `FixtureSelectionFilter`, `LightingFixtureTagFilter` |
| `TurboSuite.Shared.Helpers` | `GeometryHelper`, `ParameterHelper`, `NaturalStringComparer`, `FileLockHelper`, `PlanScaleHelper`, `ViewAnnotationScope`, `PlanDisplayElevation` |
| `TurboSuite.Shared.Models` | `WallLocalCoordinateSystem`, `CadRoomSourceSettings`, `GeneralSettings` |
| `TurboSuite.Shared.Services` | Storage: `DataStorageHelper` (`SaveEntity` chokepoint) + `StorageGenerationService` (pure rules in Core `TurboSuite.Shared.Storage`; dev procedures in `STORAGE.md`). Rooms: `SpaceRoomFinderService` (runtime room detection — project Spaces, not architect Rooms), `LinkedRoomFinderService` (architect Rooms — only seeds Space *names*), `RoomOrderStorageService` (project-wide room order), `RoomLocationStorageService` (room→location picks). Worksharing: `WorksharingLease`, `CommitGuard`, `ModuleLockStorageService`, `ModelessWindowGuard` (see `WORKSHARING.md`). Also `UpdateService`, `RevitWorkQueue`, settings storage/cache services |
| `TurboSuite.Shared.Styles` | Shared WPF ResourceDictionary styles |
| `TurboSuite.Shared.ViewModels` | `ViewModelBase`, `RelayCommand` |
| `TurboSuite.Name` | TurboName — modeless 2D job setup: linked-CAD layers, layer roles, region generation, room names / ceiling heights |
| `TurboSuite.Driver` | TurboDriver (deploys power supplies, modal) + TurboRPS (driver staleness dashboard, in-place corrector, Driver Match / driver-family links; modeless) |
| `TurboSuite.Bubble` | TurboBubble — switchleg tags and wires |
| `TurboSuite.Nudge` | TurboNudge — slides a keypad along its wall to 5" from a picked corner (Scripts pulldown) |
| `TurboSuite.Highlight` | TurboHighlight — toggles the active plan view's room highlight (Scripts pulldown) |
| `TurboSuite.FixtureFilter` | TurboFixtureFilter — narrows the current selection to Lighting Fixtures (Scripts pulldown) |
| `TurboSuite.Tag` | TurboTag — fixture type tags, plus power-supply Switch ID, keypad and shade-motor tags |
| `TurboSuite.Wire` | TurboWire — circuit creation and wire routing |
| `TurboSuite.Zones` | TurboZones — load names, panel breakdown and control BOM, a recommendation surface (modeless) |
| `TurboSuite.Number` | TurboNumber — circuit numbers, keypad and power-supply Switch IDs, project-wide room order (modeless) |
| `TurboSuite.Compact` | TurboCompact — family document cleanup |
| `TurboSuite.Docs` | TurboDocs — schedule / cut-sheet / BOM / zone / panel / cover PDFs and the Counts workbook; Docs Information drawer |
| `TurboSuite.Tab` | TurboTab — document tab coloring (AvalonDock visual tree) |
| `TurboSuite.Mask` | TurboMask — masking region, fixture stamps, and view-only wire overlays (connectivity untouched) |
| `TurboSuite.Setup` | TurboSetup — Project Setup (levels, views, link display), Name Spaces from Rooms, Match Coordinates to Link |
| `TurboSuite.Dmx` | TurboDMX — DMX tape/fixture subsystem: packing, addressing, placement, per-zone circuits, one-line, numbering lock (modeless, Controls panel). Vocabulary lives on `DmxSolver` |
| `TurboSuite.Dali` | TurboDALI — DALI loops, locations, per-unit `L#-##` addresses, numbering lock (modeless, Controls panel; the sole DALI editor) |
| `TurboSuite.Snoop` | TurboSnoop — read-only: a selected element's host + risk tier, or which VG checkbox hides a linked family |
| `TurboSuite.Schedule` | TurboSchedule — page-per-Type-Mark spec editor for fixtures and drivers, plus one-way Export to Excel (modeless) |
| `Guide/` | `Guide.md` — user-facing documentation, **under construction**: currently only a general outline of the design process, local-only (gitignored) until it's developed |
| `Updater/` | TurboSuiteUpdater — separate console app for applying auto-updates after Revit exits |
| `Installer/` | TurboSuiteInstaller — standalone WPF installer for network share deployment |

### Known Namespace Collision

`TurboSuite.Wire` conflicts with `Autodesk.Revit.DB.Electrical.Wire`. Use alias: `using ElectricalWire = Autodesk.Revit.DB.Electrical.Wire;`.

In `TurboSuite.Tab`, `Autodesk.Revit.DB.Color` conflicts with `System.Windows.Media.Color`. Use alias: `using Document = Autodesk.Revit.DB.Document;` (import only what's needed from Revit DB).

## Key Revit API Patterns

- All model modifications must occur inside a `Transaction`.
- Element queries use `FilteredElementCollector` with category filters (e.g., `OST_LightingDevices`, `OST_LightingFixtures`, `OST_ElectricalFixtures`).
- Key built-in parameters: `RBS_ELEC_CIRCUIT_NUMBER`, `RBS_ELEC_CIRCUIT_NAME`, `RBS_ELEC_APPARENT_LOAD`, `RBS_ELEC_CIRCUIT_PANEL_PARAM`, `ALL_MODEL_TYPE_MARK`, `ALL_MODEL_MANUFACTURER`, `ALL_MODEL_INSTANCE_COMMENTS`, `ALL_MODEL_MODEL`, `ALL_MODEL_MARK`, `ROOM_NAME`, `ROOM_NUMBER`.
- **Custom parameters**: names live in `ParameterNames` (`Core/Shared/Constants`) — **do NOT pass string literals to `LookupParameter`.** A parameter read by several modules is documented on its constant's doc comment (meaning, units, readers, edge cases); a single-module parameter is documented in that module's README (*Required Custom Parameters*).
- **Matched-text fields — never compare the raw string.** A Text parameter that code compares or keys on (not just prints) has **one Core owner** whose normalize/parse function every consumer goes through; display keeps the raw text. Reading is tolerant, authoring (TurboSchedule) steers — entry surfaces are never the guarantee, since Type Properties and loaded families bypass them. Owners: **Voltage** → `VoltageText`; **Dimming Protocol** → `DimmingModuleResolver.Canonical` (subsystem membership via `ParameterHelper.IsDmx` / `IsDali`); **Manufacturer** → `ManufacturerText` (two sites stay raw on purpose — see its doc); **Type Mark** → `TypeMarkText` (ordering stays `NaturalStringComparer`); **Data Sheet URL** → `SheetListText` (a `|`-joined list). The rules are on each owner's doc comment. A newly matched field gets a new owner.
- **IMPORTANT**: Room name must be read via `room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString()` — `room.Name` returns "Number Name" format.
- **Plan scale**: placement offsets were tuned at 1/4" = 1'-0". Revit scales annotation (tags, text, the nested Generic Annotation in every fixture family), but not the model-space geometry TurboSuite computes around it. So every **paper-relative** length (tag/wire/margin offsets, symbol fallbacks) is multiplied by `K = view.Scale / 48` of the view being placed into: `PlanScale` (`Core/Shared/Helpers`, adapter `PlanScaleHelper.Of(view)`). Real-world lengths (install distances, CAD/model tolerances, fixture lengths) and dimensionless constants never scale. At 1/4", `K` is exactly 1.0, so output is byte-identical. New placement lengths go in the module's Core bundle (e.g. `BubbleGeometry`) as 1/4"-reference literals × K, never as bare `/ 12.0` literals at the call site. Build the bundle **once per command** from the placement view and pass it down. Keep each literal's arithmetic form (`v * InchesToFeet` vs `v / 12.0` round differently); golden + proportionality tests pin both. Single stray lengths take a local `RefConst * PlanScaleHelper.Of(view).K` instead of a bundle.
- **Re-run cleanup is view-scoped**: tags and wires are view-owned, so a command that deletes its prior output before re-placing must delete only what the placement view owns — never search doc-wide or walk connector refs unfiltered, or a re-run in a 1/8" duplicate silently deletes the 1/4" plan's copies. Filter with `ViewAnnotationScope` (`Shim/Shared/Helpers`: `OwnerViewId` within the view's primary/dependent family, which share annotation natively). Model elements (e.g. TurboDriver's power supplies) are doc-wide by nature and exempt.

### API Limitations

- **Worksharing — lock up front, honor the commit**: `Parameter.Set` returns `true` on an element a teammate owns; nothing throws, and the denial surfaces only as `Transaction.Commit()` → `RolledBack`. So every write site leases its working set **first** (`WorksharingLease.Acquire` per operation, `AcquireSession` for a modeless window; synchronous commands use `AcquireOrThrow` / `CommitOrThrow` and return `Failed`) and commits via `CommitGuard`, marking nothing saved on a rollback. **Never call `RelinquishOwnership`** — it is doc-wide and frees the user's own unsynced edits. **Read `Shim/Shared/Services/WORKSHARING.md` before adding or changing a write site.**
- **Command return value rolls back saves**: Revit discards a command's committed changes when `Execute` returns `Cancelled` or `Failed` — **even work committed inside an `Assimilate`d `TransactionGroup`** (TurboSpike-confirmed, Revit 2025). So a synchronous command that writes (ExtensibleStorage or elements) must return `Succeeded` to keep it; `Assimilate` only collapses the undo stack. The discard can be the point: decide per branch whether partial work leaves something the user can act on or debris to clean up (TurboDriver's circuit-lost-during-split branch returns `Failed` deliberately — see its comment). Modeless commands saving via `ExternalEvent` are unaffected.
- **Wire end display**: whether a wire end clips at the family boundary is decided by post-commit regeneration — commit each wire in its **own** transaction, or the last wire's end draws into the element. See `Shim/Wire/README.md`.
- **Switch Systems** (`OST_SwitchSystem`) cannot be created or modified via the public API. Workaround: TurboDriver sets "Switch ID" parameter; users create switch systems manually. A device on a switch system reports an extra logical (`DomainUndefined`, no-origin) connector — so `ConnectorManager` count > the family's defined connectors; copies don't carry switch-system membership.
- **`PanelScheduleView.IsSlotGrouped`** is read-only — no `GroupCircuits`/`UngroupCircuits` API exists.
- **Light Group** writes require a `Transaction` — calling outside one crashes Revit (hard crash, not exception). Groups are not elements and cannot be found via `FilteredElementCollector`.
- **TextNote rotation**: `TextNote.Create` is always square to the screen, and **Keep Readable** flips the *drawn* text outside on-screen (−90°, 90°] but not the API frame — fold any tilt into that range, and measure CAD angles on screen, never via `ProjectPosition.Angle`. See `Core/Name/LabelTilt.cs`.
- **`Document.AcquireCoordinates`**: needs an open transaction, **always overwrites geolocation** (the UI asks, the API doesn't), and throws when the frames already match or the link is placed more than once — pre-check. See `Shim/Setup/README.md`.
- **Align text to geometry with `TextNoteOptions`, not offset constants**: a `TextNote` defaults to Top + Left alignment, so it hangs down-and-right of its insertion point. Set `VerticalAlignment` / `HorizontalAlignment` so the text box registers on the point; never nudge by guessed text-height offsets (e.g. `ControlNote.VAlign`).
- **View-scoped collectors ignore the crop box**: `FilteredElementCollector(doc, viewId)` filters by ownership and visibility, **not** the crop region. Where the crop means something, re-apply it to anything you act on, with one crop object shared by the read and the write. See `Shim/Name/Services/CropScope.cs`.
- **Drafting-view wipe**: on a drafting view the view-scoped collector also returns the view's own categoryless element, so deleting the whole set deletes the view. Delete only the kinds you draw; `OwnedByView` comes back empty there. See `DmxOneLineService.WipeView`.
- **`NewFamilyInstance` ignores the placement Z for level-based families** (it inherits the sticky *Elevation from Level* default): set `INSTANCE_ELEVATION_PARAM` explicitly, build absolute elevations from `Level.ProjectElevation` (not `Level.Elevation`), and check the Level, not `Host` (null). See `PlanDisplayElevation` / `DeploymentService.SetElevationFromLevel`.

### WPF Patterns

- Modal `ShowDialog()` blocks Revit UI. Pattern: store target view on ViewModel, close dialog, call `uidoc.RequestViewChange(view)` after return.
- **Modeless pattern** (TurboNumber, TurboZones): `window.Show()` with `IExternalEventHandler` for all Revit API calls. ViewModels queue typed `RevitApiRequest` objects, call `ExternalEvent.Raise()`, and receive results via completion callbacks dispatched to the WPF thread. Chain sequential requests in callbacks — never raise two events simultaneously (second is silently dropped). For auto-save sites that fire on many UI events (e.g. TurboZones panel breakdown), coalesce raises via a `_savePending`/`_saveDirty` pair and re-raise from the completion callback when dirty, so the latest snapshot always lands.
- **Buttons go stale after a Revit-owned dialog**: `RelayCommand.CanExecuteChanged` rides `CommandManager.RequerySuggested`, which WPF raises only off its own input/focus events — so after a `TaskDialog` or pick loop ends with Revit focused, gated buttons stay grey. Whenever a property that gates `CanExecute` is set from an external-event completion, call `CommandManager.InvalidateRequerySuggested()` in its setter (see TurboName's `IsBusy`).
- **Dispatch completions via a captured `Dispatcher`, never `Application.Current`**: Revit **2024** has no WPF `Application`, so `Application.Current?.Dispatcher?.BeginInvoke(...)` is a **silent no-op** there that drops every completion (2025/2026 are fine, so the 2025 `/debug` loop never catches it). Capture `Dispatcher.CurrentDispatcher` at handler/queue construction and marshal through it, with a direct-invoke fallback. See `TurboNameApiHandler.Dispatch` and `RevitWorkQueue.Execute`.
- **WinForms common dialogs re-position themselves** (`ColorDialog` etc.; an owner doesn't fix it): subclass, override `HookProc`, and `SetWindowPos` on `WM_INITDIALOG`. See `AnchoredColorDialog` / `Shim/Name/README.md`.
- **`TaskDialog` eats `&`**: command-link and button text goes through Win32's mnemonic parser, so a bare `&` is swallowed as an accelerator prefix ("Clear all & regenerate" renders as "Clear all  regenerate"). Escape it as `&&` or, better, write the word "and" — the escape reads like a typo and gets "corrected" back.
- **Modeless doc-close guard**: closing a project under an open modeless window hard-crashes Revit on the next interaction. Every modeless command registers its window with `ModelessWindowGuard.Register(doc, window, forceClose)`, which force-closes it on `DocumentClosing`. **Match documents by `PathName`, not reference** (the event hands back a different `Document` wrapper). `forceClose` must skip doc-touching teardown a normal close defers (TurboDMX skips its view-override revert).
- `DataGrid.SelectedItems` cannot be bound in XAML. Use code-behind `SelectionChanged` handler. Do not set `SelectedRow` from within `SetSelectedRows` — causes feedback loop clearing multi-selection.

## Dependencies

- `RevitAPI.dll`, `RevitAPIUI.dll`, `Xceed.Wpf.AvalonDock.dll` (from the matching Revit 2024/2025/2026 install, per shim)
- `ACadSharp` (NuGet) — DWG/DXF reading for TurboName
- `PDFsharp` 6.5+ (NuGet, AGPL option) — TurboDocs PDFs. Any new code building a `PdfDocument` outside a PDF service must call `PdfSharpLicensing.EnsureSelected()` first (the constructor throws until a license is selected). Fonts and licensing details: `Shim/Docs/README.md`.
- .NET Framework 4.8 (Revit 2024 shim) / .NET 10.0-windows (Revit 2025 and 2026 shims) / Core multi-targets net48, net8 (tests) and net10 / WPF
