# TurboSetup

Running TurboSetup opens a **launcher window** (a fixed-size, suite-styled WPF window whose content swaps as you click, `Views/TurboSetupLandingWindow`) with three actions:

- **Project Setup** — new-project setup automation for the 3D (RVT-linked) lighting workflow (below).
- **Name Spaces from Rooms** — seed Space names from the architect's linked Rooms ([Space naming](#space-naming)).
- **Match Coordinates to Link** — take the architect's coordinates so our model lands on theirs however they link it ([Coordinates](#coordinates)).

Entry `SetupCommand.cs`; work split across `Services/` (`CoordinateMatchService`, `LevelCopyService`, `ViewGenerationService`, `ViewRangeService`, `ToposolidVisibilityService`, `LinkRoomBoundingService`, `SpaceNamingService`), firm standards in `SetupConstants.cs`, per-version link-graphics seam in `Revit{year}/Setup/LinkGraphicsSeam.cs` (see CLAUDE.md "per-shim split file").

## Project Setup

Copy levels from the linked architectural model, generate the firm's Floor Plan and RCP views per level, assign the firm view templates, and wire each view's link graphics to a chosen architectural view.

Starting a lighting project from the firm template otherwise means recreating every level the architect defined, spinning up a Floor + RCP view for each, applying the right template, and hand-configuring RVT Links display on all of them. TurboSetup does that in one pass, driven off the loaded architectural link.

### Two-stage flow

