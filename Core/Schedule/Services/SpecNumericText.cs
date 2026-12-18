#nullable disable
using System.Globalization;
using System.Text.RegularExpressions;

namespace TurboSuite.Schedule.Services;

/// <summary>
/// Turns a numeric field's model display into an exportable number. The collector's <c>ReadDisplay</c>
/// (→ <c>SpecField.OriginalValue</c>) yields <b>unit-ful</b> display strings (<c>AsValueString</c>, e.g.
/// <c>"32 W"</c>, <c>"32.00 W"</c>, <c>"277 V"</c>); the workbook export stores the bare magnitude as a real
/// number where it cleanly can, with the unit in the header row.
///
/// <para><b>Bare vs. verbatim.</b> <see cref="TryBare"/> succeeds for a clean <i>scalar</i> display —
/// one leading number followed by a simple unit token (letters / <c>%</c> / <c>°</c> / <c>/</c>), so a
/// pure ratio unit (<c>12 W/ft</c>, <c>110 lm/W</c>) counts as a scalar. It deliberately fails for
/// lengths/fractions — <c>3"</c>, <c>0' - 3"</c>, <c>1 1/2"</c> — where the leading number isn't the whole
/// magnitude; those are exported verbatim as text.</para>
/// </summary>
public static class SpecNumericText
{
    // Leading signed number (optional thousands groups, optional decimals) + the trailing remainder.
    private static readonly Regex Leading = new(
        @"^\s*(?<num>-?\d[\d,]*(?:\.\d+)?)\s*(?<rest>.*?)\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // A "simple" unit token: letters, percent, degree, or slash. Empty is allowed (bare integer, no unit).
    // A pure ratio unit (W/ft, lm/W) qualifies — one leading number, then a unit token. What fails is a
    // foot/inch mark, a second digit, a space, or a hyphen (0' - 3", 1 1/2", 3").
    private static readonly Regex SimpleUnit = new(
        @"^[A-Za-z%°/]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// True when <paramref name="display"/> is a clean scalar (leading number + simple unit), yielding the
    /// numeric token verbatim in <paramref name="bare"/>. Blank input is a trivial success (bare = ""). On
    /// failure <paramref name="bare"/> echoes the trimmed input, and the caller should treat the value as
    /// verbatim (length/compound).
    /// </summary>
    public static bool TryBare(string display, out string bare)
    {
        var s = (display ?? "").Trim();
        if (s.Length == 0) { bare = ""; return true; }

        var m = Leading.Match(s);
        if (m.Success && SimpleUnit.IsMatch(m.Groups["rest"].Value))
        {
            bare = m.Groups["num"].Value;
            return true;
        }

        bare = s;
        return false;
    }

    /// <summary>
    /// The display's magnitude as a number, when it is a clean scalar (<c>"32.00 W"</c> → 32,
    /// <c>"1,000 lm"</c> → 1000). False for blank and for lengths/compounds, which export verbatim.
    /// </summary>
    public static bool TryNumber(string display, out double value)
    {
        value = 0;
        if (!TryBare(display, out var bare) || bare.Length == 0) return false;

        // Thousands separators are display-only noise; strip before parsing invariant.
        return double.TryParse(bare.Replace(",", ""), NumberStyles.Float | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out value);
    }
}
