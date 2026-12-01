using Autodesk.Revit.DB;

namespace TurboSuite.Name.Models;

/// <summary>
/// Room data extracted from a linked CAD file — name, ceiling height, and source location.
/// <paramref name="CadXAxis"/> is the CAD import's X axis in the model (<c>cadTransform.BasisX</c>): the direction
/// TurboName's labels run parallel to, measured on screen per view (see <c>LabelTilt</c>).
/// </summary>
public record CadRoomData(string RoomName, string CeilingHeight, XYZ RevitPoint, XYZ CadXAxis);
