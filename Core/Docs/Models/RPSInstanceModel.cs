namespace TurboSuite.Docs.Models;

public class RPSInstanceModel
{
    public string SwitchID { get; set; } = string.Empty;
    public string TypeMark { get; set; } = string.Empty;
    public string CatalogNumber { get; set; } = string.Empty;
    public string LoadName { get; set; } = string.Empty;
    private string _circuitNumber = string.Empty;
    /// <summary>Printed as the Lookup's Zone column; Revit's <c>&lt;unnamed&gt;</c> maps to
    /// <c>&lt;...&gt;</c> (<see cref="ZoneNumberText"/>).</summary>
    public string CircuitNumber
    {
        get => _circuitNumber;
        set => _circuitNumber = ZoneNumberText.Display(value);
    }
}
