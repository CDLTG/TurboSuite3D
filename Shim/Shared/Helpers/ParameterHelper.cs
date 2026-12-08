#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using TurboSuite.Shared.Constants;

namespace TurboSuite.Shared.Helpers
{
    /// <summary>
    /// Helper class for reading and writing Revit parameters
    /// </summary>
    public static class ParameterHelper
    {
        #region Element Parameters

        /// <summary>
        /// Get Switch ID from element (built-in parameter)
        /// </summary>
	public static string GetSwitchID(Element element)
        {
            if (element == null) return string.Empty;

            Parameter param = element.LookupParameter(ParameterNames.SwitchId);
            if (param != null && param.HasValue)
            {
                string value = param.AsString();
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }

            return string.Empty;
        }

        /// <summary>
        /// Get Type Mark from element (built-in TYPE parameter)
        /// </summary>
        public static string GetTypeMark(Element element)
        {
            if (element == null) return string.Empty;

            // Type Mark is a type parameter — read from FamilySymbol, not instance
            FamilyInstance familyInstance = element as FamilyInstance;
            if (familyInstance != null && familyInstance.Symbol != null)
            {
                Parameter param = familyInstance.Symbol.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_MARK);
                if (param != null && param.HasValue)
                {
                    string value = param.AsString();
                    if (!string.IsNullOrWhiteSpace(value))
                        return value;
                }

                // Fallback: try by name on the type
                param = familyInstance.Symbol.LookupParameter(ParameterNames.TypeMark);
                if (param != null && param.HasValue)
                {
                    return param.AsString() ?? string.Empty;
                }
            }

            // Last resort: try on the instance itself (shouldn't work but just in case)
            Parameter instanceParam = element.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_MARK);
            if (instanceParam != null && instanceParam.HasValue)
            {
                return instanceParam.AsString() ?? string.Empty;
            }

