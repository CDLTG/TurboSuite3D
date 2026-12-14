using System;
using System.Collections.Generic;

namespace TurboSuite.Shared.Constants;

/// <summary>
/// The canonical <see cref="ParameterNames.TurboSuiteRole"/> vocabulary — the strings a family
/// author writes into the "TurboSuite Role" type parameter, and the constants call sites compare
/// against. Two jobs, one param:
///
/// <list type="bullet">
/// <item><b>Classify</b> — what a placed family <i>is</i> (Sconce, Keypad, …), driving special
/// behavior. Most families carry <i>no</i> role and take the default path.</item>
/// <item><b>Find</b> — which single family in a category to stamp (FixtureTypeTag, …); the finder
/// picks the <c>FamilySymbol</c> whose role matches, not the one whose name equals a string.</item>
/// </list>
///
/// The one pure seam is <see cref="Canonicalize"/>: it turns whatever an author typed (any case,
/// stray whitespace) into an exact constant, or <see cref="string.Empty"/> when blank, absent, or
/// unrecognized — so blank and "not a real role" collapse to the same "no special behavior". There
/// is deliberately <b>no</b> name-match fallback anywhere; this is the whole classification contract.
/// </summary>
public static class Roles
{
    // ── Classify roles (on placed model families) ────────────────────────────────────────────────
    public const string Sconce = "Sconce";
    public const string Chandelier = "Chandelier";
    public const string PictureLight = "PictureLight";
    public const string WallVertical = "WallVertical";
    public const string CeilingFan = "CeilingFan";
    public const string ExhaustFan = "ExhaustFan";
    public const string FireplaceIgniter = "FireplaceIgniter";
    public const string Receptacle = "Receptacle";
    public const string Switch = "Switch";
    public const string Keypad = "Keypad";
    public const string DriverPlaceholder = "DriverPlaceholder";
    public const string HybridRepeater = "HybridRepeater";
    public const string ClearConnectGateway = "ClearConnectGateway";  // HQP7-RF (CC Type X) — BOM only
    public const string ShadeMotor = "ShadeMotor";

    // ── Finder roles (on tag / detail / annotation families) ─────────────────────────────────────
    public const string FixtureTypeTag = "FixtureTypeTag";
    public const string LinearTag = "LinearTag";
    public const string RunLengthTag = "RunLengthTag";
    public const string SwitchIdTag = "SwitchIdTag";
    public const string KeypadTag = "KeypadTag";
    public const string ShadeTag = "ShadeTag";              // Electrical Fixture tag on a ShadeMotor (Circuit Number)
    public const string DeviceTypeTag = "DeviceTypeTag";
    public const string FixtureSwitchlegTag = "FixtureSwitchlegTag";
    public const string RemoteSwitchlegTag = "RemoteSwitchlegTag";
    public const string ElectricalSwitchlegTag = "ElectricalSwitchlegTag";
    public const string DeviceSwitchlegTag = "DeviceSwitchlegTag";
    public const string LinearFeedTag = "LinearFeedTag";
    public const string LinearFeedDetail = "LinearFeedDetail";
    public const string DmxDecoderDetail = "DmxDecoderDetail";
    public const string DmxDriverDetail = "DmxDriverDetail";
    public const string DmxInterfaceDetail = "DmxInterfaceDetail";
    public const string DmxProcessorDetail = "DmxProcessorDetail";
    public const string DmxTerminatorDetail = "DmxTerminatorDetail";
    public const string DmxWireMarkAnnotation = "DmxWireMarkAnnotation";

    // Control one-line (TurboZones, Section 2). Enclosures are BRANDED parts → one role each; the component
    // tiles (module, LV slot) and the wire marker are brand-agnostic and shared. The renderer picks an
    // enclosure family by the node's EnclosureRole and fills it with module + LV-slot tile families. Every
    // one degrades to a renderer-drawn box/text when its family is absent, so the diagram draws without any
    // authored family. HOME NETWORK, wires, and stubs stay native (not catalog parts).
    public const string ControlPanelDetail = "ControlPanelDetail";        // PD8/PD9 enclosure
    public const string ControlLv21Detail = "ControlLv21Detail";          // LV21 enclosure (2 LV slots)
    public const string ControlSmartPanelDetail = "ControlSmartPanelDetail"; // QSPS shade panel
    public const string ControlModuleDetail = "ControlModuleDetail";      // module tile (shared)
    public const string ControlLvSlotDetail = "ControlLvSlotDetail";      // LV-compartment tile (shared)
    public const string ControlWireMarkAnnotation = "ControlWireMarkAnnotation";
    public const string ControlRepeaterDetail = "ControlRepeaterDetail";  // hybrid-repeater stamp (CC-A chain)
    // Row glyphs — a 4.5" detail-item symbol placed per list row (and the wireless one at the fan tap),
    // center-origin. Replaced the renderer-drawn figures so the shapes are authored, not code.
    public const string ControlKeypadGlyph = "ControlKeypadGlyph";        // wired keypad row (▽)
    public const string ControlShadeGlyph = "ControlShadeGlyph";          // shade motor row
    public const string ControlWirelessGlyph = "ControlWirelessGlyph";    // wireless keypad row + fan tap (RF)

