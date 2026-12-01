#nullable enable
using System.Collections.Generic;

namespace TurboSuite.Dmx.Input
{
    // The boundary types between the Revit-coupled reader (Shim/Dmx/Services/DmxModelReader) and the pure
    // Core layer (zone builder, contract builder, the main ViewModel). The reader populates these from the
    // active document with ZERO model writes; Core consumes them blind to Revit.

    /// <summary>One DMX lighting-fixture instance as read from the model — the engine's <c>TapeRun</c> raw
    /// material plus the native <c>Control Zone</c> value that groups it.</summary>
    public sealed class DmxFixtureReading
    {
        /// <summary>Host-document ElementId of the fixture instance (for selection / cluster binding later).</summary>
        public long ElementId { get; set; }

        /// <summary>The native <c>Control Zone</c> instance-parameter value. Empty ⇒ unassigned (excluded
        /// from the solve, surfaced as a count).</summary>
        public string ControlZone { get; set; } = "";

        /// <summary>DMX channel count read from the family (1 single … 6 RGBATW). No color model in code.</summary>
        public int Channels { get; set; }

        /// <summary>Tape run length in feet (the engine works in feet).</summary>
        public double LengthFt { get; set; }

        /// <summary>Watts per foot for this run (from the family/type).</summary>
        public double WattsPerFt { get; set; }

        /// <summary>Max fixtures per field-connectable daisy-chain (the "bundle" size) — read from the
        /// type's <c>DMX Bundle Size</c> param. <b>1 ⇒ no bundling</b> (each fixture packs independently,
        /// the pre-bundle default); missing/≤0 is clamped to 1 by the reader.</summary>
        public int MaxPerBundle { get; set; } = 1;

        /// <summary>The fixture's "same product" grouping key — its Type Mark. Fixtures only chain into
        /// one bundle when they share this (a different Type Mark = a different catalog number = a
        /// physically un-chainable product). The reader substitutes a per-type token when the real Type
        /// Mark is blank, so unmarked fixtures of different types never pool together.</summary>
        public string TypeMark { get; set; } = "";
    }

    /// <summary>A discovered decoder family type and its caps (Kind-1 part properties, read off the family).
    /// The designer ticks the job's kit from these ( curated-from-discovery).</summary>
    public sealed class DmxDecoderCandidate
    {
        /// <summary>Stable type identity (UniqueId) for persistence + re-resolution.</summary>
        public string TypeId { get; set; } = "";
        public string Name { get; set; } = "";
        public int MaxOutputs { get; set; }
        public double MaxAmpsPerOutput { get; set; }
        public double MaxWatts { get; set; }
    }

    /// <summary>A discovered driver family type and its caps (Kind-1 part properties, read off the family).</summary>
    public sealed class DmxDriverCandidate
    {
        public string TypeId { get; set; } = "";
        public string Name { get; set; } = "";

        /// <summary>The family's Type Mark (e.g. "CV"/"MD"/"ME") — the label the one-line driver box shows.
        /// Distinct from <see cref="Name"/> ("Family : Type"); empty if the family carries no Type Mark.</summary>
        public string TypeMark { get; set; } = "";

        public double RatedWatts { get; set; }
        public double OperatingVolts { get; set; }
        public double DeratingFactorRaw { get; set; }
    }

    /// <summary>A Lighting Device type skipped from the driver pool because its <c>Voltage</c> is declared but
    /// isn't a single voltage (<c>12/24 V</c>, <c>UNV</c>, <c>24 W</c> — see <c>VoltageText</c>). Surfaced in
    /// the window summary so the designer can fix the family instead of the driver silently vanishing.</summary>
    public sealed class DmxUnreadableVoltage
    {
        public string Name { get; set; } = "";
        public string RawVoltage { get; set; } = "";
    }

    /// <summary>The full read-only snapshot the reader hands the window: every DMX fixture, plus the
    /// discovered decoder/driver candidate pools. The window groups, declares loops, and solves off this.</summary>
    public sealed class DmxModelSnapshot
    {
        public IReadOnlyList<DmxFixtureReading> Fixtures { get; set; } = new List<DmxFixtureReading>();
        public IReadOnlyList<DmxDecoderCandidate> DecoderCandidates { get; set; } = new List<DmxDecoderCandidate>();
        public IReadOnlyList<DmxDriverCandidate> DriverCandidates { get; set; } = new List<DmxDriverCandidate>();

        /// <summary>Non-decoder device types whose non-blank Voltage fails the single-voltage shape. Blank-Voltage
        /// devices are not listed — they are simply not drivers.</summary>
        public IReadOnlyList<DmxUnreadableVoltage> UnreadableVoltageDrivers { get; set; } = new List<DmxUnreadableVoltage>();
    }
}
