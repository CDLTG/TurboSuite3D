#nullable disable
using System.Collections.Generic;
using System.Linq;
using TurboSuite.Schedule.Services;
using TurboSuite.Shared.ViewModels;

namespace TurboSuite.Schedule.Models;

/// <summary>A catalog #/qty pair rendered inline on one row.</summary>
public class CatalogRow
{
    public SpecField Number { get; set; }
    public SpecField Qty { get; set; }
}

/// <summary>
/// One editable page: a Type Mark group and the <see cref="SpecField"/>s applicable to its
/// <see cref="Kind"/>, pre-sectioned for the form. Built by the shim collector.
/// </summary>
public class FixtureTypeSpec : ViewModelBase
{
    public FixtureTypeSpec(string typeMark, PageKind kind, IReadOnlyList<SpecField> fields,
        IReadOnlyList<SpecTypeRef> types = null, IReadOnlyList<string> spellings = null)
    {
        TypeMark = typeMark;
        Spellings = spellings ?? new List<string>();
        Kind = kind;
        AllFields = fields;
        Types = types ?? new List<SpecTypeRef>();
        TypesSummary = SpecTypeBreakdown.Summary(Types);
        TypesToolTip = SpecTypeBreakdown.List(Types);

        foreach (var f in fields)
            f.DirtyChanged += _ => RaiseDirty();

        IdentityFields = fields
            .Where(f => f.Section == SpecSection.Identity && f.Role == FieldRole.Normal)
            .ToList();

        CatalogRows = fields
            .Where(f => f.Role == FieldRole.CatalogNumber)
            .OrderBy(f => f.Def.Slot)
            .Select(num => new CatalogRow
            {
                Number = num,
                Qty = fields.FirstOrDefault(q => q.Role == FieldRole.CatalogQty && q.Def.Slot == num.Def.Slot)
            })
            .ToList();

        ElectricalFields = fields.Where(f => f.Section == SpecSection.Electrical).ToList();
        MechanicalFields = fields.Where(f => f.Section == SpecSection.Mechanical).ToList();
        PhotometricFields = fields.Where(f => f.Section == SpecSection.Photometric).ToList();
        NoteFields = fields.Where(f => f.Section == SpecSection.Notes).OrderBy(f => f.Def.Slot).ToList();
    }

    public string TypeMark { get; }
    public PageKind Kind { get; }

    /// <summary>The distinct raw Type Mark spellings across this page's types (<see cref="Shared.Helpers.TypeMarkText.Spellings"/>).
    /// They are one type everywhere in TurboSuite (trim + case-insensitive), but more than one spelling is
    /// flagged so the designer fixes it in Revit Type Properties — nothing is written from here.</summary>
    public IReadOnlyList<string> Spellings { get; }

    /// <summary>True when the page's types carry more than one spelling — drives the amber picker dot and the
    /// top-bar note.</summary>
    public bool HasMixedSpellings => Spellings.Count > 1;

    /// <summary>Top-bar note, e.g. "(!) 2 spellings"; empty when the spelling is uniform.</summary>
    public string SpellingsNote => HasMixedSpellings ? $"(!) {Spellings.Count} spellings" : "";

    /// <summary>Hover for the dot/note: only the spellings, quoted one per line (no type names).</summary>
    public string SpellingsToolTip => HasMixedSpellings
        ? string.Join("\n", Spellings.Select(s => $"'{s}'"))
        : null;

    /// <summary>Read-only reference: every Revit type carrying this Type Mark — placed or not — that a Save
    /// writes to. Display-only (header + hover), never written back.</summary>
    public IReadOnlyList<SpecTypeRef> Types { get; }

    /// <summary>Header line: types grouped by family, unplaced ones marked.</summary>
    public string TypesSummary { get; }

    /// <summary>Header hover: one "Family: Type" per line.</summary>
    public string TypesToolTip { get; }
    public IReadOnlyList<SpecField> AllFields { get; }

    public List<SpecField> IdentityFields { get; }
    public List<CatalogRow> CatalogRows { get; }
    public List<SpecField> ElectricalFields { get; }
    public List<SpecField> MechanicalFields { get; }
    public List<SpecField> PhotometricFields { get; }
    public List<SpecField> NoteFields { get; }

    public bool IsFixture => Kind == PageKind.Fixture;
    public bool HasPhotometric => Kind == PageKind.Fixture && PhotometricFields.Count > 0;

    public bool IsDirty => AllFields.Any(f => f.IsDirty);

    public IEnumerable<SpecField> SectionFields(SpecSection section) =>
        AllFields.Where(f => f.Section == section);

    private void RaiseDirty()
    {
        OnPropertyChanged(nameof(IsDirty));
        DirtyChanged?.Invoke(this);
    }

    public event System.Action<FixtureTypeSpec> DirtyChanged;
}
