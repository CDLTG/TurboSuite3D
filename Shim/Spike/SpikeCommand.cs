#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TurboSuite.Shared.Constants;
using TurboSuite.Shared.Helpers;

namespace TurboSuite.Spike;

/// <summary>
/// TurboSpike — the throwaway diagnostic bench.
///
/// PURPOSE: an always-available (in dev) ribbon button whose <see cref="Execute"/> body is meant to be
/// SWAPPED per-investigation. When you need to know something about the running model before writing
/// targeted code — what a parameter's StorageType actually is, whether an API member exists on this
/// Revit version, what a family's connectors/geometry look like — drop a probe here, build, and read
/// the dialog.
///
/// STATE: rides the shared <c>ExperimentalCommandsEnabled</c> gate in <see cref="App.TurboSuiteApplication"/>,
/// so it surfaces every dev session and is gated off in shipped builds — it never reaches production users.
///
/// Keep this ReadOnly and side-effect-free by default. If a probe needs to write, wrap it in a Transaction
/// and change the attribute for the duration of that spike — then revert. This file is scratch space; the
/// body below is only a sensible starting probe, not something to preserve.
/// </summary>
// CURRENT PROBE: TurboBubble linear feed "The line is not in the plane of view" — which Z does
// NewFamilyInstance(line, LinearFeedDetail symbol, view) accept in this plan view? Every attempt is
// rolled back; the model is left unchanged.
[Transaction(TransactionMode.Manual)]
public class SpikeCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        UIDocument uidoc = commandData.Application.ActiveUIDocument;
        if (uidoc?.Document == null)
        {
            TaskDialog.Show("TurboSpike", "No active document.");
            return Result.Cancelled;
        }

        Document doc = uidoc.Document;
        View view = doc.ActiveView;
        var sb = new StringBuilder();
        sb.AppendLine($"Revit {commandData.Application.Application.VersionNumber} — view '{view.Name}' ({view.ViewType}), scale 1:{view.Scale}");

        // ---- View frame ----
        sb.AppendLine();
        sb.AppendLine("VIEW");
        sb.AppendLine($"  Origin            = {Fmt(view.Origin)}");
        sb.AppendLine($"  ViewDirection     = {Fmt(view.ViewDirection)}");
        sb.AppendLine($"  Dependent         = {view.GetPrimaryViewId() != ElementId.InvalidElementId}");
        var sketch = view.SketchPlane;
        sb.AppendLine(sketch == null
            ? "  SketchPlane       = (none)"
            : $"  SketchPlane       = '{sketch.Name}' origin {Fmt(sketch.GetPlane().Origin)} normal {Fmt(sketch.GetPlane().Normal)}");

        Level level = (view as ViewPlan)?.GenLevel;
        if (level != null)
        {
            sb.AppendLine($"  GenLevel          = '{level.Name}'");
            sb.AppendLine($"  ProjectElevation  = {level.ProjectElevation:F4} ft");
            sb.AppendLine($"  Elevation         = {level.Elevation:F4} ft");
        }
        else sb.AppendLine("  GenLevel          = (none)");

        if (view is ViewPlan plan && plan.GetViewRange() is PlanViewRange range)
        {
            sb.AppendLine($"  Cut plane offset  = {range.GetOffset(PlanViewPlane.CutPlane):F4} ft");
        }

        // ---- Selected fixture (optional) ----
        XYZ anchor = new XYZ(view.Origin.X, view.Origin.Y, 0);
        double? fixtureZ = null;
        var selId = uidoc.Selection.GetElementIds().FirstOrDefault();
        if (selId != null && doc.GetElement(selId) is Element sel)
        {
            FamilyInstance fi = sel as FamilyInstance
                ?? (sel is IndependentTag t ? t.GetTaggedLocalElementIds().Select(doc.GetElement).OfType<FamilyInstance>().FirstOrDefault() : null);
            if (fi != null)
            {
                sb.AppendLine();
                sb.AppendLine($"FIXTURE  {fi.Symbol.FamilyName} : {fi.Name}  (Id {fi.Id})");
                sb.AppendLine($"  Host = {(fi.Host == null ? "null" : fi.Host.GetType().Name)}, HostFace = {(fi.HostFace == null ? "null" : "set")}");
                if (fi.Location is LocationCurve lc)
                {
                    var c = lc.Curve;
                    sb.AppendLine($"  LocationCurve {Fmt(c.GetEndPoint(0))} → {Fmt(c.GetEndPoint(1))}");
                    anchor = c.Evaluate(0.5, true);
                }
                else if (fi.Location is LocationPoint lp)
                {
                    sb.AppendLine($"  LocationPoint {Fmt(lp.Point)}");
                    anchor = lp.Point;
                }
                fixtureZ = anchor.Z;
                var conn = GeometryHelper.GetElectricalConnector(fi);
                if (conn != null) sb.AppendLine($"  Connector origin {Fmt(conn.Origin)}");
            }
        }
        else
        {
            sb.AppendLine();
            sb.AppendLine("(No fixture selected — testing at the view origin's XY. Select the tape fixture for a closer repro.)");
        }

        // ---- Detail family ----
        var detailSymbol = ParameterHelper.FindByRole(doc, BuiltInCategory.OST_DetailComponents, Roles.LinearFeedDetail);
        sb.AppendLine();
        if (detailSymbol == null)
        {
            sb.AppendLine("DETAIL: no LinearFeedDetail-role family loaded — cannot test placement.");
            TaskDialog.Show("TurboSpike", sb.ToString());
            return Result.Succeeded;
        }
        var placementType = detailSymbol.Family.FamilyPlacementType;
        sb.AppendLine($"DETAIL  {detailSymbol.FamilyName} : {detailSymbol.Name}  placement={placementType}");

        // ---- Candidate Zs ----
        var candidates = new List<(string Label, double Z)>
        {
            ("view.Origin.Z (current code)", view.Origin.Z),
            ("0.0", 0.0),
        };
        if (level != null)
        {
            candidates.Add(("GenLevel.ProjectElevation", level.ProjectElevation));
            candidates.Add(("GenLevel.Elevation", level.Elevation));
        }
        if (sketch != null) candidates.Add(("SketchPlane origin Z", sketch.GetPlane().Origin.Z));
        if (fixtureZ.HasValue) candidates.Add(("fixture location Z", fixtureZ.Value));

        sb.AppendLine();
        sb.AppendLine("PLACEMENT ATTEMPTS (each rolled back)");
        foreach (var (label, z) in candidates)
        {
            var start = new XYZ(anchor.X, anchor.Y, z);
            var end = start + XYZ.BasisX * 0.5;
            string result;
            using (var tx = new Transaction(doc, "TurboSpike probe"))
            {
                tx.Start();
                try
                {
                    if (!detailSymbol.IsActive) detailSymbol.Activate();
                    FamilyInstance inst = placementType == FamilyPlacementType.CurveBasedDetail
                        ? doc.Create.NewFamilyInstance(Line.CreateBound(start, end), detailSymbol, view)
                        : doc.Create.NewFamilyInstance(start, detailSymbol, view);
                    doc.Regenerate();
                    string landed = inst.Location is LocationCurve ilc ? $" → landed Z {ilc.Curve.GetEndPoint(0).Z:F4}"
                        : inst.Location is LocationPoint ilp ? $" → landed Z {ilp.Point.Z:F4}" : "";
                    result = "OK" + landed;
                }
                catch (Exception ex)
                {
                    result = $"FAIL: {ex.GetType().Name}: {ex.Message.Replace("\n", " ")}";
                }
                tx.RollBack();
            }
            sb.AppendLine($"  {label,-30} Z={z,12:F4}  {result}");
        }

        TaskDialog.Show("TurboSpike", sb.ToString());
        return Result.Succeeded;
    }

    private static string Fmt(XYZ p) => $"({p.X:F3}, {p.Y:F3}, {p.Z:F4})";
}
