#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using TurboSuite.Shared.Helpers;
using TurboSuite.Shared.ViewModels;

namespace TurboSuite.Schedule.Models;

/// <summary>
/// One editable spec field on a page, reconciled across every symbol sharing the page's Type Mark.
/// Four mutually-exclusive display states, checked in this priority order:
/// <list type="bullet">
/// <item><b>n/a</b> (<see cref="IsNa"/>) — param absent on a symbol in the group (or storage-type
/// disagreement); a family-authoring error. Non-editable, never dirty, never written.</item>
/// <item><b>read-only</b> (<see cref="IsReadOnly"/>) — formula/API read-only on some symbol; greyed
/// 🔒, has a real value, just can't be written.</item>
/// <item><b>varies</b> (<see cref="IsVaries"/>) — symbols disagree; blank placeholder. Untouched it
/// never counts dirty (so Save never flattens legitimate per-symbol differences).</item>
/// <item><b>normal</b> — editable, agreed value.</item>
/// </list>
/// </summary>
public class SpecField : ViewModelBase
{
    /// <summary>Schedule-note column ceiling: at/after this length the live count turns red.</summary>
    public const int NoteCharLimit = 80;

    private string _value = "";
    private bool _userEdited;
    private bool _isVaries;
    private bool _originalVaries;
    private string _listText;

    public SpecField(FieldDef def)
    {
        Def = def;
    }

    public FieldDef Def { get; }
    public string Label => Def.Label;
    public FieldRole Role => Def.Role;
    public SpecSection Section => Def.Section;

    /// <summary>Live Revit storage kind, branded by the shim collector.</summary>
    public SpecValueKind ValueKind { get; set; } = SpecValueKind.Text;

    public bool IsReadOnly { get; set; }
    public bool IsNa { get; set; }

    /// <summary>The reconciled value when symbols agree (empty for a varies/n/a field).</summary>
    public string OriginalValue { get; set; } = "";

    public bool IsVaries
    {
        get => _isVaries;
        set
        {
            // Remember the load-time varies state (before any user edit) so Discard can restore it.
            // The only setter callers are the collector at load and the Value setter on first edit; the
            // latter sets _userEdited first, so an edit (or a Discard restore) never re-captures wrongly.
            if (!_userEdited) _originalVaries = value;
            if (SetProperty(ref _isVaries, value))
            {
                OnPropertyChanged(nameof(ShowPlaceholder));
                OnPropertyChanged(nameof(StateToolTip));
            }
        }
    }

    /// <summary>Per-type values behind a ⟨varies⟩ field (set by the collector at load).</summary>
    public string VariesDetail { get; set; }

    /// <summary>Which types lack the parameter (or disagree on its storage type) behind an n/a field.</summary>
    public string NaDetail { get; set; }

    /// <summary>Hover text for the field box — only on an n/a or still-unresolved ⟨varies⟩ field; null
    /// otherwise, so a normal field shows no tooltip. Typing over ⟨varies⟩ clears it; Discard restores it.</summary>
    public string StateToolTip => IsNa ? NaDetail : IsVaries ? VariesDetail : ChoiceNote;

