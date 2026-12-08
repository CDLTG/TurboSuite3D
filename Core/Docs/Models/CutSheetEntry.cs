using System;
using System.Collections.Generic;

namespace TurboSuite.Docs.Models;

/// <summary>
/// One row of a cut-sheet bind: a type (or control part) and the PDFs that make up its cut sheet, in page
/// order. A type's sheet list comes from its <c>Data Sheet URL</c> (or local-PDF override), split by
/// <see cref="TurboSuite.Shared.Helpers.SheetListText"/>; every sheet is stamped with the same header and
/// the type gets one bookmark, with a child per sheet when there is more than one.
/// </summary>
public sealed class CutSheetEntry
{
    public CutSheetEntry(string typeMark, string catalogNumber, IReadOnlyList<CutSheetSource>? sheets)
    {
        TypeMark = typeMark ?? string.Empty;
        CatalogNumber = catalogNumber ?? string.Empty;
        Sheets = sheets ?? Array.Empty<CutSheetSource>();
    }

    public string TypeMark { get; }
    public string CatalogNumber { get; }

    /// <summary>Empty when the type has no source at all — it then binds one blank stamped page.</summary>
    public IReadOnlyList<CutSheetSource> Sheets { get; }
}

/// <summary>One PDF of a cut sheet: where it came from (URL or path, shown on a notice page) and its bytes,
/// null when it could not be fetched or read.</summary>
public sealed class CutSheetSource
{
    public CutSheetSource(string source, byte[]? data)
    {
        Source = source ?? string.Empty;
        Data = data;
    }

    public string Source { get; }
    public byte[]? Data { get; }
}
