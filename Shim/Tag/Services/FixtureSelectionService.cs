using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using TurboSuite.Shared.Constants;
using TurboSuite.Shared.Helpers;
using TurboSuite.Shared.Services;

namespace TurboSuite.Tag.Services;

internal static class FixtureSelectionService
{
    public static List<FamilyInstance> GetSelectedLightingFixtures(Document doc, ICollection<ElementId> selectedIds)
    {
        if (selectedIds.Count == 0)
            return new List<FamilyInstance>();

        var lightingCategoryId = new ElementId(BuiltInCategory.OST_LightingFixtures);
        var fixtures = new List<FamilyInstance>(selectedIds.Count);

        foreach (ElementId id in selectedIds)
        {
            if (doc.GetElement(id) is FamilyInstance fi &&
                fi.Category?.Id == lightingCategoryId)
            {
                fixtures.Add(fi);
            }
        }

        return fixtures;
    }

    public static List<FamilyInstance> GetSelectedPowerSupplies(Document doc, ICollection<ElementId> selectedIds)
    {
        if (selectedIds.Count == 0)
            return new List<FamilyInstance>();

        var lightingDeviceCategoryId = new ElementId(BuiltInCategory.OST_LightingDevices);
        var powerSupplies = new List<FamilyInstance>();

        foreach (ElementId id in selectedIds)
        {
            if (doc.GetElement(id) is FamilyInstance fi &&
                fi.Category?.Id == lightingDeviceCategoryId &&
                fi.Symbol?.LookupParameter(ParameterNames.SubDriverPower) != null)
            {
                powerSupplies.Add(fi);
            }
        }

        return powerSupplies;
    }

    public static List<FamilyInstance> GetSelectedKeypads(Document doc, ICollection<ElementId> selectedIds)
    {
        if (selectedIds.Count == 0)
            return new List<FamilyInstance>();

        var lightingDeviceCategoryId = new ElementId(BuiltInCategory.OST_LightingDevices);
        var keypads = new List<FamilyInstance>();

        foreach (ElementId id in selectedIds)
        {
            if (doc.GetElement(id) is FamilyInstance fi &&
                fi.Category?.Id == lightingDeviceCategoryId &&
                ParameterHelper.GetRole(fi) == Roles.Keypad)
            {
                keypads.Add(fi);
            }
        }

        return keypads;
    }

    /// <summary>Shade motors: Electrical Fixtures carrying the <c>ShadeMotor</c> role — the same identity
    /// TurboWire and TurboZones use (<see cref="ShadeCircuitClassifier.IsShadeMotor"/>).</summary>
    public static List<FamilyInstance> GetSelectedShades(Document doc, ICollection<ElementId> selectedIds)
    {
        if (selectedIds.Count == 0)
            return new List<FamilyInstance>();

        var electricalFixtureCategoryId = new ElementId(BuiltInCategory.OST_ElectricalFixtures);
        var shades = new List<FamilyInstance>();

        foreach (ElementId id in selectedIds)
        {
            if (doc.GetElement(id) is FamilyInstance fi &&
                fi.Category?.Id == electricalFixtureCategoryId &&
                ShadeCircuitClassifier.IsShadeMotor(fi))
            {
                shades.Add(fi);
            }
        }

        return shades;
    }
}
