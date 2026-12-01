using System.Collections.Generic;
using System.Linq;
using TurboSuite.Schedule.Models;
using Xunit;

namespace TurboSuite.Tests.Schedule
{
    /// <summary>
    /// The TurboSchedule choice drop-down's model (<see cref="SpecField"/> over a <see cref="FieldDef"/> with
    /// <c>Choices</c> — Dimming Protocol). Pins the two promises the window relies on: a recognized variant
    /// shows as its standard entry without being rewritten or marked dirty (even when the ComboBox writes the
    /// selection back on load), and an off-list stored value appears as a flagged extra entry until replaced.
    /// </summary>
    public class SpecFieldChoiceTests
    {
        private static SpecField Dimming(string stored)
        {
            var def = FieldDef.Roster.First(d => d.Label == "Dimming Protocol" && d.AppliesTo(PageKind.Fixture));
            var f = new SpecField(def) { ValueKind = SpecValueKind.Text };
            f.SetInitialValue(stored);
            return f;
        }

        [Fact]
        public void DimmingProtocol_IsAChoiceField_NotFreeText()
        {
            var f = Dimming("ELV");
            Assert.True(f.HasChoices);
            Assert.False(f.ShowTextEditor);
            Assert.Equal(new[] { "0-10V", "CCX", "DALI", "DMX", "ELV", "MLV", "RELAY", "WIFI" },
                         f.ChoiceItems.Select(i => i.Text));
        }

        [Fact]
        public void RecognizedVariant_ShowsStandardEntry_NotDirty_EvenOnWriteBack()
        {
            var f = Dimming("dmx");

            Assert.Equal("DMX", f.DisplayChoice);
            Assert.False(f.IsOffList);
            Assert.Equal("Stored as 'dmx'", f.StateToolTip);

            f.DisplayChoice = "DMX";   // the ComboBox pushing its selection back on load
            f.DisplayChoice = null;    // ...or clearing it when the items source is rebuilt
            Assert.Equal("dmx", f.Value);
            Assert.False(f.IsDirty);
        }

        [Fact]
        public void OffListValue_IsAFlaggedExtraEntry_UntilReplaced()
        {
            var f = Dimming("010V");

            Assert.True(f.IsOffList);
            Assert.Equal("010V", f.DisplayChoice);
            var extra = f.ChoiceItems.Last();
            Assert.Equal("010V", extra.Text);
            Assert.True(extra.IsOffList);
            Assert.Contains("not a recognized Dimming Protocol", f.StateToolTip);

            f.DisplayChoice = "0-10V";
            Assert.Equal("0-10V", f.Value);
            Assert.True(f.IsDirty);
            Assert.False(f.IsOffList);
            Assert.Contains(f.ChoiceItems, i => i.IsOffList);   // still offered until saved, so Discard can restore

            f.MarkSaved();
            Assert.DoesNotContain(f.ChoiceItems, i => i.IsOffList);
        }

        [Fact]
        public void Discard_RestoresOffListValue()
        {
            var f = Dimming("010V");
            f.DisplayChoice = "ELV";
            f.ResetToOriginal();
            Assert.Equal("010V", f.DisplayChoice);
            Assert.True(f.IsOffList);
            Assert.False(f.IsDirty);
        }

        [Fact]
        public void PickingADifferentProtocol_Writes()
        {
            var f = Dimming("dmx");
            f.DisplayChoice = "DALI";
            Assert.Equal("DALI", f.Value);
            Assert.True(f.IsDirty);
        }

        [Fact]
        public void BlankValue_SelectsNothing()
        {
            var f = Dimming("");
            Assert.Null(f.DisplayChoice);
            Assert.False(f.IsOffList);
            Assert.Null(f.StateToolTip);
        }

        [Fact]
        public void NonChoiceField_HasNoChoices()
        {
            var def = FieldDef.Roster.First(d => d.Label == "Model");
            var f = new SpecField(def);
            Assert.False(f.HasChoices);
            Assert.True(f.ShowTextEditor);
            Assert.Empty(f.ChoiceItems);
        }

        // ── Autocomplete (Manufacturer) ───────────────────────────────────────────────────────────────

        private static SpecField Manufacturer(string stored)
        {
            var def = FieldDef.Roster.First(d => d.Label == "Manufacturer" && d.AppliesTo(PageKind.Fixture));
            var f = new SpecField(def) { ValueKind = SpecValueKind.Text };
            f.SetInitialValue(stored);
            return f;
        }

        [Fact]
        public void Manufacturer_IsAnAutocompleteField()
        {
            var f = Manufacturer("Acme");
            Assert.True(f.HasSuggestions);
            Assert.False(f.HasChoices);
            Assert.False(f.ShowTextEditor);
        }

        [Fact]
        public void Suggestions_KeepTheFieldsOwnSpelling_OverACaseVariant()
        {
            var f = Manufacturer("acme");
            f.SetSuggestionPool(new[] { "Pure Edge", "ACME", "Lutron", " " });

            Assert.Equal(new[] { "acme", "Lutron", "Pure Edge" }, f.Suggestions);
            Assert.False(f.IsDirty);
        }

        [Fact]
        public void Suggestions_BlankField_IsJustThePool()
        {
            var f = Manufacturer("");
            f.SetSuggestionPool(new[] { "Lutron", "Acme" });
            Assert.Equal(new[] { "Acme", "Lutron" }, f.Suggestions);
        }
    }
}
