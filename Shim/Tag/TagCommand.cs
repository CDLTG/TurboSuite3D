using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TurboSuite.Shared.Constants;
using TurboSuite.Shared.Helpers;
using TurboSuite.Shared.Services;
using TurboSuite.Tag.Constants;
using TurboSuite.Tag.Helpers;
using TurboSuite.Tag.Models;
using TurboSuite.Tag.Services;
using TurboSuite.Tag.Views;

namespace TurboSuite.Tag;

/// <summary>
/// TurboTag — batch-places type tags on selected lighting fixtures, devices (power supplies, keypads),
/// and shade motors. Preconditions: tag families per Shim/Tag/README.md must be loaded; selection must contain
/// at least one supported instance. Works in both 3D-hosted and 2D-drafting workflows.
///
/// <para><b>Worksharing:</b> before placing anything, the run leases every tag in the active view on the
/// selected elements (a superset of the re-run deletes); combined linear tagging also leases the run members
/// whose Run Length it writes. New tags need no borrow. A refusal or rolled-back commit returns a
/// non-Succeeded result, so Revit discards everything the run placed.</para>
/// </summary>
[Transaction(TransactionMode.Manual)]
public class TagCommand : IExternalCommand
{
    private IntPtr _revitHandle;

    // Every element a placement path skipped, with why — reported once at the end of a successful run.
    private readonly List<(FamilyInstance Element, string Reason)> _failures = new();

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        _failures.Clear();
        UIDocument uidoc = commandData.Application.ActiveUIDocument;
        Document doc = uidoc.Document;
        _revitHandle = commandData.Application.MainWindowHandle;

