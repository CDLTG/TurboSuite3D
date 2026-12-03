using System;
using System.Collections.Generic;
using System.Linq;
using TurboSuite.Shared.Constants;

namespace TurboSuite.Docs.Models;

/// <summary>
/// The fields of TurboDocs' "Docs Information" drawer: what the documents print. They are stored as
/// shared parameters on Revit's Project Information element, but they are not facts about the building.
/// <b>Project</b> (Location) is the job's own; <b>Company</b> (contact info and branding) is the firm's,
/// with defaults from the template and per-job changes made only intentionally; <b>Counts</b> is the
/// Counts workbook's raster branding (PNG/JPEG, since Excel can't embed the Company PDFs), also from the
/// template. Declared in drawer order.
/// </summary>
public enum DocsInfoField
{
    Location,
    Address,
    Phone,
    Email,
    Website,
    Logo,
    VerticalBanner,
    FooterBanner,
    CountsHeader,
    CountsFooter,
    CountsBanner,
}

/// <summary>One field as read from the model. <see cref="IsPresent"/> = the parameter exists on Project
/// Information and can be written.</summary>
public readonly struct DocsInfoValue
{
    public DocsInfoValue(string? value, bool isPresent)
    {
        Value = value ?? string.Empty;
        IsPresent = isPresent;
    }

    public string Value { get; }
    public bool IsPresent { get; }
}

/// <summary>A field whose value changed, carrying the trimmed value to write.</summary>
public readonly struct DocsInfoChange
{
    public DocsInfoChange(DocsInfoField field, string value)
    {
        Field = field;
        Value = value;
    }

    public DocsInfoField Field { get; }
    public string Value { get; }
}

public enum DocsInfoSaveStatus
{
    Saved,
    NothingToSave,
    Blocked,
    RolledBack,
}

/// <summary>Result of writing the changed fields to the model. <see cref="Message"/> explains a
/// <see cref="DocsInfoSaveStatus.Blocked"/> or <see cref="DocsInfoSaveStatus.RolledBack"/>.</summary>
public sealed class DocsInfoSaveOutcome
{
    private DocsInfoSaveOutcome(DocsInfoSaveStatus status, string message)
    {
        Status = status;
        Message = message;
    }

    public DocsInfoSaveStatus Status { get; }
    public string Message { get; }
    public bool IsFailure => Status is DocsInfoSaveStatus.Blocked or DocsInfoSaveStatus.RolledBack;

    public static readonly DocsInfoSaveOutcome Saved = new(DocsInfoSaveStatus.Saved, string.Empty);
    public static readonly DocsInfoSaveOutcome NothingToSave = new(DocsInfoSaveStatus.NothingToSave, string.Empty);
    public static DocsInfoSaveOutcome Blocked(string message) => new(DocsInfoSaveStatus.Blocked, message ?? string.Empty);
    public static DocsInfoSaveOutcome RolledBack(string message) => new(DocsInfoSaveStatus.RolledBack, message ?? string.Empty);
}

/// <summary>
/// A snapshot of the Docs Information fields, plus the pure rules around them: how they group,
/// which parameter backs each, what counts as a change, and how an image value becomes a file path.
/// </summary>
public sealed class DocsInfoFields
{
    public static readonly IReadOnlyList<DocsInfoField> Project = new[]
    {
        DocsInfoField.Location,
    };

    public static readonly IReadOnlyList<DocsInfoField> Company = new[]
    {
        DocsInfoField.Address, DocsInfoField.Phone, DocsInfoField.Email, DocsInfoField.Website,
        DocsInfoField.Logo, DocsInfoField.VerticalBanner, DocsInfoField.FooterBanner,
    };

    public static readonly IReadOnlyList<DocsInfoField> Counts = new[]
    {
        DocsInfoField.CountsHeader, DocsInfoField.CountsFooter, DocsInfoField.CountsBanner,
    };

    public static IEnumerable<DocsInfoField> All
    {
        get
        {
            foreach (var f in Project) yield return f;
            foreach (var f in Company) yield return f;
            foreach (var f in Counts) yield return f;
        }
    }

