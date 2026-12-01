using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace TurboSuite.Shared.Helpers;

/// <summary>
/// The one owner of how TurboSuite reads the shared <c>Voltage</c> parameter. Voltage is <b>Text</b>, so
/// users type <c>24 V</c>, <c>24V</c>, <c>24VDC</c>, … — every consumer that compares or parses it goes
/// through here, never through the raw string (TurboDriver/TurboRPS match on <see cref="MatchKey"/>,
/// TurboDMX parses with <see cref="TryParseVolts"/>). Display keeps the raw text.
///
/// <para><b>The shape.</b> An entry is a <i>clean voltage</i> only when the whole trimmed string is a number
/// (<c>\d+(\.\d+)?</c>) optionally followed by a whitelisted unit — <c>V</c>, <c>VAC</c>, <c>VDC</c>,
/// <c>Volt</c>, <c>Volts</c> — case-insensitive, any whitespace between. Anything else (<c>12/24 V</c>,
/// <c>120-277 V</c>, <c>UNV</c>, <c>24 W</c>) is not a single voltage. The unit is a whitelist so a mis-typed
/// <c>24 W</c> does not silently key to 24. AC vs DC is deliberately out of scope: <c>24VAC</c> and
/// <c>24VDC</c> both key to 24 (if it is ever brought in, the unit joins the key; the shape is unchanged).</para>
///
/// <para><b>Keys.</b> A clean voltage keys to its number, invariant, trailing zeros trimmed (<c>24</c>,
/// <c>12.5</c>). A non-clean entry falls back to its trimmed text, so it matches only the same text on the
/// other side (<c>12/24 V</c> ↔ <c>12/24 v</c>, never ↔ <c>24 V</c>). Blank and zero are undeclared
/// (<c>""</c>). Compare keys with <see cref="KeyComparer"/>.</para>
/// </summary>
public static class VoltageText
{
    private static readonly Regex Clean = new(
        @"^\s*(?<num>\d+(?:\.\d+)?)\s*(?:V|VAC|VDC|Volt|Volts)?\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>How <see cref="MatchKey"/> results compare: the text fallback is case-insensitive.</summary>
    public static StringComparer KeyComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// True when <paramref name="raw"/> is a clean voltage (see the shape on the class), yielding its number.
    /// A clean <c>0</c> parses (to 0) — callers that need a declared voltage check <c>volts &gt; 0</c>.
    /// Blank or any other shape returns false with <paramref name="volts"/> = 0.
    /// </summary>
    public static bool TryParseVolts(string? raw, out double volts)
    {
        volts = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var m = Clean.Match(raw);
        return m.Success
            && double.TryParse(m.Groups["num"].Value, NumberStyles.AllowDecimalPoint,
                               CultureInfo.InvariantCulture, out volts);
    }

    /// <summary>
    /// The comparison key: the number for a clean voltage (<c>"24"</c>, <c>"12.5"</c>), the trimmed text
    /// for anything else, <c>""</c> for blank or zero (undeclared). Compare with <see cref="KeyComparer"/>.
    /// </summary>
    public static string MatchKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";

        if (TryParseVolts(raw, out double volts))
            return volts > 0 ? volts.ToString("0.############", CultureInfo.InvariantCulture) : "";

        return raw!.Trim();
    }
}
