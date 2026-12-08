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
    /// control subsystem (DMX today, DALI next). A blank value is "unassigned". Protocol-agnostic:
    /// <see cref="DimmingProtocol"/> routes which subsystem owns a fixture, and this names the zone
    /// within it. Template shared param, bound per-family to DMX/DALI fixtures only.
    /// <c>DmxParameterNames.ControlZone</c> aliases this so the two subsystems key on one string.
    /// </summary>
    public const string ControlZone = "Control Zone";

    /// <summary>
    /// TurboDALI's per-circuit design address — the <c>L{loop}-{load##}</c> label (e.g. <c>L2-01</c>) written
    /// back to every element on a DALI circuit (its tape/downlight fixtures AND the remote driver/decoder
    /// device). A shared, instance-bound, taggable String param authored manually in the firm shared-param
    /// file (Phase 0), bound to <b>both Lighting Fixtures and Lighting Devices</b> so the driver device can
    /// carry the label too. A design/commissioning label, not a hardware DALI short address (0–63).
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
    public const string TypeMark = "Type Mark";
    public const string DimmingProtocol = "Dimming Protocol";
    public const string DimmingRange = "Dimming Range";
    public const string Voltage = "Voltage";
    public const string MaximumFixtures = "Maximum Fixtures";
    public const string Power = "Power";
    public const string PowerPerLength = "Power Per Length";
    public const string SubDriverPower = "Sub-Driver Power";
    public const string DeratingFactor = "Derating Factor";
    public const string RemotePowerSupply = "Remote Power Supply";
    public const string DataSheetUrl = "Data Sheet URL";
    public const string Manufacturer = "Manufacturer";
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