        try
        {
            if (!IsValidViewType(doc.ActiveView))
            {
                TaskDialog.Show("TurboTag", "Active view must be a Floor Plan or Reflected Ceiling Plan.");
                return Result.Cancelled;
            }

            // Every tag offset, scaled to the view being tagged.
            var g = new TagGeometry(PlanScaleHelper.Of(doc.ActiveView));

            var selectedIds = uidoc.Selection.GetElementIds();
            var selectedFixtures = FixtureSelectionService.GetSelectedLightingFixtures(doc, selectedIds);
            var selectedPowerSupplies = FixtureSelectionService.GetSelectedPowerSupplies(doc, selectedIds);
            var selectedKeypads = FixtureSelectionService.GetSelectedKeypads(doc, selectedIds);
            var selectedShades = FixtureSelectionService.GetSelectedShades(doc, selectedIds);
            if (selectedFixtures.Count == 0 && selectedPowerSupplies.Count == 0 && selectedKeypads.Count == 0
                && selectedShades.Count == 0)
            {
                TaskDialog.Show("TurboTag", "No lighting fixtures, power supplies, keypads, or shades selected.\nSelect at least one.");
                return Result.Cancelled;
            }

            var taggedIds = new HashSet<ElementId>(selectedFixtures.Concat(selectedPowerSupplies).Concat(selectedKeypads)
                .Concat(selectedShades).Select(f => f.Id));
            var existingTagIds = new FilteredElementCollector(doc, doc.ActiveView.Id)
                .OfClass(typeof(IndependentTag))
                .Cast<IndependentTag>()
                .Where(tag => tag.GetTaggedLocalElementIds().Any(taggedIds.Contains))
                .Select(tag => tag.Id);
            if (!Lease(doc, existingTagIds, "tag"))
                return Result.Cancelled;

            // Line-based wins: the face-based path needs a LocationPoint, and tape hosted on a wall face
            // also reads IsOnVerticalFace, so it used to land there and silently get no tag.
            var lineBasedFixtures = selectedFixtures.Where(GeometryHelper.IsLineBasedFixture).ToList();
            var faceBasedFixtures = selectedFixtures.Where(f => !GeometryHelper.IsLineBasedFixture(f) && (GeometryHelper.IsOnVerticalFace(f) || GeometryHelper.IsWallSconce(f) || GeometryHelper.IsVerticalFamily(f))).ToList();
            var pointBasedFixtures = selectedFixtures.Where(f => !GeometryHelper.IsLineBasedFixture(f) && !GeometryHelper.IsOnVerticalFace(f) && !GeometryHelper.IsWallSconce(f) && !GeometryHelper.IsVerticalFamily(f)).ToList();

            if (faceBasedFixtures.Count > 0)
            {
                FamilySymbol? tagType = TagTypeService.GetTagType(doc);
                if (tagType == null)
                {
                    TaskDialog.Show("TurboTag", $"No {Roles.Label(Roles.FixtureTypeTag)} found.\nLoad a tag family whose '{ParameterNames.TurboSuiteRole}' is '{Roles.FixtureTypeTag}'.");
                    return Result.Cancelled;
                }

                PlaceTagsFaceBased(doc, faceBasedFixtures, tagType, g);
            }

            if (lineBasedFixtures.Count > 0)
            {
                TagDirection linearChoice = PromptForDirectionLinear();
                if (linearChoice == TagDirection.None)
                {
                    return Result.Cancelled;
                }

                if (linearChoice == TagDirection.Combined || linearChoice == TagDirection.CombinedForced)
                {
                    bool forced = linearChoice == TagDirection.CombinedForced;
                    Result combinedResult = HandleCombinedLinear(doc, lineBasedFixtures, forced, g);
                    if (combinedResult != Result.Succeeded)
                        return combinedResult;
                }
                else
                {
                    string linearTypeName = linearChoice == TagDirection.Up ? "Tag_Top" : "Tag_Bottom";
                    FamilySymbol? linearTagType = TagTypeService.GetLinearTagType(doc, linearTypeName);
                    if (linearTagType == null)
                    {
                        TaskDialog.Show("TurboTag", $"No {Roles.Label(Roles.LinearTag)} (type '{linearTypeName}') found.\nLoad a tag family whose '{ParameterNames.TurboSuiteRole}' is '{Roles.LinearTag}'.");
                        return Result.Cancelled;
                    }

                    PlaceTags(doc, lineBasedFixtures, linearTagType, linearChoice, g, true);
                }
            }

            if (pointBasedFixtures.Count > 0)
            {
                FamilySymbol? tagType = TagTypeService.GetTagType(doc);
                if (tagType == null)
                {
                    TaskDialog.Show("TurboTag", $"No {Roles.Label(Roles.FixtureTypeTag)} found.\nLoad a tag family whose '{ParameterNames.TurboSuiteRole}' is '{Roles.FixtureTypeTag}'.");
                    return Result.Cancelled;
                }

                TagDirection direction = PromptForDirection();
                if (direction == TagDirection.None)
                {
                    return Result.Cancelled;
                }

                PlaceTags(doc, pointBasedFixtures, tagType, direction, g);
            }

            if (selectedPowerSupplies.Count > 0)
            {
                FamilySymbol? switchIdTagType = TagTypeService.GetSwitchIdTagType(doc);
                if (switchIdTagType == null)
                {
                    TaskDialog.Show("TurboTag", $"No {Roles.Label(Roles.SwitchIdTag)} found.\nLoad a tag family whose '{ParameterNames.TurboSuiteRole}' is '{Roles.SwitchIdTag}'.");
                    return Result.Cancelled;
                }

                PlaceCenteredTags(doc, selectedPowerSupplies, switchIdTagType, "TurboTag - Place Power Supply Tags");
            }

            if (selectedKeypads.Count > 0)
            {
                FamilySymbol? keypadTagType = TagTypeService.GetKeypadTagType(doc);
                if (keypadTagType == null)
                {
                    TaskDialog.Show("TurboTag", $"No {Roles.Label(Roles.KeypadTag)} found.\nLoad a tag family whose '{ParameterNames.TurboSuiteRole}' is '{Roles.KeypadTag}'.");
                    return Result.Cancelled;
                }

                FamilySymbol? keypadTwoGangTagType = TagTypeService.GetKeypadTagType(doc, TagConstants.KeypadTwoGangTypeName);

                PlaceKeypadTags(doc, selectedKeypads, keypadTagType, keypadTwoGangTagType, g);
            }

            if (selectedShades.Count > 0)
            {
                FamilySymbol? shadeTagType = TagTypeService.GetShadeTagType(doc);
                if (shadeTagType == null)
                {
                    TaskDialog.Show("TurboTag", $"No {Roles.Label(Roles.ShadeTag)} found.\nLoad a tag family whose '{ParameterNames.TurboSuiteRole}' is '{Roles.ShadeTag}'.");
                    return Result.Cancelled;
                }

                // The tag reads Circuit Number and sits on the motor's center; the family's
                // "Rotate with component" carries the rotation, so no offset or turn here.
                PlaceCenteredTags(doc, selectedShades, shadeTagType, "TurboTag - Place Shade Tags");
            }

            ReportFailures(uidoc);
            return Result.Succeeded;
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            return Result.Cancelled;
        }
        catch (WorksharingException ex)
        {
            // Failed discards every commit of this run (see CLAUDE.md "Command return value rolls back saves").
            TaskDialog.Show("TurboTag", $"{ex.Message}\n\nNo changes were made.");
            return Result.Failed;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            TaskDialog.Show("TurboTag Error", $"An unexpected error occurred:\n{ex.Message}");
            return Result.Failed;
        }
    }

    /// <summary>Borrow a working set; on refusal show why and return false (the caller returns Cancelled,
    /// which also discards anything an earlier phase of the run placed).</summary>
    private static bool Lease(Document doc, IEnumerable<ElementId> workingSet, string itemNoun)
    {
        var lease = WorksharingLease.Acquire(doc, workingSet, itemNoun);
        if (lease.IsGranted) return true;
        TaskDialog.Show("TurboTag", lease.DenialMessage);
        return false;
    }

    /// <summary>Record an element the run could not tag; always returns false so a TryPlace* can
    /// <c>return Fail(...)</c>.</summary>
    private bool Fail(FamilyInstance element, string reason)
    {
        _failures.Add((element, reason));
        return false;
    }

    /// <summary>Name every element the run could not tag and leave them selected, so a skip is never silent.
    /// Successes are not reported.</summary>
    private void ReportFailures(UIDocument uidoc)
    {
        if (_failures.Count == 0)
            return;

        const int maxListed = 15;
        var lines = _failures.Take(maxListed)
            .Select(f => $"  {f.Element.Symbol?.FamilyName} : {f.Element.Symbol?.Name} (id {f.Element.Id}): {f.Reason}");
        string more = _failures.Count > maxListed ? $"\n  …and {_failures.Count - maxListed} more" : string.Empty;
        string noun = _failures.Count == 1 ? "element was" : "elements were";

        uidoc.Selection.SetElementIds(_failures.Select(f => f.Element.Id).Distinct().ToList());
        TaskDialog.Show("TurboTag",
            $"{_failures.Count} {noun} not tagged (left selected):\n{string.Join("\n", lines)}{more}");
    }

    private static bool IsValidViewType(View view)
    {
        return view.ViewType == ViewType.FloorPlan || view.ViewType == ViewType.CeilingPlan;
    }

    private TagDirection PromptForDirectionLinear()
        => PromptForDirection(includeLeftRight: false, includeCombined: true);

    private TagDirection PromptForDirectionLinearUpDownOnly()
        => PromptForDirection(includeLeftRight: false, includeCombined: false);

    private TagDirection PromptForDirection()
        => PromptForDirection(includeLeftRight: true, includeCombined: false);

    private TagDirection PromptForDirection(bool includeLeftRight, bool includeCombined = false)
    {
        var dialog = new TagDirectionDialog(includeLeftRight, _revitHandle, includeCombined);
        return dialog.ShowDialog() == true ? dialog.SelectedDirection : TagDirection.None;
    }

    private void DeleteExistingTags(Document doc, ElementId fixtureId, ElementId viewId, string tagRole)
    {
        var tagsToDelete = new FilteredElementCollector(doc, viewId)
            .OfClass(typeof(IndependentTag))
            .Cast<IndependentTag>()
            .Where(tag =>
            {
                if (!tag.GetTaggedLocalElementIds().Contains(fixtureId))
                    return false;

                ElementId typeId = tag.GetTypeId();
                if (typeId == ElementId.InvalidElementId)
                    return false;

                FamilySymbol? tagSymbol = doc.GetElement(typeId) as FamilySymbol;
                return tagSymbol != null &&
                       ParameterHelper.GetRole(tagSymbol) == tagRole;
            })
            .Select(tag => tag.Id)
            .ToList();

        if (tagsToDelete.Count > 0)
        {
            doc.Delete(tagsToDelete);
        }
    }

    private int PlaceTags(Document doc, List<FamilyInstance> fixtures, FamilySymbol tagType, TagDirection direction, TagGeometry g, bool isLineBased = false)
    {
        int successCount = 0;
        View activeView = doc.ActiveView;
        ElementId tagTypeId = tagType.Id;
        ElementId viewId = activeView.Id;
        string tagRole = ParameterHelper.GetRole(tagType);

        using (var trans = new Transaction(doc, "TurboTag - Place Tags"))
        {
            var failureOptions = trans.GetFailureHandlingOptions();
            failureOptions.SetFailuresPreprocessor(new TagFailurePreprocessor());
            trans.SetFailureHandlingOptions(failureOptions);

            trans.Start();

            foreach (FamilyInstance fixture in fixtures)
            {
                DeleteExistingTags(doc, fixture.Id, viewId, tagRole);

                if (TryPlaceTag(doc, fixture, tagTypeId, viewId, direction, g, isLineBased))
                {
                    successCount++;
                }
            }

            CommitGuard.CommitOrThrow(trans);
        }

        return successCount;
    }

    /// <summary>Tag each element at its own center with no offset — power supplies (Switch ID) and shade
    /// motors (Circuit Number). A point family's center is its location point; a line-based one's is its
    /// line's midpoint.</summary>
    private int PlaceCenteredTags(Document doc, List<FamilyInstance> elements, FamilySymbol tagType, string transactionName)
    {
        int successCount = 0;
        View activeView = doc.ActiveView;
        ElementId tagTypeId = tagType.Id;
        ElementId viewId = activeView.Id;
        string tagRole = ParameterHelper.GetRole(tagType);

        using (var trans = new Transaction(doc, transactionName))
        {
            var failureOptions = trans.GetFailureHandlingOptions();
            failureOptions.SetFailuresPreprocessor(new TagFailurePreprocessor());
            trans.SetFailureHandlingOptions(failureOptions);

            trans.Start();

            foreach (FamilyInstance element in elements)
            {
                DeleteExistingTags(doc, element.Id, viewId, tagRole);

                if (TryPlaceCenteredTag(doc, element, tagTypeId, viewId))
                {
                    successCount++;
                }
            }

            CommitGuard.CommitOrThrow(trans);
        }

        return successCount;
    }

    private bool TryPlaceCenteredTag(Document doc, FamilyInstance element, ElementId tagTypeId, ElementId viewId)
    {
        try
        {
            XYZ? location = GeometryHelper.GetFixtureLocation(element);
            if (location == null)
                return Fail(element, "no location");

            var reference = new Reference(element);
            IndependentTag? tag = IndependentTag.Create(
                doc, tagTypeId, viewId, reference,
                addLeader: false,
                TagOrientation.Horizontal,
                location);

            return tag != null || Fail(element, "Revit did not create the tag");
        }
        catch (Exception ex)
        {
            return Fail(element, ex.Message);
        }
    }

    private int PlaceKeypadTags(Document doc, List<FamilyInstance> keypads, FamilySymbol tagType, FamilySymbol? twoGangTagType, TagGeometry g)
    {
        int successCount = 0;
        View activeView = doc.ActiveView;
        ElementId defaultTagTypeId = tagType.Id;
        ElementId twoGangTagTypeId = twoGangTagType?.Id ?? ElementId.InvalidElementId;
        ElementId viewId = activeView.Id;
        string tagRole = ParameterHelper.GetRole(tagType);

        using (var trans = new Transaction(doc, "TurboTag - Place Keypad Tags"))
        {
            var failureOptions = trans.GetFailureHandlingOptions();
            failureOptions.SetFailuresPreprocessor(new TagFailurePreprocessor());
            trans.SetFailureHandlingOptions(failureOptions);

            trans.Start();

            foreach (FamilyInstance keypad in keypads)
            {
                DeleteExistingTags(doc, keypad.Id, viewId, tagRole);

                bool isTwoGang = keypad.LookupParameter(TagConstants.KeypadTwoGangParamName)?.AsInteger() == 1;
                ElementId tagTypeId = isTwoGang && twoGangTagTypeId != ElementId.InvalidElementId
                    ? twoGangTagTypeId
                    : defaultTagTypeId;

                if (TryPlaceKeypadTag(doc, keypad, tagTypeId, viewId, g))
                {
                    successCount++;
                }
            }

            CommitGuard.CommitOrThrow(trans);
        }

        return successCount;
    }

    private bool TryPlaceKeypadTag(Document doc, FamilyInstance keypad, ElementId tagTypeId, ElementId viewId, TagGeometry g)
    {
        try
        {
            if (keypad.Location is not LocationPoint locPoint)
                return Fail(keypad, "no location point");

            XYZ keypadLocation = locPoint.Point;

            var reference = new Reference(keypad);
            IndependentTag? tag = IndependentTag.Create(
                doc, tagTypeId, viewId, reference,
                addLeader: false,
                TagOrientation.Horizontal,
                keypadLocation);

            if (tag == null)
                return Fail(keypad, "Revit did not create the tag");

            XYZ globalOffset;
            double angle;

            // Derive the outward wall normal from the keypad's OWN transform
            // (HandOrientation × FacingOrientation, i.e. the transform Z axis) — NOT by
            // re-resolving the host-face reference across the link. That resolution only
            // yields a PlanarFace when the host is a wall (a top-level BREP solid face,
            // REFERENCE_TYPE_SURFACE); for keypads face-hosted to a *family* in the link
            // (casework, doors — nested GeometryInstance geometry) the reference comes back
            // LINEAR/NONE and never resolves, so the offset collapsed to zero (tag on wall)
            // or flipped to the opposite face. The transform is baked at placement and stable.
            // Verified in-model via TurboSpike.
            //
            // We gate on whether this normal has a usable HORIZONTAL component rather than on
            // HostFace: it is usable for every wall-oriented keypad — including an orphaned
            // face-based "(Hosted)" keypad whose host is null but whose transform still encodes
            // the wall frame (Facing = (0,0,1)). It is degenerate (vertical) only for a genuine
            // 2D drafting keypad (Facing in-plane), which falls through to the BasisX path below.
            XYZ wallNormal = keypad.HandOrientation.CrossProduct(keypad.FacingOrientation);
            XYZ horizontalNormal = new XYZ(wallNormal.X, wallNormal.Y, 0);

            if (horizontalNormal.GetLength() > 0.001)
            {
                // Mirror-corrected outward normal from the shared helper (horizontalNormal above is
                // used only as the wall-vs-2D gate). Raw Hand × Facing points INTO the wall for a
                // mirrored keypad, which placed the tag on the wrong side. See GetWallFaceNormalFromTransform.
                XYZ offsetDirection = GeometryHelper.GetWallFaceNormalFromTransform(keypad);
                globalOffset = offsetDirection * g.KeypadOffsetFeet;

                // Rotate tag to align with the wall direction (perpendicular to offset)
                XYZ hand = -keypad.HandOrientation;
                angle = Math.Atan2(hand.Y, hand.X);
            }
            else
            {
                // Genuine 2D drafting keypad: facing is in-plane, so Hand × Facing is vertical.
                // BasisX rotation of a local +Y offset works directly in the horizontal plane.
                XYZ localOffset = new XYZ(0, g.KeypadOffsetFeet, 0);
                globalOffset = TagPlacementService.TransformToGlobal(keypad, localOffset);

                angle = GeometryHelper.GetTransformAngle(keypad.GetTransform());
            }

            if (!globalOffset.IsZeroLength())
            {
                ElementTransformUtils.MoveElement(doc, tag.Id, globalOffset);
            }

            if (Math.Abs(angle) > 0.001)
            {
                XYZ tagPosition = keypadLocation + globalOffset;
                Line axis = Line.CreateBound(tagPosition, tagPosition + XYZ.BasisZ);
                ElementTransformUtils.RotateElement(doc, tag.Id, axis, angle);
            }

            return true;
        }
        catch (Exception ex)
        {
            return Fail(keypad, ex.Message);
        }
    }

    private int PlaceTagsFaceBased(Document doc, List<FamilyInstance> fixtures, FamilySymbol tagType, TagGeometry g)
    {
        int successCount = 0;
        View activeView = doc.ActiveView;
        ElementId tagTypeId = tagType.Id;
        ElementId viewId = activeView.Id;
        string tagRole = ParameterHelper.GetRole(tagType);

        using (var trans = new Transaction(doc, "TurboTag - Place Tags"))
        {
            var failureOptions = trans.GetFailureHandlingOptions();
            failureOptions.SetFailuresPreprocessor(new TagFailurePreprocessor());
            trans.SetFailureHandlingOptions(failureOptions);

            trans.Start();

            foreach (FamilyInstance fixture in fixtures)
            {
                DeleteExistingTags(doc, fixture.Id, viewId, tagRole);

                if (TryPlaceTagFaceBased(doc, fixture, tagTypeId, viewId, g))
                {
                    successCount++;
                }
            }

            CommitGuard.CommitOrThrow(trans);
        }

        return successCount;
    }

    private bool TryPlaceTagFaceBased(Document doc, FamilyInstance fixture, ElementId tagTypeId, ElementId viewId, TagGeometry g)
    {
        try
        {
            if (fixture.Location is not LocationPoint locPoint)
                return Fail(fixture, "no location point");

            XYZ fixtureLocation = locPoint.Point;

            var reference = new Reference(fixture);
            IndependentTag? tag = IndependentTag.Create(
                doc, tagTypeId, viewId, reference,
                addLeader: false,
                TagOrientation.Horizontal,
                fixtureLocation);

            if (tag == null)
                return Fail(fixture, "Revit did not create the tag");

            // Outward wall normal from the fixture's OWN transform, NOT by re-resolving the
            // host-face reference across the link. That resolution only yields a PlanarFace when
            // the host is a wall (a top-level BREP solid face, REFERENCE_TYPE_SURFACE); a sconce
            // face-hosted to a *family* in the link (casework, doors — nested GeometryInstance
            // geometry) would resolve LINEAR/NONE and never produce a normal (→ tag left on the
            // fixture). Same failure the keypad path had; see TryPlaceKeypadTag. Verified in-model
            // via TurboSpike: Hand × Facing matches the correctly-resolved normal on all 12 hosted
            // sconces on this job, and is degenerate (vertical) only for genuine 2D sconces, whose
            // in-plane FacingOrientation is the correct normal instead.
            XYZ offsetDirection = XYZ.Zero;
            XYZ wallNormal = fixture.HandOrientation.CrossProduct(fixture.FacingOrientation);
            XYZ horizontalNormal = new XYZ(wallNormal.X, wallNormal.Y, 0);

            if (horizontalNormal.GetLength() > 0.001)
            {
                // Mirror-corrected outward normal from the shared helper (horizontalNormal above is
                // the wall-vs-2D gate only). Raw Hand × Facing points INTO the wall for a mirrored
                // sconce. See GetWallFaceNormalFromTransform.
                offsetDirection = GeometryHelper.GetWallFaceNormalFromTransform(fixture);
            }
            else
            {
                // Genuine 2D sconce: facing is in-plane, so Hand × Facing is vertical.
                XYZ facing = fixture.FacingOrientation;
                XYZ horizontal = new XYZ(facing.X, facing.Y, 0);
                if (horizontal.GetLength() > 0.001)
                    offsetDirection = horizontal.Normalize();
            }

            if (!offsetDirection.IsZeroLength())
            {
                double symbolExtent = GeometryHelper.GetSymbolExtentInDirection(
                    fixture, doc.ActiveView, offsetDirection, g.DefaultSymbolSizeFeet);
                double offsetDistance = symbolExtent + g.VerticalOffsetFeet;

                XYZ globalOffset = offsetDirection * offsetDistance;
                ElementTransformUtils.MoveElement(doc, tag.Id, globalOffset);
            }

            return true;
        }
        catch (Exception ex)
        {
            return Fail(fixture, ex.Message);
        }
    }

    private static List<LinearRun> BuildForcedSingleRun(List<FamilyInstance> lineBasedFixtures)
    {
        if (lineBasedFixtures.Count == 0)
            return new List<LinearRun>();
        return new List<LinearRun> { new LinearRun(new List<FamilyInstance>(lineBasedFixtures)) };
    }

    private Result HandleCombinedLinear(Document doc, List<FamilyInstance> lineBasedFixtures, bool forced, TagGeometry g)
    {
        List<LinearRun> runs = forced
            ? BuildForcedSingleRun(lineBasedFixtures)
            : LinearRunService.BuildRuns(lineBasedFixtures);
        var multiRuns = runs.Where(r => r.Members.Count > 1).ToList();
        var singleRuns = runs.Where(r => r.Members.Count == 1).ToList();

        // Pre-flight: combined tag family must have both Top and Bottom types loaded.
        FamilySymbol? combinedTop = TagTypeService.GetCombinedLinearTagType(doc, "Tag_Top");
        FamilySymbol? combinedBottom = TagTypeService.GetCombinedLinearTagType(doc, "Tag_Bottom");
        if (combinedTop == null || combinedBottom == null)
        {
            TaskDialog.Show("TurboTag", $"No {Roles.Label(Roles.RunLengthTag)} (types 'Tag_Top' and 'Tag_Bottom') found.\nLoad a tag family whose '{ParameterNames.TurboSuiteRole}' is '{Roles.RunLengthTag}'.");
            return Result.Cancelled;
        }

        // Pre-flight: standard linear tag family must be loaded if any run-of-one will fall back.
        FamilySymbol? linearTop = null;
        FamilySymbol? linearBottom = null;
        if (singleRuns.Count > 0)
        {
            linearTop = TagTypeService.GetLinearTagType(doc, "Tag_Top");
            linearBottom = TagTypeService.GetLinearTagType(doc, "Tag_Bottom");
            if (linearTop == null || linearBottom == null)
            {
                TaskDialog.Show("TurboTag", $"No {Roles.Label(Roles.LinearTag)} (types 'Tag_Top' and 'Tag_Bottom') found.\nLoad a tag family whose '{ParameterNames.TurboSuiteRole}' is '{Roles.LinearTag}' (required for run-of-one fallback).");
                return Result.Cancelled;
            }
        }

        // Pre-flight: every fixture in every multi-fixture run must have a writable Run Length parameter.
        var missingParam = new List<string>();
        foreach (var run in multiRuns)
        {
            foreach (var member in run.Members)
            {
                Parameter? p = member.LookupParameter(TagConstants.RunLengthParamName);
                if (p == null || p.IsReadOnly || p.StorageType != StorageType.Double)
                {
                    string famName = member.Symbol?.Family?.Name ?? "(unknown family)";
                    string entry = $"{famName} (id {member.Id})";
                    if (!missingParam.Contains(entry))
                        missingParam.Add(entry);
                }
            }
        }

        if (missingParam.Count > 0)
        {
            string list = string.Join("\n  ", missingParam.Take(10));
            string suffix = missingParam.Count > 10 ? $"\n  …and {missingParam.Count - 10} more" : string.Empty;
            TaskDialog.Show("TurboTag",
                $"Combined tagging requires a writable Length instance parameter named '{TagConstants.RunLengthParamName}' on every fixture in a run.\nMissing or invalid on:\n  {list}{suffix}");
            return Result.Cancelled;
        }

        // Direction prompt for the combined run tag (and any run-of-one fallback tags).
        TagDirection direction = PromptForDirectionLinearUpDownOnly();
        if (direction == TagDirection.None)
            return Result.Cancelled;

        // Run Length is written onto every multi-run member.
        if (!Lease(doc, multiRuns.SelectMany(r => r.Members).Select(m => m.Id), "fixture"))
            return Result.Cancelled;

        FamilySymbol combinedTagType = direction == TagDirection.Up ? combinedTop : combinedBottom;
        FamilySymbol? singleTagType = direction == TagDirection.Up ? linearTop : linearBottom;

        View activeView = doc.ActiveView;
        ElementId viewId = activeView.Id;

        using (var trans = new Transaction(doc, "TurboTag - Place Combined Tags"))
        {
            var failureOptions = trans.GetFailureHandlingOptions();
            failureOptions.SetFailuresPreprocessor(new TagFailurePreprocessor());
            trans.SetFailureHandlingOptions(failureOptions);

            trans.Start();

            foreach (var run in multiRuns)
            {
                // Sum Linear Length across all members.
                double total = 0.0;
                foreach (var member in run.Members)
                {
                    Parameter? ll = member.LookupParameter(ParameterNames.LinearLength);
                    if (ll != null && ll.StorageType == StorageType.Double)
                        total += ll.AsDouble();
                }

                // Write total to the lead, clear on every other member.
                foreach (var member in run.Members)
                {
                    Parameter rl = member.LookupParameter(TagConstants.RunLengthParamName);
                    rl.Set(member.Id == run.Lead.Id ? total : 0.0);
                }

                // Remove existing linear/combined tags from every member in this view.
                foreach (var member in run.Members)
                {
                    DeleteExistingTags(doc, member.Id, viewId, Roles.LinearTag);
                    DeleteExistingTags(doc, member.Id, viewId, Roles.RunLengthTag);
                }

                TryPlaceTag(doc, run.Lead, combinedTagType.Id, viewId, direction, g, isLineBased: true);
            }

            // Run-of-one falls back to the standard linear tag.
            if (singleRuns.Count > 0 && singleTagType != null)
            {
                foreach (var run in singleRuns)
                {
                    var fixture = run.Members[0];
                    DeleteExistingTags(doc, fixture.Id, viewId, Roles.LinearTag);
                    DeleteExistingTags(doc, fixture.Id, viewId, Roles.RunLengthTag);

                    TryPlaceTag(doc, fixture, singleTagType.Id, viewId, direction, g, isLineBased: true);
                }
            }

            CommitGuard.CommitOrThrow(trans);
        }

        return Result.Succeeded;
    }

    private bool TryPlaceTag(Document doc, FamilyInstance fixture, ElementId tagTypeId, ElementId viewId, TagDirection direction, TagGeometry g, bool isLineBased = false)
    {
        try
        {
            XYZ fixtureLocation;

            if (isLineBased)
            {
                if (fixture.Location is not LocationCurve locCurve)
                    return Fail(fixture, "no location line");

                Curve curve = locCurve.Curve;
                fixtureLocation = curve.Evaluate(0.5, true);
            }
            else
            {
                if (fixture.Location is not LocationPoint locPoint)
                    return Fail(fixture, "no location point");

                fixtureLocation = locPoint.Point;
            }

            var reference = new Reference(fixture);
            IndependentTag? tag = IndependentTag.Create(
                doc, tagTypeId, viewId, reference,
                addLeader: false,
                TagOrientation.Horizontal,
                fixtureLocation);

            if (tag == null)
                return Fail(fixture, "Revit did not create the tag");

            XYZ globalOffset;

            if (isLineBased && GeometryHelper.IsVerticalLineBasedFixture(fixture))
            {
                // Tape run up a wall projects to a point in plan: there is no line to offset across, so push
                // the tag off the wall face like a WallVertical fixture. The Top/Bottom tag type still stands.
                XYZ outward = GeometryHelper.GetWallFaceNormalFromTransform(fixture);
                double symbolExtent = GeometryHelper.GetSymbolExtentInDirection(
                    fixture, doc.ActiveView, outward, g.DefaultSymbolSizeFeet);
                globalOffset = outward * (symbolExtent + g.VerticalOffsetFeet);
            }
            else
            {
                XYZ localOffset;

                if (isLineBased)
                {
                    bool isReversed = TagPlacementService.IsLineReversed(fixture);
                    localOffset = TagPlacementService.CalculateLinearOffset(direction, isReversed, g);
                }
                else
                {
                    var (symbolLength, symbolWidth) = GeometryHelper.GetSymbolExtents(fixture, doc.ActiveView, g.DefaultSymbolSizeFeet);
                    double tagWidth = TagPlacementService.EstimateTagWidth(tag, doc, viewId, g);
                    localOffset = TagPlacementService.CalculateOffset(direction, symbolLength, symbolWidth, tagWidth, g);
                }

                globalOffset = TagPlacementService.TransformToGlobal(fixture, localOffset);
            }

            if (!globalOffset.IsZeroLength())
            {
                ElementTransformUtils.MoveElement(doc, tag.Id, globalOffset);
            }

            return true;
        }
        catch (Exception ex)
        {
            return Fail(fixture, ex.Message);
        }
    }
}
