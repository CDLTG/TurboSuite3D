using Autodesk.Revit.DB;
using Autodesk.Revit.UI.Selection;
using TurboSuite.Shared.Services;

namespace TurboSuite.Bubble.Filters;

/// <summary>
/// Selection filter that accepts lighting fixture tags and electrical fixture instances — except shade
/// motors, which take no switchleg: a shade is circuited one-per-circuit by TurboWire and tagged with its
/// circuit number by TurboTag. The pick is the command's only way in, so refusing it here is the guard.
/// </summary>
internal class BubbleSelectionFilter : ISelectionFilter
{
    private static readonly long LightingFixturesCategoryId = (long)BuiltInCategory.OST_LightingFixtures;

    public bool AllowElement(Element elem)
    {
        if (elem is IndependentTag tag)
        {
            foreach (var id in tag.GetTaggedLocalElementIds())
            {
                var tagged = elem.Document.GetElement(id);
                if (tagged?.Category?.Id.Value == LightingFixturesCategoryId)
                    return true;
            }
            return false;
        }

        if (elem is FamilyInstance fi &&
            fi.Category?.BuiltInCategory == BuiltInCategory.OST_ElectricalFixtures)
            return !ShadeCircuitClassifier.IsShadeMotor(fi);

        return false;
    }

    public bool AllowReference(Reference reference, XYZ position) => false;
}