    /// <summary>
    /// A human-facing phrase for a finder role, used in "not found" messages — deliberately decoupled
    /// from the family name (which may be renamed freely under the LOD scheme). Falls back to the role
    /// token for any value without a label (all classify roles, and unknowns), which never surfaces in
    /// a message because classify roles have no "not found" path.
    /// </summary>
    public static string Label(string? role)
        => role != null && FinderLabels.TryGetValue(role, out string? label) ? label : (role ?? string.Empty);

    private static readonly IReadOnlyDictionary<string, string> FinderLabels =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [FixtureTypeTag] = "Lighting Fixture (Type) tag",
            [LinearTag] = "Lighting Fixture (Linear Length) tag",
            [RunLengthTag] = "Lighting Fixture (Run Length) tag",
            [SwitchIdTag] = "Lighting Device (Switch ID) tag",
            [KeypadTag] = "Lighting Device (Keypad) tag",
            [ShadeTag] = "Electrical Fixture (Shade) tag",
            [DeviceTypeTag] = "Lighting Device (Type) tag",
            [FixtureSwitchlegTag] = "Lighting Fixture (Switchleg) tag",
            [RemoteSwitchlegTag] = "Lighting Fixture (Remote Switchleg) tag",
            [ElectricalSwitchlegTag] = "Electrical Fixture (Switchleg) tag",
            [DeviceSwitchlegTag] = "Lighting Device (Switchleg) tag",
            [LinearFeedTag] = "Linear Feed tag",
            [LinearFeedDetail] = "LV Leader (Switch) detail",
            [DmxDecoderDetail] = "DMX Decoder detail",
            [DmxDriverDetail] = "DMX Driver detail",
            [DmxInterfaceDetail] = "DMX Interface detail",
            [DmxProcessorDetail] = "DMX Processor detail",
            [DmxTerminatorDetail] = "DMX Terminator detail",
            [DmxWireMarkAnnotation] = "DMX Wire Mark annotation",
            [ControlPanelDetail] = "Control Panel (PD8/PD9) detail",
            [ControlLv21Detail] = "Control LV21 enclosure detail",
            [ControlSmartPanelDetail] = "Control Shade Panel detail",
            [ControlModuleDetail] = "Control Module tile detail",
            [ControlLvSlotDetail] = "Control LV Slot tile detail",
            [ControlWireMarkAnnotation] = "Control Wire Mark annotation",
            [ControlRepeaterDetail] = "Control Hybrid Repeater detail",
            [ControlKeypadGlyph] = "Control Keypad glyph",
            [ControlShadeGlyph] = "Control Shade glyph",
            [ControlWirelessGlyph] = "Control Wireless glyph",
        };

    /// <summary>Every recognized role, keyed case-insensitively to its canonical spelling.</summary>
    private static readonly IReadOnlyDictionary<string, string> Canonical =
        BuildCanonicalMap(new[]
        {
            Sconce, Chandelier, PictureLight, WallVertical, CeilingFan, ExhaustFan, FireplaceIgniter,
            Receptacle, Switch, Keypad, DriverPlaceholder, HybridRepeater, ClearConnectGateway, ShadeMotor,
            FixtureTypeTag, LinearTag, RunLengthTag, SwitchIdTag, KeypadTag, ShadeTag, DeviceTypeTag,
            FixtureSwitchlegTag, RemoteSwitchlegTag, ElectricalSwitchlegTag, DeviceSwitchlegTag,
            LinearFeedTag, LinearFeedDetail, DmxDecoderDetail, DmxDriverDetail, DmxInterfaceDetail,
            DmxProcessorDetail, DmxTerminatorDetail, DmxWireMarkAnnotation,
            ControlPanelDetail, ControlLv21Detail, ControlSmartPanelDetail, ControlModuleDetail,
            ControlLvSlotDetail, ControlWireMarkAnnotation, ControlRepeaterDetail,
            ControlKeypadGlyph, ControlShadeGlyph, ControlWirelessGlyph,
        });

    /// <summary>
    /// Normalize a raw "TurboSuite Role" value to its exact constant. Trims and matches
    /// case-insensitively, so authoring is forgiving; returns <see cref="string.Empty"/> for null,
    /// blank, or any value outside the vocabulary. The single point where an authored string becomes
    /// a role — every classify/find site reads through here, so there is exactly one thing to test.
    /// </summary>
    public static string Canonicalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        Canonical.TryGetValue(raw!.Trim(), out string? canon);
        return canon ?? string.Empty;
    }

    private static IReadOnlyDictionary<string, string> BuildCanonicalMap(string[] roles)
    {
        var map = new Dictionary<string, string>(roles.Length, StringComparer.OrdinalIgnoreCase);
        foreach (string role in roles)
            map[role] = role;
        return map;
    }
}