- **Stage 1 — link + levels:** pick the architectural link and the levels to build views for; mark the main level (drives the level-index strings, e.g. `01`, `02`). A **Match coordinates to this link** checkbox sits under the link picker ([Coordinates](#coordinates)): on whenever there's something to do, with a line listing exactly what it will do; checked and greyed when already matched; unchecked and greyed, with the reason, when the link can't be matched. It isn't saved: every run starts with it on.
- **Stage 2 — view mapping** *(Revit 2025+ only)*: per planned view, choose the linked architectural view it bases display + view range from. Every row defaults to `(none)` — a conscious per-row choice, never auto-guessed.

A summary dialog reports what was copied, created, skipped, and applied.

### What it does

- **Matches coordinates first** (when the Stage 1 box is ticked): the same actions as [Match Coordinates to Link](#coordinates), as the first transaction of the run. It takes its **own** worksharing lease, separate from the setup lease, so a teammate holding the base point or the link only skips the match ("Coordinates: skipped — …") and setup carries on. A link that can't be matched (By Shared Coordinates, misplaced, placed twice) doesn't block setup either: levels and views are still placed relative to the link, and the summary leads with "Coordinates: NOT MATCHED — <reason>".
- **Copies levels** from the linked arch model into the host, then deletes the host template's original placeholder levels (switching the active view off them first so the cascade delete is allowed).
- **Creates a Floor Plan and RCP view per selected level**, named `{NN} - Floor - Lighting` / `{NN} - RCP - Lighting`, each baked with its firm template (`AL_Floor Plan` / `AL_RCP`) in one shot so the views stay free to take link overrides.
- **Creates a Spaces floor plan per selected level**, named `{NN} - Floor - Spaces`, baked with `AL_Spaces` the same one-shot way. It has no Stage 2 row: it takes the linked view chosen for its level's Floor view. `AL_Spaces` is optional — without it the Spaces views are skipped and the summary says so, rather than blocking the run.
- **Turns on Room Bounding** for the Stage 1 link (a type parameter, `WALL_ATTR_ROOM_BOUNDING` — the link's Edit Type checkbox) so host Spaces bound off the linked walls. Only that link; any other link that should bound (e.g. structural) stays a manual tick. Reported in the summary.
- **Hides the linked Toposolid** on every `AL_`-prefixed lighting template before view creation, so the suppression carries into generated views and later section/elevation views alike.
- **(Revit 2025) Applies the firm link-graphics hybrid** and copies the architect's view range onto each mapped host view, targeting the link *type* so the override lands on the row the V/G dialog shows.

The whole run is wrapped in a `TransactionGroup` — any failure rolls back cleanly and restores the active view so Revit is never left view-less.

### Requirements

| Requirement | Purpose |
|-------------|---------|
| A **loaded** RVT architectural link | Source of levels and (2025) linked views; an unloaded or absent link is reported and the command exits |
| Firm view templates `AL_Floor Plan` and `AL_RCP` | Applied to generated views; missing templates fail fast before any change |
| Firm view template `AL_Spaces` *(optional)* | Applied to the Spaces views; missing → Spaces views skipped, noted in the summary |

### Version behavior

- **Revit 2025:** full workflow including Stage 2 view mapping and link-graphics configuration. The firm hybrid needs `LinkVisibility.Custom`, which only the 2025+ API can write.
- **Revit 2024:** levels, views, and templates only. The link step is skipped (Stage 2 doesn't appear) and the summary notes that linked-view display must be set up manually. See `Revit{year}/Setup/LinkGraphicsSeam.cs` for the per-version split.

### Notes

- **3D RVT-linked projects only.** 2D CAD-linked drafting setup is not yet supported — those projects get a clean "not yet supported" message.
- Firm standards (template names, view-name suffixes, the `AL_` prefix) are baked into `SetupConstants` — they live in the host project template, so there's no Settings UI or ExtensibleStorage.
- Views whose target name already exists are skipped (reported in the summary). **This does not make re-running safe on a set-up project:** every run deletes all levels that existed before it, cascade-deleting the views (and their annotation) on them. Project Setup is a new-project operation only.

## Coordinates

We're a sub-consultant: the architect links **our** model into theirs, either **Origin to Origin** or **By Shared Coordinates**. A firm-template project's shared coordinates are the template default, so without a match only Origin to Origin lands. **Match Coordinates to Link** (and Project Setup's checkbox) fixes that with three independent actions:

1. **Acquire Coordinates** from the architect's link (needs the link placed Origin to Origin).
2. **Move our Project Base Point** onto the architect's.
3. **Pin the link** (it's now known-correct).

The decision is the pure classifier `Core/Setup/CoordinateAlignment.cs` (unit-tested); `Services/CoordinateMatchService` gathers its input and runs the actions. It compares the two shared frames at five sample points and checks whether the link is Origin to Origin:

| State | Link placement | Shared frames | Actions |
|---|---|---|---|
| `NeedsAcquire` | Origin to Origin | differ | Acquire, plus base point / pin as needed |
| `Aligned` | Origin to Origin | match | base point / pin as needed (a model acquired by hand in Revit's UI lands here); else "nothing to do" |
| `SharedOnly` | moved/rotated | match | none; the architect must link our model By Shared Coordinates too |
| `Misplaced` | moved/rotated | differ | refused: acquiring would lock in a placement that may be wrong. Re-link Origin to Origin |
| `MultiplePlacements` | placed more than once | — | refused (the API throws) |

Also refused in a **template** (`.rte`): it would copy one architect's coordinates and geolocation into every future job. Match Coordinates is safe to re-run: a matched model just reports. One transaction, so one Undo puts it back.

**The link choice** on the landing button: a selected loaded link, else the only loaded link, else it asks you to select the architect's link and run it again.

**Spike-confirmed facts** (Revit 2025.4, Cactus Wren + a 2D test project; full write-up on `CoordinateMatchService`):

- `Document.AcquireCoordinates` exists in 2024/2025/2026 and **needs an open transaction**. It modifies exactly 5 elements (`SiteLocation`, the active `ProjectLocation`, Survey Point, Project Base Point, the link instance) and adds/deletes none. Re-acquiring throws, so the classifier pre-checks.
- The first committed API Acquire (2026-12-01, Revit 2025, non-workshared, Cactus Wren Origin to Origin) **posted no warnings or failure dialogs**. The internal origin went from Elev 0 / angle 0 to Elev 1360' / angle to True North 200°; a re-run reported "Already matched".
- Acquire **always replaces geolocation** with the link's (the UI asks; the API doesn't), and moves our Survey Point onto the link's.
- Acquire doesn't move the Project Base Point. Moving it changes nothing else (geometry, Survey Point, link transform, `ProjectElevation`); it modifies the PBP and the active `ProjectLocation`.
- The firm level head type bases on the **Survey Point**, so after Acquire level heads read real-world elevations (e.g. 1358'-6") while `Level.ProjectElevation` is unchanged. Code that needs where geometry sits uses `ProjectElevation` (see `PlanDisplayElevation`).
- Not yet probed on a **workshared** model (needs a second user); see WORKSHARING.md "Open questions". The worksharing primitives make each wrong assumption fail safe: a clean refusal or a full rollback.

## Space naming

Runtime room detection reads project-owned **Spaces** (`SpaceRoomFinderService`), not the architect's linked Rooms — so a Space needs a name for its fixtures to resolve. **Name Spaces from Rooms** seeds those names in one pass: for each placed Space, it finds the architect Room at the Space's plan location (via the BAND_ROOM finder, `LinkedRoomFinderService` — the one place architect Rooms are still consulted) and writes that Room's name onto the Space, normalized identically to TurboName (trimmed, `#` removed, UPPERCASED).

Two modes, picked from the launcher window's second page:

- **Name only blank Spaces** *(default)* — leaves any Space you already named untouched, so manual disambiguation splits (e.g. `LOWER POWDER` / `MAIN POWDER` where the architect drew two rooms both named `POWDER`) survive. This is the safe re-run.
- **Force re-pull ALL Spaces** — overwrites every Space name from the architect, including hand-edited ones. Use only when the architect renamed rooms and you want to re-seed from scratch.

A summary reports how many Spaces were examined, named, skipped, and left as-is (no architect Room found), plus a preview of `old → new` names. Spaces with no architect Room beneath them are left unchanged and read blank at runtime — deliberate, so a fixture reads no room rather than a silently wrong one.