    public string Value
    {
        get => _value;
        set
        {
            var v = value ?? "";
            if (_value == v) return;
            _value = v;
            _userEdited = true;
            if (_isVaries) IsVaries = false; // typing over ⟨varies⟩ resolves it
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDirty));
            OnPropertyChanged(nameof(ShowPlaceholder));
            OnPropertyChanged(nameof(ShowUrlButton));
            OnPropertyChanged(nameof(BoolValueNullable));
            OnPropertyChanged(nameof(CharCount));
            OnPropertyChanged(nameof(IsOverCharLimit));
            RaiseChoiceChanged();
            DirtyChanged?.Invoke(this);
        }
    }

    // ── Choice drop-down (fields with a closed vocabulary, e.g. Dimming Protocol) ──────────────────

    /// <summary>True for a non-boolean field with a closed vocabulary — renders the pick-only drop-down.</summary>
    public bool HasChoices => Def.Choices != null && !IsBoolean;

    private string CanonicalOf(string raw) =>
        string.IsNullOrWhiteSpace(raw) ? null : Def.Canonicalize?.Invoke(raw);

    /// <summary>True when the current value is non-blank but not on the list — flagged amber until replaced.</summary>
    public bool IsOffList => HasChoices && !string.IsNullOrWhiteSpace(_value) && CanonicalOf(_value) == null;

    /// <summary>The drop-down's entries: the vocabulary, plus the <i>read</i> value when it is off-list, so a
    /// stored off-list value shows as a flagged extra entry (and Discard can restore it).</summary>
    public IReadOnlyList<ChoiceItem> ChoiceItems
    {
        get
        {
            if (!HasChoices) return Array.Empty<ChoiceItem>();
            var items = Def.Choices.Select(c => new ChoiceItem(c, false)).ToList();
            if (!string.IsNullOrWhiteSpace(OriginalValue) && CanonicalOf(OriginalValue) == null)
                items.Add(new ChoiceItem(OriginalValue, true));
            return items;
        }
    }

    /// <summary>The drop-down's selected entry. Get: the standard spelling of a recognized value
    /// (a stored "dmx" shows as DMX), the raw value when off-list, null when blank. Set: a pick writes
    /// <see cref="Value"/> — but a no-op when it canonicalizes to the current value, so the ComboBox
    /// selecting "DMX" for a stored "dmx" on load never rewrites it or marks it dirty. Null is ignored: a
    /// pick-only box never legitimately clears, and WPF pushes null when the items source changes.</summary>
    public string DisplayChoice
    {
        get => string.IsNullOrWhiteSpace(_value) ? null : CanonicalOf(_value) ?? _value;
        set
        {
            if (value == null || !IsEditable) return;
            var current = CanonicalOf(_value);
            if (current != null && current == CanonicalOf(value)) return;
            if (value == _value) return;
            Value = value;
        }
    }

    /// <summary>Hover note for a choice field: off-list → what to do; a recognized variant → how it's
    /// actually stored. Null otherwise.</summary>
    private string ChoiceNote
    {
        get
        {
            if (!HasChoices || string.IsNullOrWhiteSpace(_value)) return null;
            var canonical = CanonicalOf(_value);
            if (canonical == null)
                return $"'{_value.Trim()}' is not a recognized {Label} — pick one from the list.";
            return canonical != _value ? $"Stored as '{_value}'" : null;
        }
    }

    private void RaiseChoiceChanged()
    {
        if (Def.Choices == null) return;
        OnPropertyChanged(nameof(ChoiceItems));
        OnPropertyChanged(nameof(DisplayChoice));
        OnPropertyChanged(nameof(IsOffList));
        OnPropertyChanged(nameof(StateToolTip));
    }

    /// <summary>True only when the user edited a writable field to a value differing from the read.</summary>
    public bool IsDirty => _userEdited && IsEditable && _value != OriginalValue;

    public bool IsEditable => !IsReadOnly && !IsNa;
    public bool IsLocked => IsReadOnly || IsNa;

    /// <summary>The grey overlay text for an empty non-normal field.</summary>
    public string Placeholder => IsNa ? "n/a" : IsVaries ? "⟨varies⟩" : "";
    public bool ShowPlaceholder => (IsNa || IsVaries) && string.IsNullOrEmpty(_value);

    /// <summary>Click-to-open glyph shows only on a URL field that currently has a value.</summary>
    public bool ShowUrlButton => Def.IsUrl && !string.IsNullOrWhiteSpace(_value);

    /// <summary>Live length of the current value — surfaced beside schedule-note rows as a column-fit budget.</summary>
    public int CharCount => _value.Length;

    /// <summary>True once the value reaches the <see cref="NoteCharLimit"/> ceiling; turns the count red.</summary>
    public bool IsOverCharLimit => CharCount >= NoteCharLimit;

    /// <summary>True for a Yes/No param — the form renders a checkbox instead of a text box.</summary>
    public bool IsBoolean => ValueKind == SpecValueKind.Boolean;

    /// <summary>The free-text editor: every field that is not a checkbox, choice drop-down, autocomplete box,
    /// or URL-list editor.</summary>
    public bool ShowTextEditor => !IsBoolean && !HasChoices && !HasSuggestions && !ShowListEditor;

    // ── URL-list editor (Data Sheet URL: several sources joined with |) ─────────────────────────────

    /// <summary>True for a <see cref="FieldDef.IsUrlList"/> text field — renders the multi-line editor.</summary>
    public bool ShowListEditor => Def.IsUrlList && !IsBoolean && !HasChoices && !HasSuggestions;

    /// <summary>The list editor's text: one entry per line. Setting it writes <see cref="Value"/> in the
    /// stored <c>a | b</c> form (<see cref="SheetListText.FromLines"/>), but the typed text is kept as a
    /// buffer and is not re-derived from <see cref="Value"/> — otherwise pressing Enter (a blank line,
    /// which the stored form drops) would snap the caret back. The buffer resets only when the value is
    /// replaced from outside the editor: load, paste, Discard.</summary>
    public string ListText
    {
        get => _listText ??= SheetListText.ToLines(_value);
        set
        {
            _listText = value ?? "";
            Value = SheetListText.FromLines(_listText);
        }
    }

    /// <summary>Drops the editor buffer so <see cref="ListText"/> re-derives from the current value.</summary>
    private void ResetListText()
    {
        if (!Def.IsUrlList) return;
        _listText = null;
        OnPropertyChanged(nameof(ListText));
    }

    // ── Autocomplete (open-set fields with model suggestions, e.g. Manufacturer) ───────────────────

    private IReadOnlyList<string> _suggestions;

    /// <summary>True for a text field flagged <see cref="FieldDef.SuggestFromModel"/> — renders the editable
    /// autocomplete box (free entry still allowed).</summary>
    public bool HasSuggestions => Def.SuggestFromModel && !IsBoolean && !HasChoices;

    /// <summary>The autocomplete list: the project-wide pool, with this field's own read value standing in
    /// for any case-variant of it. Keeping the field's exact spelling in the list means the editable
    /// ComboBox's load-time text match always lands on that same string, so it can never re-case a value
    /// and mark the field dirty. Sorted case-insensitively.</summary>
    public IReadOnlyList<string> Suggestions => _suggestions ?? Array.Empty<string>();

    /// <summary>Set by the collector after the field's value is read: the distinct project values.</summary>
    public void SetSuggestionPool(IEnumerable<string> pool)
    {
        var own = OriginalValue ?? "";
        var list = (pool ?? Enumerable.Empty<string>())
            .Where(s => !string.IsNullOrWhiteSpace(s)
                        && !string.Equals(s, own, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (!string.IsNullOrWhiteSpace(own)) list.Add(own);
        _suggestions = list.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
        OnPropertyChanged(nameof(Suggestions));
    }

    /// <summary>Tri-state checkbox state for a boolean field. Null renders the native indeterminate dash
    /// for an unresolved ⟨varies⟩ field (symbols disagree); the first click resolves it to a definite
    /// true/false, persisted through <see cref="Value"/> as "1"/"0" and applied to every symbol on Save.
    /// The checkbox is two-state (IsThreeState stays false), so it can <i>display</i> null but never set
    /// it back — the user can't re-enter the indeterminate state once resolved.</summary>
    public bool? BoolValueNullable
    {
        get => (IsVaries && !_userEdited) ? (bool?)null : _value == "1";
        set => Value = value == true ? "1" : "0";
    }

    /// <summary>Raised whenever dirtiness may have changed; arg is this field.</summary>
    public event Action<SpecField> DirtyChanged;

    /// <summary>Initial load: set the agreed value without marking the field edited/dirty.</summary>
    public void SetInitialValue(string value)
    {
        _value = value ?? "";
        OriginalValue = _value;
        _userEdited = false;
        OnPropertyChanged(nameof(Value));
        ResetListText();
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(ShowPlaceholder));
        OnPropertyChanged(nameof(ShowUrlButton));
        OnPropertyChanged(nameof(BoolValueNullable));
        OnPropertyChanged(nameof(CharCount));
        OnPropertyChanged(nameof(IsOverCharLimit));
        RaiseChoiceChanged();
    }

    /// <summary>Paste a clipboard value as a user edit (marks dirty); no-op on locked fields.</summary>
    public void ApplyPaste(string value)
    {
        if (!IsEditable) return;
        Value = value;
        ResetListText();
    }

    /// <summary>Discard: revert to the read value, clear the edited flag, and restore the load-time
    /// ⟨varies⟩/indeterminate state so a discarded varies field shows its placeholder/dash again
    /// (not a blank/unchecked box).</summary>
    public void ResetToOriginal()
    {
        if (_value == OriginalValue && !_userEdited) return;
        _value = OriginalValue;
        _userEdited = false;
        IsVaries = _originalVaries; // restore the ⟨varies⟩ placeholder / checkbox dash
        OnPropertyChanged(nameof(Value));
        ResetListText();
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(ShowPlaceholder));
        OnPropertyChanged(nameof(ShowUrlButton));
        OnPropertyChanged(nameof(BoolValueNullable));
        OnPropertyChanged(nameof(CharCount));
        OnPropertyChanged(nameof(IsOverCharLimit));
        RaiseChoiceChanged();
        DirtyChanged?.Invoke(this);
    }

    /// <summary>After a successful write: the current value becomes the new baseline.</summary>
    public void MarkSaved()
    {
        OriginalValue = _value;
        _userEdited = false;
        _originalVaries = false; // saved → the value is now uniform across symbols; no longer ⟨varies⟩
        OnPropertyChanged(nameof(IsDirty));
        RaiseChoiceChanged();   // a saved standard pick drops the old off-list entry
        DirtyChanged?.Invoke(this);
    }
}

/// <summary>One drop-down entry of a choice field. <see cref="IsOffList"/> marks the extra entry carrying a
/// stored value that isn't on the list, so the form can flag it amber. Selection binds by <see cref="Text"/>.</summary>
public sealed class ChoiceItem
{
    public ChoiceItem(string text, bool isOffList)
    {
        Text = text;
        IsOffList = isOffList;
    }

    public string Text { get; }
    public bool IsOffList { get; }
}
