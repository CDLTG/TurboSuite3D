using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace TurboSuite.Shared.Helpers;

/// <summary>
/// The one owner of how TurboSuite compares the <c>Manufacturer</c> parameter (an open set — no vocabulary).
/// Every consumer that <i>matches</i> manufacturers goes through <see cref="MatchKey"/>: TurboDriver's
/// same-manufacturer preference, Driver Match's Manufacturer check, and Counts' Rep Lists directory lookup.
/// Display keeps the raw text.
///
/// <para>Deliberately <b>not</b> used where a spelling difference is the point: TurboDocs' fixture-schedule
/// variant collapse (<c>SpecFieldsMatch</c>) and the Counts "Mfr changed" log both compare raw.</para>
///
/// <para>Moved verbatim from Counts (<c>NormalizeMfr</c>) — Rep Lists output must stay byte-identical, which
/// <c>ManufacturerTextTests</c> pins.</para>
/// </summary>
public static class ManufacturerText
{
    private static readonly string[] SuffixNoise =
    {
        "lighting", "lights", "light", "ltg",
        "inc", "llc", "corp", "corporation", "co", "company",
        "industries", "ltd", "group", "usa",
    };

    /// <summary>
    /// Special-case mfr collapses applied before generic suffix-stripping, both here (matching) and in
    /// Counts' display trim (cosmetic). "Architectural" is kept as a generic word, but the specific phrase
    /// "Extant Architectural" collapses to "Extant" so the brand isn't split across two keys.
    /// </summary>
    internal static string ApplySpecialCases(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw ?? string.Empty;
        return Regex.Replace(
            raw,
            @"\bExtant\s+Architectural\b",
            "Extant",
            RegexOptions.IgnoreCase);
    }

    /// <summary>
    /// Normalizes a Mfr name for equality matching: lowercases, strips punctuation, collapses
    /// whitespace, and removes trailing generic-suffix tokens (Lighting, Inc, LLC, etc.) so that
    /// "Pure Edge Lighting" and "Pure Edge" collapse to the same key. Never strips below one token;
    /// blank → "". Keys compare ordinal (they are already lowercased).
    /// </summary>
    public static string MatchKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

        raw = ApplySpecialCases(raw!);

        var sb = new System.Text.StringBuilder(raw.Length);
        foreach (char ch in raw)
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            else if (char.IsWhiteSpace(ch) || ch == '-' || ch == '.' || ch == ',' || ch == '&' || ch == '\'')
                sb.Append(' ');
            // other punctuation dropped
        }

        var tokens = sb.ToString()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .ToList();

        // Strip trailing generic-suffix tokens, but never down to zero tokens.
        while (tokens.Count > 1 && SuffixNoise.Contains(tokens[^1]))
            tokens.RemoveAt(tokens.Count - 1);

        return string.Join(" ", tokens);
    }
}
