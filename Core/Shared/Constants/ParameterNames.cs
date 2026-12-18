namespace TurboSuite.Shared.Constants;

/// <summary>
/// Centralized custom Revit parameter names. Add new entries here rather than
/// passing string literals to <c>LookupParameter</c>, so renames are one-touch
/// and every callsite is grep-discoverable.
/// </summary>
public static class ParameterNames
{
    // Lighting Device / Fixture instance parameters
    public const string SwitchId = "Switch ID";
    public const string ScaleFactor = "Scale Factor";
    public const string LinearLength = "Linear Length";
    public const string LinearPower = "Linear Power";
    public const string TwoGang = "Two Gang";
    public const string Orientation = "Orientation";
    public const string Angle = "Angle";

    /// <summary>
    /// Line-based "Fixture" families carry these: the model-space length and width of the plan
    /// footprint (the nested masking-region graphic is driven by them, mapped to its own
    /// <c>Symbol Length 1/4"</c> / <c>Symbol Width 1/4"</c> paper-scale params). TurboMask reads the
    /// <b>base</b> pair to redraw the footprint as detail lines at true model size — their presence is
    /// also what distinguishes a boxed "Fixture" from a centerline-only "Tape" run (which lacks a
    /// usable <see cref="SymbolWidth"/>). <c>Symbol Length</c> typically formula-tracks the built-in
    /// instance Length; read instance-first, then the type symbol.
    /// </summary>
    public const string SymbolLength = "Symbol Length";
    public const string SymbolWidth = "Symbol Width";

    /// <summary>
    /// Line-based "Tape" families: the distance from the family origin, along the stretch axis, to the
    /// connector symbol (both the nested connector annotation and the real electrical connector ride
    /// the same reference plane). TurboMask prefers the actual connector origin and uses this only as a
    /// fallback when no electrical connector is present.
    /// </summary>
    public const string ConnectorOffset = "Connector Offset";

    /// <summary>
    /// The one designer-set instance parameter grouping fixtures into control zones for a zone/loop-based
    /// control subsystem (TurboDMX and TurboDALI). A blank value is "unassigned". Protocol-agnostic:
    /// <see cref="DimmingProtocol"/> routes which subsystem owns a fixture, and this names the zone
    /// within it. Template shared param, bound per-family to DMX/DALI fixtures only.
    /// <c>DmxParameterNames.ControlZone</c> aliases this so the two subsystems key on one string.
    /// </summary>
    public const string ControlZone = "Control Zone";

    /// <summary>
    /// TurboDALI's write-back target — the <c>L{loop#}-{short##}</c> label (e.g. <c>L2-00</c>), where
    /// <c>##</c> <b>is</b> the zero-based DALI hardware short address (0–63). Written <b>per addressable
    /// unit</b> onto that unit's one element — the driver device, or a self-driven downlight fixture; a
    /// driver's tape fixtures carry none, and stale values are cleared. A shared, instance-bound, taggable
    /// String param authored manually in the firm shared-param file, bound to <b>both Lighting Fixtures and
    /// Lighting Devices</b> so the driver device can carry it. See <c>Shim/Dali/README.md</c>.
    /// </summary>
    public const string DaliAddress = "DALI Address";

    /// <summary>
    /// Yes/No <b>instance</b> family parameter that shows a fixture's emergency symbol. TurboDocs'
    /// Zone Schedule reads it (read-only) as the emergency-powered signal: a zone where some, but not
    /// all, fixtures have it checked gets an <c>{zone}.1 EMERGENCY</c> sub-row. Families without the
    /// parameter count as not emergency.
    /// </summary>
    public const string VisibilityEmergency = "Visibility_Emergency";

    // Lighting Device / Fixture type parameters
    /// <summary>
    /// The stable machine key TurboSuite classifies and finds families by — a shared <b>type</b>
    /// String param authored into the family, read off the <c>FamilySymbol</c>. It replaces every
    /// name-keyed classifier (hardcoded lists, editable ES sets, substring/keyword checks): a family
    /// can be renamed and LOD-reorganized forever without touching code, because nothing keys off the
    /// name. Values are the <see cref="Roles"/> vocabulary — a classify role on a placed family
    /// (Sconce, Keypad, …), or a finder role on a tag/detail/annotation family (FixtureTypeTag, …).
    /// Blank/absent/unrecognized all mean "no special behavior" (see <see cref="Roles.Canonicalize"/>).
    /// <b>Read-only to add-in code</b> — the sole writer is the family author.
    /// </summary>
    public const string TurboSuiteRole = "TurboSuite Role";

