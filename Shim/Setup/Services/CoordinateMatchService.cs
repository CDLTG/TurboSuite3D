#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;

namespace TurboSuite.Setup.Services;

/// <summary>
/// What <see cref="CoordinateMatchService.Assess"/> found for one architect's link. Read-only: assessing changes
/// nothing, so the Stage 1 window can assess on open and whenever the link changes.
/// </summary>
internal sealed class CoordinateAssessment
{
    public ElementId LinkInstanceId { get; set; }
    public string LinkName { get; set; }

    /// <summary>The open document is a template (<c>.rte</c>). Nothing is planned.</summary>
    public bool IsTemplate { get; set; }

    public CoordinateState State { get; set; }

    /// <summary>The planned changes. Always <see cref="CoordinateActions.None"/> for a template.</summary>
    public CoordinateActions Actions { get; set; }

    public XYZ LinkOffset { get; set; }
    public double LinkRotationDeg { get; set; }

    /// <summary>Largest disagreement between the two shared frames at the sample points, in feet.</summary>
    public double WorstSharedDelta { get; set; }

    /// <summary>The architect's Project Base Point minus ours, host internal feet.</summary>
    public XYZ PbpDelta { get; set; }

    public bool LinkPinned { get; set; }
    public int Placements { get; set; }

    /// <summary>
    /// Example of what our Survey-Point-based level heads will read after Acquire: the architect's level nearest
    /// the internal origin and its shared elevation. Null when there is no Acquire or no level to show.
    /// </summary>
    public string LevelHeadExample { get; set; }

    public bool HasActions => !Actions.NothingToDo;

    /// <summary>True when the state refuses the match (or it's a template). The reason is <see cref="RefusalReason"/>.</summary>
    public bool IsRefused =>
        IsTemplate ||
        State == CoordinateState.SharedOnly ||
        State == CoordinateState.Misplaced ||
        State == CoordinateState.MultiplePlacements;
}

/// <summary>What <see cref="CoordinateMatchService.Apply"/> changed.</summary>
internal sealed class CoordinateApplyResult
{
    public bool Acquired { get; set; }

    /// <summary>How far the Project Base Point moved (internal feet), or null when it didn't move.</summary>
    public XYZ PbpMovedBy { get; set; }

    public bool Pinned { get; set; }
}

/// <summary>
/// Matches our model's coordinates to the architect's link: <b>Acquire Coordinates</b>, move our Project Base Point
/// onto theirs, pin the link. The decision is the pure <see cref="CoordinateAlignment"/> classifier in Core; this
/// gathers its input from the model and runs the planned actions.
///
/// <para>Spike-confirmed (Revit 2025.4, Cactus Wren + a 2D test project):</para>
/// <list type="bullet">
/// <item><c>Document.AcquireCoordinates</c> exists in 2024/2025/2026 and <b>requires an open transaction</b>.</item>
/// <item>Acquire modifies exactly <b>5 elements</b> and adds/deletes none: <c>doc.SiteLocation</c>,
/// <c>doc.ActiveProjectLocation</c>, the Survey Point, the Project Base Point and the link instance (its Shared Site
/// goes <c>&lt;Not Shared&gt;</c> → <c>Internal</c>). Project Information is untouched.</item>
/// <item>Re-acquiring throws (<c>InvalidOperationException</c>, "coordinate system … the same"), as does a link
/// placed more than once. So the classifier pre-checks; nothing relies on the message.</item>
/// <item>Acquire moves our Survey Point onto the link's, and <b>always overwrites geolocation</b> with the link's
/// (unlike Revit's UI, which asks).</item>
/// <item>Acquire does <b>not</b> move the Project Base Point. Moving it with <c>ElementTransformUtils.MoveElement</c>
/// (internal frame) changes nothing else: geometry, Survey Point, link transform and <c>Level.ProjectElevation</c>
/// all stay put. It modifies 2 elements: the PBP and the active <c>ProjectLocation</c>.</item>
/// <item>The firm level head type bases on the Survey Point, so after Acquire <c>Level.Elevation</c> reads the
/// real-world height (e.g. +1360') while <c>ProjectElevation</c> is unchanged.</item>
/// </list>
/// Not yet probed on a workshared model: see "Open questions" in <c>Shim/Shared/Services/WORKSHARING.md</c>.
/// </summary>
internal static class CoordinateMatchService
{
    /// <summary>Host internal points read in both shared frames (the spike's sample set).</summary>
    private static readonly XYZ[] SamplePoints =
    {
        new XYZ(0, 0, 0),
        new XYZ(100, 0, 0),
        new XYZ(0, 100, 0),
        new XYZ(0, 0, 10),
        new XYZ(-250, 400, 30),
    };

