using System;

namespace TurboSuite.Docs.Models;

/// <summary>
/// The one owner of how a printed document shows a zone (circuit) number. Revit reports an
/// unpaneled circuit's number as <c>&lt;unnamed&gt;</c> (DMX/DALI zones, TurboWire switched legs);
/// contractor documents print it as the <c>&lt;...&gt;</c> catch-all instead. Every model that
/// carries a printed zone number maps through <see cref="Display"/> in its setter, so the Zone
/// Schedule, the Power Supply Lookup and the Driver Breakdown all agree and sort on the same value.
/// </summary>
public static class ZoneNumberText
{
    public const string Unnamed = "<unnamed>";
    public const string Unpaneled = "<...>";

    /// <summary><c>&lt;unnamed&gt;</c> (any case) becomes <c>&lt;...&gt;</c>; anything else, blank
    /// included, passes through unchanged.</summary>
    public static string Display(string value) =>
        string.Equals(value, Unnamed, StringComparison.OrdinalIgnoreCase) ? Unpaneled : value;
}