    public static string ParameterName(DocsInfoField field) => field switch
    {
        DocsInfoField.Location => ParameterNames.ProjectLocation,
        DocsInfoField.Address => ParameterNames.CompanyAddress,
        DocsInfoField.Phone => ParameterNames.CompanyPhone,
        DocsInfoField.Email => ParameterNames.CompanyEmail,
        DocsInfoField.Website => ParameterNames.CompanyWebsite,
        DocsInfoField.Logo => ParameterNames.CompanyLogo,
        DocsInfoField.VerticalBanner => ParameterNames.CompanyVerticalBanner,
        DocsInfoField.FooterBanner => ParameterNames.CompanyFooterBanner,
        DocsInfoField.CountsHeader => ParameterNames.CountsHeader,
        DocsInfoField.CountsFooter => ParameterNames.CountsFooter,
        DocsInfoField.CountsBanner => ParameterNames.CountsBanner,
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };

    private readonly Dictionary<DocsInfoField, DocsInfoValue> _values = new();

    /// <summary>The field's value; a field never set reads as absent and empty.</summary>
    public DocsInfoValue this[DocsInfoField field]
    {
        get => _values.TryGetValue(field, out var v) ? v : default;
        set => _values[field] = value;
    }

    public DocsInfoFields Clone()
    {
        var copy = new DocsInfoFields();
        foreach (var kv in _values) copy._values[kv.Key] = kv.Value;
        return copy;
    }

    /// <summary>
    /// A copy in display form: image paths through <see cref="ToImagePath"/>, everything else trimmed.
    /// TurboDocs takes this as its loaded snapshot, so opening and closing the drawer never rewrites a
    /// value the template stored in another spelling (quoted, <c>file://</c>); only a real edit is written.
    /// </summary>
    public DocsInfoFields Normalized()
    {
        var copy = new DocsInfoFields();
        foreach (var kv in _values)
        {
            string value = IsImagePath(kv.Key) ? ToImagePath(kv.Value.Value) : kv.Value.Value.Trim();
            copy._values[kv.Key] = new DocsInfoValue(value, kv.Value.IsPresent);
        }
        return copy;
    }

    /// <summary>
    /// The fields whose value differs between <paramref name="loaded"/> and <paramref name="current"/>
    /// (trimmed, ordinal) and whose parameter is present, in field order.
    /// </summary>
    public static IReadOnlyList<DocsInfoChange> Changed(DocsInfoFields loaded, DocsInfoFields current)
    {
        var changes = new List<DocsInfoChange>();
        foreach (var field in All)
        {
            var now = current[field];
            if (!now.IsPresent) continue;

            string before = loaded[field].Value.Trim();
            string after = now.Value.Trim();
            if (!string.Equals(before, after, StringComparison.Ordinal))
                changes.Add(new DocsInfoChange(field, after));
        }
        return changes;
    }

    /// <summary>True for the fields that hold an image path: the Company Logo and banners, and the three
    /// Counts images.</summary>
    public static bool IsImagePath(DocsInfoField field) =>
        field is DocsInfoField.Logo or DocsInfoField.VerticalBanner or DocsInfoField.FooterBanner
            || IsRasterImagePath(field);

    /// <summary>True for the Counts images, which must be PNG or JPEG: the workbook embeds them in Excel,
    /// which can't take a PDF. (The Company images may be PDFs; the PDF documents draw them as vectors.)</summary>
    public static bool IsRasterImagePath(DocsInfoField field) => Counts.Contains(field);

    /// <summary>True when <paramref name="path"/> names a PNG or JPEG file, by extension. Compared as text
    /// (not <c>Path.GetExtension</c>, which throws on .NET Framework for a typed path with invalid characters).</summary>
    public static bool IsPngOrJpeg(string? path)
    {
        string value = ToImagePath(path);
        int dot = value.LastIndexOf('.');
        if (dot < 0 || value.IndexOfAny(new[] { '\\', '/' }, dot) >= 0) return false;
        string ext = value.Substring(dot);
        return ext.Equals(".png", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// An image field's value as a file path. The URL-typed parameters may hold a path pasted with Explorer's
    /// "Copy as path" quotes or written as a <c>file://</c> URI; both are reduced to a plain path so the
    /// PDF services' <c>File.Exists</c> sees the file. Anything else passes through trimmed.
    /// </summary>
    public static string ToImagePath(string? raw)
    {
        string value = (raw ?? string.Empty).Trim().Trim('"').Trim();
        if (value.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            && Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.IsFile)
            return uri.LocalPath;
        return value;
    }
}