    /// <summary>True when <paramref name="doc"/> is a project template. An unsaved project (no path) is a project.</summary>
    public static bool IsTemplate(Document doc) =>
        !string.IsNullOrEmpty(doc.PathName) &&
        string.Equals(Path.GetExtension(doc.PathName), ".rte", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads how our coordinates relate to <paramref name="link"/> and plans the match. Read-only.
    /// The link must be loaded (<c>GetLinkDocument() != null</c>); both callers only offer loaded links.
    /// </summary>
    public static CoordinateAssessment Assess(Document doc, RevitLinkInstance link)
    {
        if (doc == null) throw new ArgumentNullException(nameof(doc));
        if (link == null) throw new ArgumentNullException(nameof(link));
        Document linkDoc = link.GetLinkDocument()
            ?? throw new InvalidOperationException("The architect's link is not loaded.");

        Transform t = link.GetTotalTransform();
        Transform inverse = t.Inverse;

        ProjectLocation hostLocation = doc.ActiveProjectLocation;
        ProjectLocation linkLocation = linkDoc.ActiveProjectLocation;
        var samples = new List<SharedSample>(SamplePoints.Length);
        foreach (XYZ p in SamplePoints)
        {
            ProjectPosition host = hostLocation.GetProjectPosition(p);
            ProjectPosition linked = linkLocation.GetProjectPosition(inverse.OfPoint(p));
            samples.Add(new SharedSample(
                host.EastWest, host.NorthSouth, host.Elevation,
                linked.EastWest, linked.NorthSouth, linked.Elevation));
        }

        ElementId typeId = link.GetTypeId();
        int placements = new FilteredElementCollector(doc)
            .OfClass(typeof(RevitLinkInstance))
            .Cast<RevitLinkInstance>()
            .Count(l => l.GetTypeId() == typeId);

        XYZ pbpDelta = PbpDelta(doc, linkDoc, t);
        double rotation = Math.Atan2(t.BasisX.Y, t.BasisX.X);

        var input = new CoordinateInput(
            placements,
            new Vector3D(t.Origin.X, t.Origin.Y, t.Origin.Z),
            rotation,
            samples,
            new Vector3D(pbpDelta.X, pbpDelta.Y, pbpDelta.Z),
            link.Pinned);

        CoordinateState state = CoordinateAlignment.Classify(input);
        bool template = IsTemplate(doc);
        CoordinateActions actions = template ? CoordinateActions.None : CoordinateAlignment.Plan(state, input);

        return new CoordinateAssessment
        {
            LinkInstanceId = link.Id,
            // The type name (the file name): the instance name ends in its Shared Site, which Acquire changes
            // from "<Not Shared>" to "Internal", so it would read differently before and after.
            LinkName = doc.GetElement(typeId)?.Name ?? link.Name,
            IsTemplate = template,
            State = state,
            Actions = actions,
            LinkOffset = t.Origin,
            LinkRotationDeg = rotation * 180.0 / Math.PI,
            WorstSharedDelta = CoordinateAlignment.WorstSharedDelta(samples),
            PbpDelta = pbpDelta,
            LinkPinned = link.Pinned,
            Placements = placements,
            LevelHeadExample = actions.Acquire ? LevelHeadExample(doc, linkDoc, linkLocation) : null,
        };
    }

    /// <summary>
    /// What the planned actions edit, and nothing else (WORKSHARING.md: working set = what the API calls directly
    /// edit). No actions → empty, so an already-matched project never borrows anything.
    /// </summary>
    public static List<ElementId> WorkingSet(Document doc, RevitLinkInstance link, CoordinateActions actions)
    {
        var ids = new HashSet<ElementId>();
        if (actions.Acquire)
        {
            ids.Add(doc.SiteLocation.Id);
            ids.Add(doc.ActiveProjectLocation.Id);
            ids.Add(BasePoint.GetSurveyPoint(doc).Id);
            ids.Add(BasePoint.GetProjectBasePoint(doc).Id);
            ids.Add(link.Id);
        }
        if (actions.MovePbp)
        {
            ids.Add(BasePoint.GetProjectBasePoint(doc).Id);
            ids.Add(doc.ActiveProjectLocation.Id);
        }
        if (actions.Pin)
            ids.Add(link.Id);
        return ids.ToList();
    }

    /// <summary>
    /// Runs the planned actions in order: Acquire, then the base-point move, then the pin.
    /// <b>The caller owns the open transaction</b> (Acquire throws without one).
    /// </summary>
    public static CoordinateApplyResult Apply(Document doc, RevitLinkInstance link, CoordinateActions actions)
    {
        var result = new CoordinateApplyResult();

        if (actions.Acquire)
        {
            doc.AcquireCoordinates(link.Id);
            result.Acquired = true;
        }

        if (actions.MovePbp)
        {
            // Re-read after Acquire. The spike says Acquire moves neither base point nor link, so this is the
            // assessed delta, but reading it fresh costs nothing.
            Document linkDoc = link.GetLinkDocument();
            XYZ delta = PbpDelta(doc, linkDoc, link.GetTotalTransform());
            if (delta.GetLength() > CoordinateAlignment.PbpTolerance)
            {
                BasePoint pbp = BasePoint.GetProjectBasePoint(doc);
                bool wasPinned = pbp.Pinned;
                if (wasPinned) pbp.Pinned = false;
                ElementTransformUtils.MoveElement(doc, pbp.Id, delta);
                if (wasPinned) pbp.Pinned = true;
                result.PbpMovedBy = delta;
            }
        }

        if (actions.Pin && !link.Pinned)
        {
            link.Pinned = true;
            result.Pinned = true;
        }

        return result;
    }

    /// <summary>One line per planned action, for the confirm dialog and the Stage 1 status line.</summary>
    public static List<string> DescribeActions(Document doc, CoordinateAssessment a)
    {
        var lines = new List<string>();
        if (a.Actions.Acquire)
        {
            lines.Add("Acquire the architect's coordinates. This replaces the project's geolocation with theirs.");
            lines.Add(a.LevelHeadExample != null
                ? $"Level heads will read real-world elevations ({a.LevelHeadExample})."
                : "Level heads will read real-world elevations.");
        }
        if (a.Actions.MovePbp)
            lines.Add($"Move the Project Base Point onto the architect's ({FormatLength(doc, a.PbpDelta.GetLength())}).");
        if (a.Actions.Pin)
            lines.Add("Pin the architect's link.");
        return lines;
    }

    /// <summary>What <see cref="Apply"/> did, one line per change (empty when nothing changed).</summary>
    public static List<string> DescribeApplied(Document doc, CoordinateApplyResult r)
    {
        var lines = new List<string>();
        if (r.Acquired) lines.Add("Coordinates acquired (geolocation replaced with the architect's).");
        if (r.PbpMovedBy != null)
            lines.Add($"Project Base Point moved onto the architect's ({FormatLength(doc, r.PbpMovedBy.GetLength())}).");
        if (r.Pinned) lines.Add("Link pinned.");
        return lines;
    }

    /// <summary>Why nothing will be changed, for a refusal. Null when the assessment isn't refused.</summary>
    public static string RefusalReason(Document doc, CoordinateAssessment a)
    {
        if (a.IsTemplate)
            return "This is a template. Matching coordinates here would copy one architect's coordinates and " +
                   "geolocation into every future job.";
        return a.State switch
        {
            CoordinateState.SharedOnly =>
                "The link is placed By Shared Coordinates and already lines up. Nothing to change here; the " +
                "architect must link our model By Shared Coordinates too.",
            CoordinateState.Misplaced =>
                $"The link isn't placed Origin to Origin (moved {FormatLength(doc, a.LinkOffset.GetLength())}, " +
                $"rotated {a.LinkRotationDeg:0.##}°) and the coordinates don't match. Re-link it Origin to Origin, " +
                "then try again.",
            CoordinateState.MultiplePlacements =>
                $"The link is placed {a.Placements} times. Delete the extra copies, then try again.",
            _ => null,
        };
    }

    // The architect's Project Base Point mapped into the host, minus ours. Both in host internal feet.
    private static XYZ PbpDelta(Document doc, Document linkDoc, Transform t)
    {
        XYZ theirs = t.OfPoint(BasePoint.GetProjectBasePoint(linkDoc).Position);
        XYZ ours = BasePoint.GetProjectBasePoint(doc).Position;
        return theirs - ours;
    }

    // The architect's level nearest the internal origin, and the shared elevation our level heads will show for it.
    private static string LevelHeadExample(Document doc, Document linkDoc, ProjectLocation linkLocation)
    {
        Level level = new FilteredElementCollector(linkDoc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(l => Math.Abs(l.ProjectElevation))
            .FirstOrDefault();
        if (level == null) return null;

        // ProjectElevation is the link's internal Z; shared elevation depends on Z alone.
        double shared = linkLocation.GetProjectPosition(new XYZ(0, 0, level.ProjectElevation)).Elevation;
        return $"e.g. {level.Name} → {FormatLength(doc, shared)}";
    }

    /// <summary>
    /// The shared position of our internal origin, for the before/after summary. The angle is shown the way the
    /// Project Base Point's "Angle to True North" shows it (spike: <c>ProjectPosition.Angle</c> 160° reads 200° there).
    /// </summary>
    public static string DescribeOrigin(Document doc)
    {
        ProjectPosition p = doc.ActiveProjectLocation.GetProjectPosition(XYZ.Zero);
        double angleToTrueNorth = (-p.Angle * 180.0 / Math.PI) % 360.0;
        if (angleToTrueNorth < 0) angleToTrueNorth += 360.0;
        if (angleToTrueNorth >= 359.995 || Math.Abs(angleToTrueNorth) < 0.005) angleToTrueNorth = 0; // also clears −0
        return $"E/W {FormatLength(doc, p.EastWest)}, N/S {FormatLength(doc, p.NorthSouth)}, " +
               $"Elev {FormatLength(doc, p.Elevation)}, angle to True North {angleToTrueNorth:0.##}°";
    }

    public static string FormatLength(Document doc, double feet) =>
        UnitFormatUtils.Format(doc.GetUnits(), SpecTypeId.Length, feet, false);
}
