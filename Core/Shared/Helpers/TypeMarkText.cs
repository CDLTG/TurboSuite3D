using System;
using System.Collections.Generic;
using System.Linq;

namespace TurboSuite.Shared.Helpers;

/// <summary>
/// The one owner of how TurboSuite treats Type Mark as an <i>identity</i>: marks that differ only by case or
/// surrounding whitespace (<c>A1</c> / <c>a1</c> / <c>A1 </c>) are one type everywhere — TurboSchedule pages
/// and its Excel export, every TurboDocs row/grouping, TurboRPS grouping, DMX bundling. Every site that groups,
/// keys, or looks up by Type Mark uses <see cref="Comparer"/> or <see cref="Key"/>, never the raw string.
///
/// <para>Printed and tagged text stays as typed. Where rows merge, the row shows the group's
/// <see cref="DisplaySpelling"/>. <i>Ordering</i> sites keep <see cref="NaturalStringComparer"/> — this class is
/// about identity, not sort order. Nothing here writes to the model: mixed spellings are flagged in
/// TurboSchedule and fixed in Revit Type Properties.</para>
/// </summary>
public static class TypeMarkText
{
    /// <summary>Trims, then compares <c>OrdinalIgnoreCase</c>. A <see cref="StringComparer"/>, so it drops into
    /// dictionaries, <c>GroupBy</c>, <c>Distinct</c>, and <c>SortedDictionary</c> alike.</summary>
    public static StringComparer Comparer { get; } = new TrimmedIgnoreCaseComparer();

    /// <summary>The identity key: trimmed, upper-invariant. Equal keys ⇔ <see cref="Comparer"/>-equal marks.
    /// Grouping-only — use it inside composite keys (anonymous types, tuples, settings keys).</summary>
    public static string Key(string? raw) => (raw ?? "").Trim().ToUpperInvariant();

    /// <summary>
    /// The spelling a merged row shows: the most common trimmed spelling in the group; on a tie, the first in
    /// natural order (<see cref="NaturalStringComparer"/>, then ordinal so the result is deterministic).
    /// Blank spellings are ignored; an all-blank group returns "".
    /// </summary>
    public static string DisplaySpelling(IEnumerable<string?> spellings)
    {
        return (spellings ?? Enumerable.Empty<string?>())
            .Select(s => (s ?? "").Trim())
            .Where(s => s.Length > 0)
            .GroupBy(s => s, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, NaturalStringComparer.OrdinalIgnoreCase)
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key)
            .FirstOrDefault() ?? "";
    }

    /// <summary>The distinct raw spellings (exact, untrimmed — so <c>'A1 '</c> shows its space), ordinal order.
    /// More than one ⇒ the type carries mixed spellings.</summary>
    public static IReadOnlyList<string> Spellings(IEnumerable<string?> raw) =>
        (raw ?? Enumerable.Empty<string?>())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();

    private sealed class TrimmedIgnoreCaseComparer : StringComparer
    {
        public override int Compare(string? x, string? y) =>
            string.Compare(x?.Trim(), y?.Trim(), StringComparison.OrdinalIgnoreCase);

        public override bool Equals(string? x, string? y) =>
            string.Equals(x?.Trim(), y?.Trim(), StringComparison.OrdinalIgnoreCase);

        public override int GetHashCode(string obj) =>
            StringComparer.OrdinalIgnoreCase.GetHashCode((obj ?? "").Trim());
    }
}