    /// <summary>
    /// Matched text, used as an identity: case and surrounding whitespace don't distinguish types. Every
    /// site that groups, keys or looks up by Type Mark goes through
    /// <see cref="TurboSuite.Shared.Helpers.TypeMarkText"/>, never the raw string. Natural-sort
    /// <i>ordering</i> stays <c>NaturalStringComparer</c>.
    /// </summary>
    public const string TypeMark = "Type Mark";

    /// <summary>
    /// Type parameter naming a fixture's or driver's dimming protocol. Matched text: compare only through
    /// <see cref="TurboSuite.Zones.Services.DimmingModuleResolver.Canonical"/>, which is case- and
    /// whitespace-blind and literal on hyphens; an off-list value canonicalizes to null and never matches a
    /// driver. Three readers:
    /// <list type="bullet">
    /// <item>TurboDriver / TurboRPS driver selection: a hard gate, so the driver's protocol must equal the
    /// fixture's.</item>
    /// <item>TurboZones / TurboDocs module type, via <see cref="TurboSuite.Zones.Services.DimmingModuleResolver"/>.
    /// It is not an identity map (MLV rides an ELV module; WIFI and CCX ride none; DMX and DALI hardware is
    /// counted by their subsystems). The rules live there.</item>
    /// <item>DMX / DALI subsystem membership (<c>ParameterHelper.IsDmx</c> / <c>IsDali</c>), which routes a
    /// fixture to TurboDMX or TurboDALI. It replaced the old <c>DMX Channels &gt; 0</c> test.</item>
    /// </list>
    /// </summary>
    public const string DimmingProtocol = "Dimming Protocol";
    public const string DimmingRange = "Dimming Range";

    /// <summary>
    /// Text type parameter (legacy Double/Integer values are read too). Matched text: compare through
    /// <see cref="TurboSuite.Shared.Helpers.VoltageText.MatchKey"/>, and parse a number through
    /// <see cref="TurboSuite.Shared.Helpers.VoltageText.TryParseVolts"/>. A single voltage
    /// (<c>24 V</c>, <c>24VDC</c>) keys to its number. Anything else keys to its trimmed text, and
    /// blank or zero means undeclared. Read by TurboDriver / TurboRPS (a hard gate) and by TurboDMX
    /// driver discovery.
    /// </summary>
    public const string Voltage = "Voltage";

    /// <summary>
    /// Driver type parameter: the most fixtures one driver may carry. <c>0</c> means no limit. TurboDriver
    /// packing only.
    /// </summary>
    public const string MaximumFixtures = "Maximum Fixtures";
    public const string Power = "Power";
    public const string PowerPerLength = "Power Per Length";
    public const string SubDriverPower = "Sub-Driver Power";

    /// <summary>
    /// Driver type parameter, a <b>Percentage</b>: the largest fraction of rated <c>Power</c> to load to
    /// (80 % reads as 0.8). A missing, zero or out-of-range value means no derate (1.0). It is applied only
    /// to the packing ceiling, <b>never</b> to the sub-driver-count validity math. Shared by TurboDriver
    /// (<c>ParameterHelper.GetDeratingFactor</c>) and TurboDMX driver packing
    /// (<c>TurboSuite.Dmx.DeratingFactor</c>), which follow the same rule.
    /// </summary>
    public const string DeratingFactor = "Derating Factor";
    public const string RemotePowerSupply = "Remote Power Supply";

    /// <summary>
    /// Matched text: one or more cut-sheet sources (URLs or paths) joined with <c>|</c>, never a comma.
    /// Read and write only through <see cref="TurboSuite.Shared.Helpers.SheetListText"/>. TurboDocs
    /// fetches every entry. TurboSchedule edits one entry per line, and its ↗ opens every entry.
    /// </summary>
    public const string DataSheetUrl = "Data Sheet URL";

