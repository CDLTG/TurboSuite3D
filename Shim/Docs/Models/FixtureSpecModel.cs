using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using TurboSuite.Shared.Helpers;
using TurboSuite.Shared.ViewModels;

namespace TurboSuite.Docs.Models;

public class FixtureSpecModel : ViewModelBase
{
    private bool _isSelected = true;
    private string _localPdfPath = string.Empty;
    private bool _isDefaultPdf;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>The local-PDF override: one path, or several joined with <c>|</c>
    /// (<see cref="SheetListText"/>) that together make the type's cut sheet, bound in order.</summary>
    public string LocalPdfPath
    {
        get => _localPdfPath;
        set
        {
            if (SetProperty(ref _localPdfPath, value))
            {
                OnPropertyChanged(nameof(HasLocalPdf));
                OnPropertyChanged(nameof(LocalPdfPaths));
                OnPropertyChanged(nameof(DisplaySources));
            }
        }
    }

    public bool HasLocalPdf => !string.IsNullOrEmpty(LocalPdfPath);

    /// <summary>The override's paths, in bind order.</summary>
    public IReadOnlyList<string> LocalPdfPaths => SheetListText.Split(LocalPdfPath);

    /// <summary>The Data Sheet URL's entries, in bind order.</summary>
    public IReadOnlyList<string> DataSheetUrls => SheetListText.Split(DataSheetUrl);

    /// <summary>What the grid lists, one line per sheet: the override when set, else the URLs.</summary>
    public IReadOnlyList<string> DisplaySources => HasLocalPdf ? LocalPdfPaths : DataSheetUrls;

    /// <summary>True when the override is set and every one of its files exists — the override is used
    /// whole or not at all, so a moved file falls back to the URLs rather than binding a partial set.</summary>
    public bool LocalPdfsExist() => PathsExist(LocalPdfPath);

    /// <summary>True when a <c>|</c>-joined path list is non-empty and every path exists.</summary>
    public static bool PathsExist(string? joined)
    {
        var paths = SheetListText.Split(joined);
        return paths.Count > 0 && paths.All(File.Exists);
    }

    /// <summary>
    /// True when LocalPdfPath was loaded from the global default (keyed by CatalogNumber).
    /// </summary>
    public bool IsDefaultPdf
    {
        get => _isDefaultPdf;
        set => SetProperty(ref _isDefaultPdf, value);
    }

    public string TypeMark { get; set; } = string.Empty;
    public string FamilyName { get; set; } = string.Empty;
    /// <summary>The raw <c>Data Sheet URL</c> value — one source, or several joined with <c>|</c>.</summary>
    public string DataSheetUrl { get; set; } = string.Empty;
    public string CatalogNumber { get; set; } = string.Empty;
    public ElementId SymbolId { get; set; } = ElementId.InvalidElementId;
}
