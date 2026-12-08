using System.Collections.Generic;
using TurboSuite.Docs.Models;

namespace TurboSuite.Docs.Services;

/// <summary>
/// The Zone Schedule's emergency sub-row: a zone where some, but not all, fixtures are
/// emergency-powered (the shim reads <c>Visibility_Emergency</c>) prints a marker row directly
/// after it: <c>{zone}.1 | EMERGENCY | EM | {emergency fixture types}</c>, with Qty, Supply and
/// Watts blank. A zone that is all
/// emergency prints as a regular zone (the drawing carries that information elsewhere), and an
/// unpaneled <c>&lt;...&gt;</c> zone (local switching, DMX/DALI) never gets one.
///
/// The sub-row is not a circuit and never takes part in sorting: callers sort real zones, then
/// <see cref="Expand"/> inserts each sub-row after its parent. Sorting on the <c>.1</c> number
/// would separate them (several <c>&lt;...&gt;</c> zones tie; <c>102-1</c> can land between
/// <c>102</c> and <c>102.1</c>).
/// </summary>
public static class LoadsEmergencySubZones
{
    public const string Description = "EMERGENCY";
    public const string NumberSuffix = ".1";
    public const string Dimming = "EM";

    /// <summary>A sub-row applies when at least one, but not every, load fixture is emergency.</summary>
    public static bool Applies(int emergencyFixtures, int loadFixtures) =>
        emergencyFixtures > 0 && emergencyFixtures < loadFixtures;

    /// <summary>The marker row for <paramref name="parent"/>. Carries the parent's room so By Room
    /// files it in the same section; contributes 0 W, so room totals are unchanged.</summary>
    public static LoadsCircuitModel SubRowFor(LoadsCircuitModel parent) => new LoadsCircuitModel
    {
        CircuitNumber = parent.CircuitNumber + NumberSuffix,
        LoadName = Description,
        DimmingProtocol = Dimming,
        FixtureGroups = parent.EmergencyFixtureGroups ?? new List<LoadsFixtureGroup>(),
        RoomName = parent.RoomName,
        IsEmergencySubZone = true,
    };

    /// <summary>Whether <paramref name="zone"/> prints a sub-row: it has emergency fixtures to flag
    /// and is a real zone — an unpaneled <c>&lt;...&gt;</c> zone is dropped.</summary>
    public static bool HasSubRow(LoadsCircuitModel zone) =>
        zone.HasEmergencySubZone && zone.CircuitNumber != ZoneNumberText.Unpaneled;

    /// <summary>The printed row list: each zone in caller order, followed by its sub-row when it has
    /// one. Idempotent: sub-rows already in the input are dropped and rebuilt from their parents.</summary>
    public static List<LoadsCircuitModel> Expand(IEnumerable<LoadsCircuitModel> zones)
    {
        var rows = new List<LoadsCircuitModel>();
        if (zones == null) return rows;

        foreach (var zone in zones)
        {
            if (zone == null || zone.IsEmergencySubZone) continue;
            rows.Add(zone);
            if (HasSubRow(zone))
                rows.Add(SubRowFor(zone));
        }
        return rows;
    }
}
