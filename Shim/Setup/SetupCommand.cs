#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TurboSuite.Setup.Models;
using TurboSuite.Setup.Services;
using TurboSuite.Setup.ViewModels;
using TurboSuite.Setup.Views;
using TurboSuite.Shared.Services;

namespace TurboSuite.Setup;

/// <summary>
/// TurboSetup — automates new-project setup: copy levels from the linked architectural model,
/// create Floor Plan + RCP (+ Spaces, when AL_Spaces exists) views per level, assign firm view templates, and wire each view's
/// link graphics to a chosen architectural view. v1 handles the 3D (RVT-linked) workflow only;
/// 2D (CAD-linked) projects get a clean "not yet supported" message.
/// </summary>
[Transaction(TransactionMode.Manual)]
[Regeneration(RegenerationOption.Manual)]
public class SetupCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        UIDocument uidoc0 = commandData.Application.ActiveUIDocument;
        Document doc0 = uidoc0?.Document;
        if (doc0 == null)
        {
            TaskDialog.Show("TurboSetup", "No active document found.");
            return Result.Failed;
        }

        // ── Landing menu: a suite-styled launcher window routes to the setup wizard or the
        //    space-naming action (replacing the old native TaskDialog command-link menus). ──
        var landing = new TurboSetupLandingWindow();
        new WindowInteropHelper(landing) { Owner = commandData.Application.MainWindowHandle };
        landing.ShowDialog();

        switch (landing.Choice)
        {
            case TurboSetupLandingWindow.SetupChoice.ProjectSetup:
                return RunProjectSetup(commandData, ref message, elements);
            case TurboSetupLandingWindow.SetupChoice.NameSpacesBlankOnly:
                return RunNameSpaces(doc0, force: false);
            case TurboSetupLandingWindow.SetupChoice.NameSpacesForce:
                return RunNameSpaces(doc0, force: true);
            case TurboSetupLandingWindow.SetupChoice.MatchCoordinates:
                return RunMatchCoordinates(uidoc0, ref message);
            default:
                return Result.Cancelled;
        }
    }

    private Result RunProjectSetup(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            Document doc = uidoc?.Document;

            if (doc == null)
            {
                TaskDialog.Show("TurboSetup", "No active document found.");
                return Result.Failed;
            }

            IntPtr owner = commandData.Application.MainWindowHandle;

            // ── Project-type detection (the 3D/2D seam) ──
            var allLinks = new FilteredElementCollector(doc)
                .OfClass(typeof(RevitLinkInstance))
                .Cast<RevitLinkInstance>()
                .ToList();

            var loadedLinks = allLinks.Where(l => l.GetLinkDocument() != null).ToList();

            if (loadedLinks.Count == 0)
            {
                // 2D arm (not designed yet) — or an arch link is present but unloaded.
                if (allLinks.Count > 0)
                {
                    TaskDialog.Show("TurboSetup",
                        "An architectural link is present but unloaded.\n\n" +
                        "Reload the link (Manage → Manage Links) and run TurboSetup again.");
                }
                else
                {
                    TaskDialog.Show("TurboSetup",
                        "TurboSetup currently supports 3D RVT-linked projects.\n\n" +
                        "2D drafting setup is coming in a future release.");
                }
                return Result.Cancelled;
            }

            // ── Pre-flight: firm view templates must exist (fail fast) ──
            ElementId floorTemplateId = ViewGenerationService.FindTemplateId(doc, SetupConstants.FloorPlanViewTemplateName);
            ElementId rcpTemplateId = ViewGenerationService.FindTemplateId(doc, SetupConstants.RcpViewTemplateName);
            if (floorTemplateId == null || rcpTemplateId == null)
            {
                var missing = new List<string>();
                if (floorTemplateId == null) missing.Add($"\"{SetupConstants.FloorPlanViewTemplateName}\"");
                if (rcpTemplateId == null) missing.Add($"\"{SetupConstants.RcpViewTemplateName}\"");
                TaskDialog.Show("TurboSetup",
                    $"Required view template(s) not found: {string.Join(", ", missing)}.\n\n" +
                    "Open a project from the firm template (or load these templates) before running TurboSetup.");
                return Result.Cancelled;
            }

            // AL_Spaces is optional: without it the Spaces views are left out (noted in the summary)
            // rather than blocking the rest of the setup.
            bool spacesTemplatePresent =
                ViewGenerationService.FindTemplateId(doc, SetupConstants.SpacesViewTemplateName) != null;

            // ── Stage 1: link + level picker ──
            var linkOptions = loadedLinks
                .Select(l => new TurboSetupLinkLevelViewModel.LinkOption(l.Id, l.Name, l.GetLinkDocument()))
                .ToList();

            var stage1Vm = new TurboSetupLinkLevelViewModel(doc, linkOptions);
            var stage1 = new TurboSetupLinkLevelWindow(stage1Vm);
            new WindowInteropHelper(stage1) { Owner = owner };
            stage1.ShowDialog();

            if (!stage1Vm.Confirmed)
                return Result.Cancelled;

            var selectedRows = stage1Vm.GetSelectedLevels(out int mainIndex);
            if (selectedRows.Count == 0)
                return Result.Cancelled;

            RevitLinkInstance linkInstance = (RevitLinkInstance)doc.GetElement(stage1Vm.SelectedLink.InstanceId);
            Document linkDoc = stage1Vm.SelectedLink.LinkDocument;
            // The link transform is read inside Execute, after the coordinates step.
            var coordinates = new CoordinatesChoice(stage1Vm.CoordinateAssessment, stage1Vm.MatchCoordinates);

            // ── Indexing + planned views ──
            var indices = LevelIndexer.ComputeIndexStrings(selectedRows.Count, mainIndex);
            var selectedLevels = new List<SelectedLevel>();
            var plannedViews = new List<PlannedView>();
            for (int i = 0; i < selectedRows.Count; i++)
            {
                var row = selectedRows[i];
                string idx = indices[i];
                selectedLevels.Add(new SelectedLevel
                {
                    SourceLevelId = row.SourceLevelId,
                    Name = row.Name,
                    Elevation = row.Elevation,
                    Index = idx
                });

                string floorViewName = $"{idx} - {SetupConstants.FloorViewSuffix}";
                plannedViews.Add(new PlannedView
                {
                    ViewName = floorViewName,
                    Kind = ViewKind.Floor,
                    SourceLevelId = row.SourceLevelId,
                    LevelName = row.Name
                });
                plannedViews.Add(new PlannedView
                {
                    ViewName = $"{idx} - {SetupConstants.RcpViewSuffix}",
                    Kind = ViewKind.Rcp,
                    SourceLevelId = row.SourceLevelId,
                    LevelName = row.Name
                });
                if (spacesTemplatePresent)
                {
                    plannedViews.Add(new PlannedView
                    {
                        ViewName = $"{idx} - {SetupConstants.SpacesViewSuffix}",
                        Kind = ViewKind.Spaces,
                        SourceLevelId = row.SourceLevelId,
                        LevelName = row.Name,
                        // Same level, same architect floor plan — no row of its own in Stage 2.
                        LinkMappingSourceViewName = floorViewName
                    });
                }
            }

            // ── Stage 2: view mapping (only when the running Revit can apply link overrides) ──
            // The firm hybrid needs LinkVisibility.Custom, which only the 2025+ API can write.
            // On 2024 we skip the mapping dialog entirely and set up levels/views/templates only.
            bool linkSupported = LinkStepSupported();
            var mapping = new Dictionary<string, ElementId>();

            if (linkSupported)
            {
                var linkedFloorViews = CollectLinkedViews(linkDoc, ViewType.FloorPlan);
                var linkedCeilingViews = CollectLinkedViews(linkDoc, ViewType.CeilingPlan);

                var stage2Rows = plannedViews.Where(pv => pv.LinkMappingSourceViewName == null).Select(pv =>
                {
                    var candidates = pv.Kind == ViewKind.Floor ? linkedFloorViews : linkedCeilingViews;
                    var row = new TurboSetupViewMappingViewModel.ViewMappingRow
                    {
                        ViewName = pv.ViewName,
                        SourceLevelId = pv.SourceLevelId
                    };
                    var none = new TurboSetupViewMappingViewModel.LinkedViewOption(ElementId.InvalidElementId, "(none)");
                    row.AvailableLinkedViews.Add(none);
                    foreach (var v in candidates)
                        row.AvailableLinkedViews.Add(new TurboSetupViewMappingViewModel.LinkedViewOption(v.Id, v.Name));

                    // No auto-preselect: every row defaults to "(none)". Name similarity between a
                    // linked view and a level is a coincidence, not a signal of which view the
                    // lighting set should base from — a confident-looking default would just get
                    // rubber-stamped. The designer must consciously choose the source view per row.
                    row.SelectedLinkedView = none;
                    return row;
                }).ToList();

                var stage2Vm = new TurboSetupViewMappingViewModel(stage2Rows);
                var stage2 = new TurboSetupViewMappingWindow(stage2Vm);
                new WindowInteropHelper(stage2) { Owner = owner };
                stage2.ShowDialog();

                if (!stage2Vm.Confirmed)
                    return Result.Cancelled;

                mapping = stage2Vm.GetMapping();

                // Rowless views take their sibling's choice (including "(none)").
                foreach (var pv in plannedViews.Where(p => p.LinkMappingSourceViewName != null))
                {
                    if (mapping.TryGetValue(pv.LinkMappingSourceViewName, out var siblingLinkedViewId))
                        mapping[pv.ViewName] = siblingLinkedViewId;
                }
            }

            // ── Execution ──
            var result = Execute(uidoc, doc, linkDoc, linkInstance, coordinates,
                selectedLevels, plannedViews, mapping, linkSupported);

            if (!spacesTemplatePresent)
                result.Notes.Add(
                    $"View template \"{SetupConstants.SpacesViewTemplateName}\" not found — Spaces views were not created.");

            string roomBounding = result.LinkRoomBounding switch
            {
                LinkRoomBoundingService.Outcome.TurnedOn => "turned on",
                LinkRoomBoundingService.Outcome.AlreadyOn => "already on",
                _ => "could not be set — tick it in the link's Edit Type"
            };
            string summary =
                "TurboSetup Complete\n\n" +
                $"{result.CoordinatesSummary}\n\n" +
                $"Levels copied: {result.LevelsCopied}\n" +
                $"Views created: {result.ViewsCreated}\n" +
                $"Views skipped (name already existed): {result.ViewsSkippedExisting}\n" +
                $"Link Room Bounding: {roomBounding}\n";
            if (result.LinkStepUnavailable)
            {
                summary += "Link graphics: skipped — requires Revit 2025 " +
                           "(set up the linked-view display manually in Revit 2024).";
            }
            else
            {
                summary +=
                    $"Link mappings applied: {result.LinkMappingsApplied}\n" +
                    $"Views with no linked view chosen: {result.ViewsUnmapped}\n" +
                    $"Link overrides rejected by Revit: {result.LinkApplyFailures}";
                if (!string.IsNullOrEmpty(result.LinkErrorSample))
                    summary += $"\n  → first error: {result.LinkErrorSample}";
            }
            if (result.Notes.Count > 0)
                summary += "\n\n" + string.Join("\n", result.Notes);
            TaskDialog.Show("TurboSetup", summary);

            return Result.Succeeded;
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            return Result.Cancelled;
        }
        catch (WorksharingException ex)
        {
            // Failed discards every commit of this run (see CLAUDE.md "Command return value rolls back saves").
            TaskDialog.Show("TurboSetup", $"{ex.Message}\n\nNo changes were made.");
            return Result.Failed;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            TaskDialog.Show("TurboSetup Error", $"An unexpected error occurred:\n{ex.Message}");
            return Result.Failed;
        }
    }

    /// <summary>
    /// Seed Space names from the architect Rooms. Blank-only (force=false) keeps manual disambiguation
    /// (LOWER POWDER / MAIN POWDER); a force pass re-pulls all. The blank-only/force choice is now made
    /// on the landing window's second page. Writes commit inside the service, so this returns Succeeded.
    /// </summary>
    private static Result RunNameSpaces(Document doc, bool force)
    {
        SpaceNamingResult r;
        try
        {
            r = SpaceNamingService.NameSpacesFromRooms(doc, force);
        }
        catch (WorksharingException ex)
        {
            TaskDialog.Show("Name Spaces from Architect Rooms", $"{ex.Message}\n\nNo changes were made.");
            return Result.Failed;
        }

        string summary =
            $"Spaces examined: {r.Total}\r\n" +
            $"Named: {r.Named}\r\n" +
            $"Skipped (already named): {r.SkippedNamed}\r\n" +
            $"No architect Room (left as-is): {r.NoArchitectRoom}" +
            (r.NotWritable > 0 ? $"\r\nName not writable: {r.NotWritable}" : "") +
            (r.Preview.Count > 0 ? "\r\n\r\n" + string.Join("\r\n", r.Preview) : "");

        TaskDialog.Show("Name Spaces from Architect Rooms", summary);
        return Result.Succeeded;
    }

    /// <summary>
    /// Match Coordinates to Link: Acquire the architect's coordinates, match the Project Base Point, pin the link
    /// (only the actions <see cref="CoordinateMatchService.Assess"/> plans). Safe to re-run: a matched model just
    /// reports. One transaction, so one Undo puts it back.
    /// </summary>
    private static Result RunMatchCoordinates(UIDocument uidoc, ref string message)
    {
        const string title = "Match Coordinates to Link";
        Document doc = uidoc.Document;

        var allLinks = new FilteredElementCollector(doc)
            .OfClass(typeof(RevitLinkInstance))
            .Cast<RevitLinkInstance>()
            .ToList();
        var loadedLinks = allLinks.Where(l => l.GetLinkDocument() != null).ToList();

        // Link choice: a selected loaded link, else the only loaded link, else ask.
        RevitLinkInstance link = uidoc.Selection.GetElementIds()
            .Select(id => doc.GetElement(id))
            .OfType<RevitLinkInstance>()
            .FirstOrDefault(l => l.GetLinkDocument() != null)
            ?? (loadedLinks.Count == 1 ? loadedLinks[0] : null);

        if (link == null)
        {
            string why = loadedLinks.Count > 1
                ? "Several links are loaded. Select the architect's link, then run Match Coordinates again."
                : allLinks.Count > 0
                    ? "The architectural link is unloaded.\n\nReload it (Manage → Manage Links) and run Match Coordinates again."
                    : "There is no architectural link.\n\nLink the architect's model Origin to Origin, then run Match Coordinates.";
            TaskDialog.Show(title, why);
            return Result.Cancelled;
        }

        CoordinateAssessment a = CoordinateMatchService.Assess(doc, link);

        if (a.IsRefused)
        {
            TaskDialog.Show(title, $"{a.LinkName}\n\n{CoordinateMatchService.RefusalReason(doc, a)}\n\nNo changes were made.");
            return Result.Cancelled;
        }

        if (!a.HasActions)
        {
            TaskDialog.Show(title,
                $"{a.LinkName}\n\nAlready matched: coordinates acquired, base point matched, link pinned. Nothing to do.");
            return Result.Cancelled;
        }

        var confirm = new TaskDialog(title)
        {
            MainInstruction = $"Match coordinates to {a.LinkName}?",
            MainContent = string.Join("\n", CoordinateMatchService.DescribeActions(doc, a).Select(l => "• " + l)),
            CommonButtons = TaskDialogCommonButtons.Ok | TaskDialogCommonButtons.Cancel,
            DefaultButton = TaskDialogResult.Ok,
        };
        if (confirm.Show() != TaskDialogResult.Ok)
            return Result.Cancelled;

        string before = CoordinateMatchService.DescribeOrigin(doc);
        CoordinateApplyResult applied;
        try
        {
            // Borrow only what the planned actions edit, before writing anything.
            WorksharingLease.AcquireOrThrow(doc, CoordinateMatchService.WorkingSet(doc, link, a.Actions), "coordinate element");
            using (var t = new Transaction(doc, "TurboSetup - Match Coordinates"))
            {
                t.Start();
                applied = CoordinateMatchService.Apply(doc, link, a.Actions);
                CommitGuard.CommitOrThrow(t);
            }
        }
        catch (WorksharingException ex)
        {
            TaskDialog.Show(title, $"{ex.Message}\n\nNo changes were made.");
            return Result.Failed;
        }
        catch (Exception ex)
        {
            // The transaction rolled back on dispose; Failed discards anything else.
            message = ex.Message;
            TaskDialog.Show(title, $"Revit refused the match:\n{ex.Message}\n\nNo changes were made.");
            return Result.Failed;
        }

        var appliedLines = CoordinateMatchService.DescribeApplied(doc, applied);
        string summary = $"{a.LinkName}\n\n" +
                         (appliedLines.Count > 0 ? string.Join("\n", appliedLines) : "Nothing changed.") +
                         $"\n\nInternal origin before: {before}\nInternal origin after: {CoordinateMatchService.DescribeOrigin(doc)}";
        TaskDialog.Show(title, summary);
        return Result.Succeeded;
    }

    /// <summary>True when the running Revit can write Custom link overrides (2025 and later).</summary>
    private static bool LinkStepSupported() =>
        int.TryParse(UpdateConstants.RevitVersion, out int year) && year >= 2025;

    private static SetupResult Execute(
        UIDocument uidoc,
        Document doc,
        Document linkDoc,
        RevitLinkInstance linkInstance,
        CoordinatesChoice coordinates,
        IList<SelectedLevel> selectedLevels,
        IList<PlannedView> plannedViews,
        IDictionary<string, ElementId> mapping,
        bool linkSupported)
    {
        var result = new SetupResult();

        // Remember where Revit was. If anything fails, the group rolls back and restores the
        // original elements — but the active-view pointer would dangle at a rolled-back view,
        // leaving Revit view-less. We restore it explicitly on failure.
        ElementId originalActiveViewId = uidoc.ActiveView?.Id;

        // Worksharing: borrow what the run edits or deletes before it writes anything. Nothing is committed
        // yet, so a refusal (WorksharingException) leaves the model untouched.
        WorksharingLease.AcquireOrThrow(doc, ProjectSetupWorkingSet(doc, linkInstance.GetTypeId()), "element");

        // Coordinates get their own, non-throwing lease, so a teammate holding the base point or the link skips
        // the match instead of blocking setup. Decided before the group opens (a lease needs no open transaction).
        CoordinateActions coordinateActions = PlanCoordinates(doc, linkInstance, coordinates, result);

        using (var group = new TransactionGroup(doc, "TurboSetup"))
        {
            group.Start();
            try
            {
                // 0. Match coordinates (Acquire + base point + pin), when ticked, planned and leased.
                if (!coordinateActions.NothingToDo)
                {
                    using (var t = new Transaction(doc, "Match coordinates"))
                    {
                        t.Start();
                        var applied = CoordinateMatchService.Apply(doc, linkInstance, coordinateActions);
                        CommitGuard.CommitOrThrow(t);
                        result.CoordinatesSummary = "Coordinates: matched to the architect's link." +
                            string.Concat(CoordinateMatchService.DescribeApplied(doc, applied).Select(l => "\n  • " + l));
                    }
                }

                // Read after step 0. Acquire leaves an Origin-to-Origin link's transform unchanged (spike), but a
                // fresh read costs nothing.
                Transform linkTransform = linkInstance.GetTotalTransform();

                // Snapshot every host level BEFORE copying — this exact set is the deletion target.
                var originalLevelIds = new FilteredElementCollector(doc)
                    .OfClass(typeof(Level))
                    .Select(l => l.Id)
                    .ToList();

                var sourceIds = selectedLevels.Select(s => s.SourceLevelId).ToList();

                // 1. Copy the arch levels into the host (originals renamed out of the way, not yet deleted).
                Dictionary<ElementId, Level> sourceToHostLevel;
                using (var t = new Transaction(doc, "Copy levels"))
                {
                    t.Start();
                    sourceToHostLevel = LevelCopyService.CopyLevels(
                        doc, linkDoc, linkTransform, sourceIds, originalLevelIds);
                    CommitGuard.CommitOrThrow(t);
                }
                result.LevelsCopied = sourceToHostLevel.Count;

                // 1b. Turn the host Toposolid category off on every firm lighting template (AL_ prefix)
                //     BEFORE creating views, so each generated view inherits "Toposolid off" when
                //     ApplyViewTemplateParameters runs. The 2022-origin templates can't express this;
                //     the running 2024+ job can. This also reaches templates TurboSetup never creates
                //     views for — notably AL_Section, auto-applied to later section views — so the
                //     linked Toposolid stays suppressed across the whole lighting set.
                using (var t = new Transaction(doc, "Hide Toposolid on templates"))
                {
                    t.Start();
                    ToposolidVisibilityService.HideOnTemplates(doc);
                    CommitGuard.CommitOrThrow(t);
                }

                // 1c. Make the Stage 1 arch link room-bounding, so host Spaces bound off its walls.
                using (var t = new Transaction(doc, "Set link room bounding"))
                {
                    t.Start();
                    result.LinkRoomBounding = LinkRoomBoundingService.Enable(
                        doc.GetElement(linkInstance.GetTypeId()) as RevitLinkType);
                    CommitGuard.CommitOrThrow(t);
                }

                // 2. Create views and bake in the firm templates (one-shot, so the views stay free
                //    to take link overrides in step 5).
                List<ViewGenerationService.CreatedView> createdViews;
                using (var t = new Transaction(doc, "Create views"))
                {
                    t.Start();
                    createdViews = ViewGenerationService.CreateViews(
                        doc, plannedViews, sourceToHostLevel, out int skipped);
                    result.ViewsSkippedExisting = skipped;
                    CommitGuard.CommitOrThrow(t);
                }
                result.ViewsCreated = createdViews.Count;

                // 3. Move the active view onto a newly created view BEFORE deleting the originals.
                //    A fresh project opens on a plan view hosted by an original level; deleting that
                //    level cascades to its (active) view, which Revit refuses — aborting the delete.
                //    Switching off it first lets the cascade delete proceed. (No transaction open here.)
                if (createdViews.Count > 0)
                {
                    try { uidoc.ActiveView = createdViews[0].View; }
                    catch { /* best-effort; per-level fallback in DeleteOriginalLevels covers the rest */ }
                }

                // 4. Delete the host template's original levels.
                using (var t = new Transaction(doc, "Delete original levels"))
                {
                    t.Start();
                    int deleted = LevelCopyService.DeleteOriginalLevels(doc, originalLevelIds);
                    if (deleted < originalLevelIds.Count)
                        result.Notes.Add(
                            $"{originalLevelIds.Count - deleted} original level(s) could not be deleted and were left in place.");
                    CommitGuard.CommitOrThrow(t);
                }

                // 5. Apply the firm link-graphics hybrid (Revit 2025+ only). The views are
                //    template-free (one-shot ApplyViewTemplateParameters), so overrides stick.
                if (!linkSupported)
                {
                    // Revit 2024: Custom overrides aren't writable via the API — skip, set up manually.
                    result.LinkStepUnavailable = true;
                }
                else
                {
                    using (var t = new Transaction(doc, "Configure link graphics and view ranges"))
                    {
                        t.Start();
                        foreach (var cv in createdViews)
                        {
                            if (mapping.TryGetValue(cv.Planned.ViewName, out var linkedViewId)
                                && linkedViewId != ElementId.InvalidElementId)
                            {
                                try
                                {
                                    // Copy the architect's view range onto the host view first, so the
                                    // link (ViewRange = ByHostView) follows it.
                                    if (linkDoc.GetElement(linkedViewId) is ViewPlan linkedView)
                                        ViewRangeService.CopyFromLinkedView(cv.View, linkedView, linkDoc);

                                    // Target the link TYPE (not the instance) so the override lands on
                                    // the row the V/G dialog shows and replaces the template's default.
                                    var outcome = LinkGraphicsSeam.ApplyFirmHybrid(
                                        cv.View, linkInstance.GetTypeId(), linkedViewId);
                                    if (outcome == LinkGraphicsApplyResult.Applied)
                                        result.LinkMappingsApplied++;
                                    else
                                        result.LinkStepUnavailable = true;
                                }
                                catch (Exception ex)
                                {
                                    // A view/link that won't accept (or won't persist) the override:
                                    // leave it on host default V/G rather than abort the run, but
                                    // surface the real cause instead of hiding it.
                                    result.LinkApplyFailures++;
                                    result.LinkErrorSample ??= ex.Message;
                                }
                            }
                            else
                            {
                                result.ViewsUnmapped++;
                            }
                        }
                        CommitGuard.CommitOrThrow(t);
                    }
                }

                group.Assimilate();
            }
            catch
            {
                if (group.GetStatus() == TransactionStatus.Started)
                    group.RollBack();

                // The rollback restored the original views; point Revit back at one so it isn't view-less.
                if (originalActiveViewId != null && doc.GetElement(originalActiveViewId) is View originalView)
                {
                    try { uidoc.ActiveView = originalView; }
                    catch { /* nothing more we can safely do */ }
                }
                throw;
            }
        }

        return result;
    }

    /// <summary>The Stage 1 coordinates assessment (null when it couldn't be read) and the checkbox.</summary>
    private sealed record CoordinatesChoice(CoordinateAssessment Assessment, bool Match);

    /// <summary>
    /// Decides Project Setup's coordinates step and writes its summary line. Returns the actions to run, which are
    /// <see cref="CoordinateActions.None"/> unless the box is ticked, there's something to do and the coordinates
    /// lease was granted. A refused lease skips the match and setup carries on.
    /// </summary>
    private static CoordinateActions PlanCoordinates(
        Document doc, RevitLinkInstance link, CoordinatesChoice choice, SetupResult result)
    {
        const string later = "Run Match Coordinates to Link later.";
        CoordinateAssessment a = choice.Assessment;

        if (a == null)
        {
            result.CoordinatesSummary = $"Coordinates: not matched — couldn't read them. {later}";
            return CoordinateActions.None;
        }
        if (a.IsRefused)
        {
            result.CoordinatesSummary = $"Coordinates: NOT MATCHED — {CoordinateMatchService.RefusalReason(doc, a)}";
            return CoordinateActions.None;
        }
        if (!a.HasActions)
        {
            result.CoordinatesSummary = "Coordinates: already matched.";
            return CoordinateActions.None;
        }
        if (!choice.Match)
        {
            result.CoordinatesSummary = $"Coordinates: skipped (turned off). {later}";
            return CoordinateActions.None;
        }

        LeaseResult lease = WorksharingLease.Acquire(
            doc, CoordinateMatchService.WorkingSet(doc, link, a.Actions), "coordinate element");
        if (!lease.IsGranted)
        {
            result.CoordinatesSummary =
                $"Coordinates: skipped — {lease.DenialMessage}\nRun Match Coordinates to Link after they sync.";
            return CoordinateActions.None;
        }

        return a.Actions;
    }

    /// <summary>
    /// What Project Setup edits or deletes in the host: every original level (renamed, then deleted), the plan
    /// views on them (cascade-deleted with the level), the firm <c>AL_</c> templates (Toposolid hidden) and the
    /// Stage 1 link type (Room Bounding). The copied levels and created views are new and need no borrow.
    /// </summary>
    private static List<ElementId> ProjectSetupWorkingSet(Document doc, ElementId linkTypeId)
    {
        var levelIds = new HashSet<ElementId>(new FilteredElementCollector(doc).OfClass(typeof(Level)).ToElementIds());
        var ids = new List<ElementId>(levelIds) { linkTypeId };
        foreach (var view in new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>())
        {
            if (view.IsTemplate)
            {
                if (view.Name.StartsWith(SetupConstants.LightingTemplatePrefix, StringComparison.OrdinalIgnoreCase))
                    ids.Add(view.Id);
            }
            else if (view is ViewPlan plan && plan.GenLevel != null && levelIds.Contains(plan.GenLevel.Id))
            {
                ids.Add(view.Id);
            }
        }
        return ids;
    }

    private static List<View> CollectLinkedViews(Document linkDoc, ViewType viewType)
    {
        return new FilteredElementCollector(linkDoc)
            .OfClass(typeof(ViewPlan))
            .Cast<View>()
            .Where(v => !v.IsTemplate && v.ViewType == viewType)
            .OrderBy(v => v.Name)
            .ToList();
    }

}