            return string.Empty;
        }

        /// <summary>
        /// Get Comments from element (built-in instance parameter)
        /// </summary>
        public static string GetComments(Element element)
        {
            if (element == null) return string.Empty;

            Parameter param = element.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
            if (param != null && param.HasValue)
            {
                return param.AsString() ?? string.Empty;
            }

            return string.Empty;
        }

        /// <summary>
        /// Reads a length-valued (Double, internal feet) parameter, instance first then the type symbol,
        /// returning null when absent or unset.
        /// </summary>
        public static double? ReadLength(FamilyInstance fixture, string name)
        {
            foreach (var p in new[] { fixture.LookupParameter(name), fixture.Symbol?.LookupParameter(name) })
            {
                if (p != null && p.StorageType == StorageType.Double && p.HasValue)
                    return p.AsDouble();
            }
            return null;
        }

        /// <summary>
        /// Get Linear Length from element (instance parameter)
        /// </summary>
        public static double GetLinearLength(Element element)
        {
            if (element == null) return 0.0;

            Parameter param = element.LookupParameter(ParameterNames.LinearLength);
            return param?.AsDouble() ?? 0.0;
        }

        /// <summary>
        /// Get Linear Power (wattage) from element (instance parameter)
        /// </summary>
        public static double GetLinearPower(Element element)
        {
            if (element == null) return 0.0;

            Parameter param = element.LookupParameter(ParameterNames.LinearPower);
            if (param != null && param.HasValue)
            {
                double internalValue = param.AsDouble();
                try
                {
                    return UnitUtils.ConvertFromInternalUnits(
                        internalValue,
                        UnitTypeId.Watts);
                }
                catch
                {
                    return internalValue;
                }
            }
            return 0.0;
        }

        /// <summary>
        /// Get Manufacturer from a FamilySymbol (type parameter)
        /// </summary>
        public static string GetManufacturer(FamilySymbol symbol)
        {
            if (symbol == null) return string.Empty;

            Parameter param = symbol.get_Parameter(BuiltInParameter.ALL_MODEL_MANUFACTURER);
            if (param != null && param.HasValue)
            {
                return param.AsString() ?? string.Empty;
            }

            return string.Empty;
        }

        /// <summary>
        /// Get Manufacturer from a FamilyInstance (delegates to symbol overload)
        /// </summary>
        public static string GetManufacturer(FamilyInstance instance)
        {
            if (instance?.Symbol == null) return string.Empty;
            return GetManufacturer(instance.Symbol);
        }

        /// <summary>
        /// Get Dimming Protocol from a FamilySymbol (type parameter)
        /// </summary>
        public static string GetDimmingProtocol(FamilySymbol symbol)
        {
            if (symbol == null) return string.Empty;
            Parameter param = symbol.LookupParameter(ParameterNames.DimmingProtocol);
            if (param != null && param.HasValue)
            {
                return param.AsString() ?? string.Empty;
            }
            return string.Empty;
        }

        /// <summary>
        /// Get Dimming Protocol from a FamilyInstance (delegates to symbol overload)
        /// </summary>
        public static string GetDimmingProtocol(FamilyInstance instance)
        {
            if (instance?.Symbol == null) return string.Empty;
            return GetDimmingProtocol(instance.Symbol);
        }

        /// <summary>DMX subsystem membership: the fixture's Dimming Protocol canonicalizes to DMX
        /// (<see cref="TurboSuite.Zones.Services.DimmingModuleResolver.Canonical"/> — case- and
        /// whitespace-insensitive). The one membership test every DMX site uses.</summary>
        public static bool IsDmx(FamilyInstance instance) =>
            TurboSuite.Zones.Services.DimmingModuleResolver.Is(GetDimmingProtocol(instance), "DMX");

        /// <summary>DALI subsystem membership — same rule as <see cref="IsDmx"/>.</summary>
        public static bool IsDali(FamilyInstance instance) =>
            TurboSuite.Zones.Services.DimmingModuleResolver.Is(GetDimmingProtocol(instance), "DALI");

        /// <summary>Emergency-powered fixture: the <c>Visibility_Emergency</c> Yes/No instance
        /// parameter (the one that shows the emergency symbol) is checked. Absent or non-Yes/No
        /// reads as not emergency.</summary>
        public static bool IsEmergency(FamilyInstance instance)
        {
            Parameter param = instance?.LookupParameter(ParameterNames.VisibilityEmergency);
            return param != null && param.StorageType == StorageType.Integer
                && param.HasValue && param.AsInteger() == 1;
        }

        /// <summary>
        /// Get the canonical <see cref="Roles"/> value from a FamilySymbol's "TurboSuite Role" type
        /// parameter — the stable machine key that replaced name-matching. Returns
        /// <see cref="string.Empty"/> for blank, absent, or unrecognized (Canonicalize's contract),
        /// which every classify/find site reads as "no special behavior". Read-only: nothing writes Role.
        /// </summary>
        public static string GetRole(FamilySymbol symbol)
        {
            if (symbol == null) return string.Empty;
            return Roles.Canonicalize(symbol.LookupParameter(ParameterNames.TurboSuiteRole)?.AsString());
        }

        /// <summary>
        /// Get the TurboSuite Role from a FamilyInstance (delegates to symbol overload).
        /// </summary>
        public static string GetRole(FamilyInstance instance)
        {
            if (instance?.Symbol == null) return string.Empty;
            return GetRole(instance.Symbol);
        }

        /// <summary>
        /// True when a family instance exposes an electrical connector of the <c>Controls</c> system
        /// type — the mark of a wireless keypad (and of a hybrid-repeater panel). This connector is the
        /// wireless discriminator: wired keypads carry none, which is what keeps TurboWire from biting
        /// them and what makes <c>ElectricalSystem.Create</c> refuse them. It replaces the retired
        /// "Wireless" shared yes/no parameter. Shared by TurboWire's keypad pre-selection and
        /// TurboZones' keypad counting so both read one identity.
        /// </summary>
        public static bool HasControlsConnector(FamilyInstance instance)
        {
            ConnectorManager cm = instance?.MEPModel?.ConnectorManager;
            if (cm == null) return false;
            foreach (Connector c in cm.Connectors)
            {
                if (c.Domain == Domain.DomainElectrical &&
                    c.ElectricalSystemType == ElectricalSystemType.Controls)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Find THE family symbol in a category carrying a given finder <see cref="Roles"/> value — the
        /// Role-keyed replacement for name-based tag/detail/annotation lookup. Returns the first match
        /// (the authoring convention is one family per finder-role per category, enforced by the audit
        /// spike, so "first" is deterministic) or null if none is loaded — callers surface the same
        /// "not found" error as before. Any type of the family matches, since Role is authored per type.
        /// </summary>
        public static FamilySymbol FindByRole(Document doc, BuiltInCategory category, string role)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(FamilySymbol))
                .OfCategory(category)
                .Cast<FamilySymbol>()
                .FirstOrDefault(fs => GetRole(fs) == role);
        }

        /// <summary>
        /// Find the family symbol in a category carrying a given finder <see cref="Roles"/> value whose
        /// type name matches <paramref name="typeName"/> (exact, case-insensitive). Used by the tag
        /// finders that target a specific type within the role-matched family (e.g. "Tag_Top").
        /// A null <paramref name="typeName"/> matches any type, identical to the role-only overload.
        /// Returns null if none is loaded.
        /// </summary>
        public static FamilySymbol FindByRole(Document doc, BuiltInCategory category, string role, string typeName)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(FamilySymbol))
                .OfCategory(category)
                .Cast<FamilySymbol>()
                .FirstOrDefault(fs => GetRole(fs) == role
                                   && (typeName == null || string.Equals(fs.Name, typeName, StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>
        /// Get Voltage from a FamilySymbol (type parameter)
        /// </summary>
        public static string GetVoltage(FamilySymbol symbol)
        {
            if (symbol == null) return string.Empty;
            Parameter param = symbol.LookupParameter(ParameterNames.Voltage);
            if (param != null && param.HasValue)
            {
                if (param.StorageType == StorageType.String)
                {
                    string val = param.AsString() ?? string.Empty;
                    return val == "0" ? string.Empty : val;
                }
                if (param.StorageType == StorageType.Double)
                {
                    double internalValue = param.AsDouble();
                    if (Math.Abs(internalValue) < 0.001) return string.Empty;
                    try
                    {
                        // "0.##" invariant, not F0: a fractional legacy value (12.5) must read back as
                        // itself, not round to 13 before VoltageText keys it.
                        double volts = UnitUtils.ConvertFromInternalUnits(internalValue, UnitTypeId.Volts);
                        return volts.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                    }
                    catch
                    {
                        return internalValue.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                    }
                }
                if (param.StorageType == StorageType.Integer)
                {
                    int val = param.AsInteger();
                    return val == 0 ? string.Empty : val.ToString();
                }
            }
            return string.Empty;
        }

        /// <summary>
        /// Get Voltage from a FamilyInstance (delegates to symbol overload)
        /// </summary>
        public static string GetVoltage(FamilyInstance instance)
        {
            if (instance?.Symbol == null) return string.Empty;
            return GetVoltage(instance.Symbol);
        }

        /// <summary>
        /// Get Maximum Fixtures from a FamilySymbol (type parameter, integer).
        /// Returns 0 if the parameter is absent or has no value (meaning no limit).
        /// </summary>
        public static int GetMaximumFixtures(FamilySymbol symbol)
        {
            if (symbol == null) return 0;
            Parameter param = symbol.LookupParameter(ParameterNames.MaximumFixtures);
            if (param != null && param.HasValue)
            {
                return param.AsInteger();
            }
            return 0;
        }

        /// <summary>
        /// Get Power (total watts) from a FamilySymbol type parameter
        /// </summary>
        public static double GetDriverPower(FamilySymbol symbol)
        {
            if (symbol == null) return 0.0;

            Parameter param = symbol.LookupParameter(ParameterNames.Power);
            if (param != null && param.HasValue)
            {
                double internalValue = param.AsDouble();
                try
                {
                    return UnitUtils.ConvertFromInternalUnits(
                        internalValue,
                        UnitTypeId.Watts);
                }
                catch
                {
                    return internalValue;
                }
            }
            return 0.0;
        }

        /// <summary>
        /// Get the driver Derating factor (0,1] from a FamilySymbol type parameter.
        /// The parameter is a Percentage type, so AsDouble() returns the ratio directly
        /// (80% -> 0.8); no unit conversion is needed. Missing, unset, or out-of-range
        /// values fall back to 1.0 (no derate) so existing driver families are unaffected.
        /// </summary>
        public static double GetDeratingFactor(FamilySymbol symbol)
        {
            if (symbol == null) return 1.0;

            Parameter param = symbol.LookupParameter(ParameterNames.DeratingFactor);
            if (param != null && param.HasValue)
            {
                double factor = param.AsDouble();
                // Clamp to (0, 1]: treat 0/blank/negative as "no derate", and never
                // allow >100% which would inflate capacity above the rated value.
                if (factor > 0.0 && factor <= 1.0)
                {
                    return factor;
                }
            }
            return 1.0;
        }

        /// <summary>
        /// Get Sub-Driver Power (watts per sub-driver) from a FamilySymbol type parameter
        /// </summary>
        public static double GetSubDriverPower(FamilySymbol symbol)
        {
            if (symbol == null) return 0.0;

            Parameter param = symbol.LookupParameter(ParameterNames.SubDriverPower);
            if (param != null && param.HasValue)
            {
                double internalValue = param.AsDouble();
                try
                {
                    return UnitUtils.ConvertFromInternalUnits(
                        internalValue,
                        UnitTypeId.Watts);
                }
                catch
                {
                    return internalValue;
                }
            }
            return 0.0;
        }

        #endregion

        #region Circuit Parameters

        /// <summary>
        /// Get Circuit Number from ElectricalSystem
        /// </summary>
        public static string GetCircuitNumber(ElectricalSystem circuit)
        {
            if (circuit == null) return string.Empty;

            Parameter param = circuit.get_Parameter(BuiltInParameter.RBS_ELEC_CIRCUIT_NUMBER);
            return param?.AsString() ?? string.Empty;
        }

        /// <summary>
        /// Get Load Name from ElectricalSystem
        /// </summary>
        public static string GetLoadName(ElectricalSystem circuit)
        {
            if (circuit == null) return string.Empty;

            Parameter param = circuit.get_Parameter(BuiltInParameter.RBS_ELEC_CIRCUIT_NAME);
            return param?.AsString() ?? string.Empty;
        }

        /// <summary>
        /// Get Apparent Load from ElectricalSystem
        /// </summary>
        public static double GetApparentLoad(ElectricalSystem circuit)
        {
            if (circuit == null) return 0.0;

            Parameter param = circuit.get_Parameter(BuiltInParameter.RBS_ELEC_APPARENT_LOAD);
            if (param != null && param.HasValue)
            {
                double internalValue = param.AsDouble();
                try
                {
                    double displayValue = Autodesk.Revit.DB.UnitUtils.ConvertFromInternalUnits(
                        internalValue,
                        Autodesk.Revit.DB.UnitTypeId.VoltAmperes);
                    return displayValue;
                }
                catch
                {
                    // Fallback: return raw value
                    return internalValue;
                }
            }

            return 0.0;
        }

        /// <summary>
        /// Get Panel Name from ElectricalSystem
        /// </summary>
        public static string GetPanelName(ElectricalSystem circuit)
        {
            if (circuit == null) return string.Empty;

            Parameter param = circuit.get_Parameter(BuiltInParameter.RBS_ELEC_CIRCUIT_PANEL_PARAM);
            return param?.AsString() ?? string.Empty;
        }

        /// <summary>
        /// Get Comments from an ElectricalSystem circuit (built-in instance parameter)
        /// </summary>
        public static string GetCircuitComments(ElectricalSystem circuit)
        {
            if (circuit == null) return string.Empty;
            Parameter param = circuit.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
            if (param != null && param.HasValue)
                return param.AsString() ?? string.Empty;
            return string.Empty;
        }

        /// <summary>
        /// Get Load Classification (full display name) from an ElectricalSystem circuit
        /// </summary>
        public static string GetLoadClassificationName(ElectricalSystem circuit)
        {
            if (circuit == null) return string.Empty;
            Parameter param = circuit.LookupParameter(ParameterNames.LoadClassification);
            if (param != null && param.HasValue)
                return param.AsString() ?? string.Empty;
            return string.Empty;
        }

        #endregion

        #region Panel Parameters

        /// <summary>
        /// The name of the distribution system a panel distributes downstream (e.g. "35 V", "120 V"),
        /// read from <c>RBS_FAMILY_CONTENT_DISTRIBUTION_SYSTEM</c> as its display string. Empty when the
        /// panel has no distribution system set. This is the signal
        /// <see cref="TurboSuite.Shared.Services.PanelClassifier"/> uses to tell lighting panels from
        /// shade/control (35 V) panels.
        /// </summary>
        public static string GetPanelDistributionSystemName(FamilyInstance panel)
        {
            Parameter param = panel?.get_Parameter(BuiltInParameter.RBS_FAMILY_CONTENT_DISTRIBUTION_SYSTEM);
            return param?.AsValueString() ?? string.Empty;
        }

        /// <summary>Returns the electrical equipment panel instance with the given name, or null if not found.</summary>
        public static Element GetPanelElement(Document doc, string panelName)
        {
            if (doc == null || string.IsNullOrEmpty(panelName)) return null;

            return new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_ElectricalEquipment)
                .OfClass(typeof(FamilyInstance))
                .FirstOrDefault(e => e.Name == panelName);
        }

        /// <summary>
        /// Returns the "Circuit Naming" parameter on a panel. Falls back to a manual ordered-parameter
        /// scan because <c>LookupParameter</c> doesn't always find built-in enum parameters by display name.
        /// </summary>
        public static Parameter FindCircuitNamingParameter(Element panel)
        {
            if (panel == null) return null;

            // LookupParameter may not find built-in enum parameters by display name.
            // Fall back to iterating all parameters for an exact name match.
            Parameter param = panel.LookupParameter(ParameterNames.CircuitNaming);
            if (param != null) return param;

            foreach (Parameter p in panel.GetOrderedParameters())
            {
                if (p.Definition.Name == "Circuit Naming")
                    return p;
            }
            return null;
        }

        /// <summary>Returns the panel's Circuit Naming option as its display string (e.g. "Standard", "Prefixed"), or "" if unset.</summary>
        public static string GetCircuitNaming(Element panel)
        {
            Parameter param = FindCircuitNamingParameter(panel);
            if (param == null || !param.HasValue) return "";
            // For ElementId storage, AsValueString() returns the display name
            string display = param.AsValueString();
            if (string.IsNullOrEmpty(display)) return "";
            return display;
        }

        // Built-in Revit ElementIds for Circuit Naming options (stable across projects)
        private static readonly Dictionary<string, ElementId> CircuitNamingMap = new Dictionary<string, ElementId>
        {
            { "Prefixed",   new ElementId(-7000010L) },
            { "Standard",   new ElementId(-7000011L) },
            { "Panel Name", new ElementId(-7000012L) },
            { "By Phase",   new ElementId(-7000013L) },
            { "By Project", new ElementId(-7000014L) },
        };

        public static readonly List<string> CircuitNamingOptions = new List<string>
        {
            "(None)", "Prefixed", "Standard", "Panel Name", "By Phase", "By Project"
        };

        /// <summary>Returns the panel's Circuit Prefix string, or empty if unset.</summary>
        public static string GetCircuitPrefix(Element panel)
        {
            if (panel == null) return string.Empty;
            Parameter param = panel.LookupParameter(ParameterNames.CircuitPrefix);
            if (param != null && param.HasValue)
                return param.AsString() ?? string.Empty;
            return string.Empty;
        }

        /// <summary>Returns the panel's Circuit Prefix Separator string, or empty if unset.</summary>
        public static string GetCircuitPrefixSeparator(Element panel)
        {
            if (panel == null) return string.Empty;
            Parameter param = panel.LookupParameter(ParameterNames.CircuitPrefixSeparator);
            if (param != null && param.HasValue)
                return param.AsString() ?? string.Empty;
            return string.Empty;
        }

        /// <summary>
        /// Sets the panel's Circuit Naming option from its display string (e.g. "Standard"). "(None)" or empty
        /// clears the parameter. Caller must run inside a Transaction. No-op if the parameter is read-only or
        /// the value is not one of <see cref="CircuitNamingOptions"/>.
        /// </summary>
        public static void SetCircuitNaming(Element panel, string value)
        {
            if (panel == null) return;

            Parameter param = FindCircuitNamingParameter(panel);
            if (param == null || param.IsReadOnly) return;

            if (string.IsNullOrEmpty(value) || value == "(None)")
            {
                param.Set(ElementId.InvalidElementId);
                return;
            }

            if (CircuitNamingMap.TryGetValue(value, out ElementId eid))
                param.Set(eid);
        }

        /// <summary>Sets the panel's Circuit Prefix. Caller must run inside a Transaction.</summary>
        public static void SetCircuitPrefix(Element panel, string value)
        {
            if (panel == null) return;
            Parameter param = panel.LookupParameter(ParameterNames.CircuitPrefix);
            if (param != null && !param.IsReadOnly)
                param.Set(value ?? "");
        }

        /// <summary>Sets the panel's Circuit Prefix Separator. Caller must run inside a Transaction.</summary>
        public static void SetCircuitPrefixSeparator(Element panel, string value)
        {
            if (panel == null) return;
            Parameter param = panel.LookupParameter(ParameterNames.CircuitPrefixSeparator);
            if (param != null && !param.IsReadOnly)
                param.Set(value ?? "");
        }

        #endregion

        #region Validation

        /// <summary>
        /// Check if element has a non-null, non-empty Switch ID
        /// </summary>
        public static bool HasSwitchID(Element element)
        {
            string switchId = GetSwitchID(element);
            return !string.IsNullOrWhiteSpace(switchId);
        }

        /// <summary>
        /// Check if a Lighting Fixture has the "Remote Power Supply" type parameter checked (Yes)
        /// </summary>
        public static bool HasRemotePowerSupply(FamilyInstance element)
            => HasRemotePowerSupply(element?.Symbol);

        /// <summary>
        /// Check if a Lighting Fixture type has the "Remote Power Supply" type parameter checked (Yes).
        /// </summary>
        public static bool HasRemotePowerSupply(FamilySymbol symbol)
        {
            if (symbol == null) return false;
            Parameter param = symbol.LookupParameter(ParameterNames.RemotePowerSupply);
            return param != null && param.HasValue && param.AsInteger() == 1;
        }

        #endregion
    }
}
