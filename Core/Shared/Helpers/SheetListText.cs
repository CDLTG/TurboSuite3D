using System;
using System.Collections.Generic;
using System.Linq;

namespace TurboSuite.Shared.Helpers;

/// <summary>
/// The one owner of the cut-sheet <i>list</i> grammar: a single text value that names one or more PDF
/// sources — web URLs, UNC/local paths, <c>file://</c> URIs — separated by <c>|</c>. Used for the shared
/// <c>Data Sheet URL</c> type parameter (so a type whose cut sheet is several PDFs keeps them all in its one
/// parameter) and for TurboDocs' saved local-PDF overrides (the same grammar, so a locally updated sheet
/// set needs no manual bundle). Every consumer that acts on the value — TurboDocs fetching, TurboSchedule's
/// open glyph and multi-line editor — goes through here, never through the raw string.
///
/// <para><b>Why <c>|</c>.</b> It cannot occur in either kind of entry: it is illegal in a Windows file name
/// and must be percent-encoded in a URL. A comma or semicolon would split legitimate values
/// (<c>\\server\Cut Sheets\Foo, Bar.pdf</c>, URL query strings).</para>
///
/// <para><b>Reading is tolerant:</b> each entry is trimmed, a surrounding pair of Explorer "Copy as path"
/// quotes is stripped, blanks are dropped (<c>a || b</c>, a trailing <c>|</c>), and a repeat of an earlier
/// entry (ordinal) is dropped, first wins. Order is kept — it is the page order of the bound sheets.
/// <b>Writing</b> joins with <see cref="Separator"/> (<c>" | "</c>). A single-entry value round-trips
/// unchanged, so every existing one-URL value reads exactly as before.</para>
/// </summary>
public static class SheetListText
{
    /// <summary>The written separator; reading splits on the bare <c>|</c>, spaces optional.</summary>
    public const string Separator = " | ";

    /// <summary>The value's entries, in order: trimmed, unquoted, blank-free, de-duplicated.</summary>
    public static IReadOnlyList<string> Split(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<string>();

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var part in raw!.Split('|'))
        {
            var entry = Clean(part);
            if (entry.Length > 0 && seen.Add(entry)) result.Add(entry);
        }
        return result;
    }

    /// <summary>Joins entries into the stored form. Entries are cleaned and de-duplicated the same way
    /// <see cref="Split"/> reads them, so <c>Join(Split(x))</c> is the canonical spelling of <c>x</c>.</summary>
    public static string Join(IEnumerable<string?>? entries) =>
        entries == null
            ? string.Empty
            : string.Join(Separator, Split(string.Join("|", entries.Where(e => e != null))));

    /// <summary>Reads a multi-line editor buffer — one entry per line, a <c>|</c> inside a line also
    /// splitting — into the stored form.</summary>
    public static string FromLines(string? text) =>
        string.IsNullOrEmpty(text)
            ? string.Empty
            : Join(Split(text!.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\n', '|')));

    /// <summary>The stored form shown one entry per line, for a multi-line editor.</summary>
    public static string ToLines(string? raw) => string.Join(Environment.NewLine, Split(raw));

    private static string Clean(string part)
    {
        var s = part.Trim();
        if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
            s = s.Substring(1, s.Length - 2).Trim();
        return s;
    }
}