    /// <summary>
    /// Matched text, an open set. Every site that <i>matches</i> manufacturers goes through
    /// <see cref="TurboSuite.Shared.Helpers.ManufacturerText.MatchKey"/>: TurboDriver's preference, Driver
    /// Match, and Counts' Rep Lists. TurboDocs' <c>SpecFieldsMatch</c> and the Counts "Mfr changed" log stay
    /// raw <b>on purpose</b>, because they exist to catch spelling differences.
    /// </summary>
    public const string Manufacturer = "Manufacturer";

    /// <summary>
    /// The first of six <c>Catalog Number1</c>–<c>6</c> / <c>Catalog Qty1</c>–<c>6</c> pairs. The qty side is
    /// a length-token, cut-list and quantity mini-grammar, owned by
    /// <see cref="TurboSuite.Docs.Services.CatalogLengthTokenResolver"/> (TurboDocs Counts) and pinned by its
    /// oracle tests. Read those rather than reconstructing the rules. A second consumer,
    /// <see cref="TurboSuite.Zones.Services.CatalogSlotTally"/>, reuses only <c>CatalogQtyParser</c> /
    /// <c>Evaluate</c> to order a control device's parts, and rejects the <c>@ft</c> / <c>@in</c> stock-cut
    /// modes, which need a Linear Length no keypad has. TurboDriver and TurboDMX read
    /// <c>Catalog Number1</c> for display.
    /// </summary>
    public const string CatalogNumber1 = "Catalog Number1";
    public const string CatalogQty1 = "Catalog Qty1";

    // TurboSchedule spec editor — Identity / Mechanical
    public const string Classification = "Classification";
    public const string Description2 = "Description2";
    public const string Finish1 = "Finish1";
    public const string Finish2 = "Finish2";
    public const string ListingsAndRatings = "Listings and Ratings";
    public const string Mounting = "Mounting";
    public const string CeilingThickness = "Ceiling Thickness";

    // TurboSchedule spec editor — Photometric
    public const string Lumens = "Lumens";
    public const string LumenEfficacy = "Lumen Efficacy";
    public const string BeamAngle = "Beam Angle";
    public const string Cbcp = "Center Beam Candle Power (CBCP)";
    public const string Cct = "Correlated Color Temperature (CCT)";
    public const string Cri = "Color Rendering Index (CRI)";
    public const string Sdcm = "Standard Deviation Color Matching (SDCM)";
    public const string Rf = "Color Fidelity (Rf)";
    public const string Rg = "Color Gamut (Rg)";

    // Circuit parameters
    public const string LoadClassification = "Load Classification";

    /// <summary>
    /// <b>No longer read by TurboSuite.</b> This connector-level value used to supply the control-module type.
    /// <see cref="DimmingProtocol"/> replaced it (see <c>DimmingModuleResolver</c> for why). The constant
    /// remains for native-Revit use.
    /// </summary>
    public const string LoadClassificationAbbreviation = "Load Classification Abbreviation";

    // Panel parameters
    public const string CircuitNaming = "Circuit Naming";
    public const string CircuitPrefix = "Circuit Prefix";
    public const string CircuitPrefixSeparator = "Circuit Prefix Separator";

    // TurboDocs "Docs Information" — shared instance parameters on Project Information, carried by the
    // firm template. What the documents print, not facts about the building.
    // Project (Text):
    public const string ProjectLocation = "CDL Project Location";
    // Company — the firm's contact info and branding; defaults from the template, changed per job only
    // intentionally (Address/Phone/Email Text; Website/Logo/banners URL):
    public const string CompanyAddress = "CDL Company Address";
    public const string CompanyPhone = "CDL Company Phone";
    public const string CompanyEmail = "CDL Company Email";
    public const string CompanyWebsite = "CDL Company Website";
    public const string CompanyLogo = "CDL Company Logo";
    public const string CompanyVerticalBanner = "CDL Company VBanner";
    public const string CompanyFooterBanner = "CDL Company FBanner";
    // Counts — the Counts workbook's raster copies of the branding (URL). Separate from the Company images
    // because those are PDFs (vector, for the PDF documents) and Excel can embed only PNG/JPEG:
    public const string CountsHeader = "CDL Counts Header";
    public const string CountsFooter = "CDL Counts Footer";
    public const string CountsBanner = "CDL Counts Banner";
}
