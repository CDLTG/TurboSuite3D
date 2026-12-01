using System;
using TurboSuite.Shared.Helpers;

namespace TurboSuite.Name
{
    /// <summary>
    /// TurboName's label tilt: run parallel to the CAD the label came from, as that CAD appears on screen.
    /// The shim measures the CAD import's X axis on screen (<c>atan2(axis·Up, axis·Right)</c>); this turns that
    /// into the rotation to apply to a freshly created (always screen-square) <c>TextNote</c>.
    ///
    /// <para>Two rules:</para>
    /// <list type="number">
    /// <item><b>Snap:</b> within ~1° of a right angle (<see cref="AngleSnap"/>), the label stays square to the screen.
    /// A CAD at 90° reads along its other axis, so 0 is parallel to it too.</item>
    /// <item><b>Fold into (−90°, 90°]</b>, turning 180° when needed. This is <b>exactly Revit's Keep Readable
    /// boundary</b> (text-fan spike, Revit 2025, eight views: +90° draws as rotated, −90° and +91° draw flipped).
    /// Keep Readable flips only the <i>display</i>, not the API frame, so an unfolded tilt draws the text one way
    /// while "below" (the description offset, computed from the tilt) points the other: the description lands
    /// above its label. Folding keeps the drawn text and the API frame the same. It is load-bearing, not
    /// cosmetic.</item>
    /// </list>
    /// Pure and unit-tested (<c>Tests/LabelTiltTests</c>).
    /// </summary>
    public static class LabelTilt
    {
        /// <summary>The tilt, in radians within (−π/2, π/2], for a CAD axis at <paramref name="screenAngleRad"/> on screen.</summary>
        public static double FromScreenAngle(double screenAngleRad)
        {
            if (double.IsNaN(screenAngleRad) || double.IsInfinity(screenAngleRad)) return 0;
            if (AngleSnap.IsNearRightAngle(screenAngleRad)) return 0;

            double r = screenAngleRad % Math.PI; // (−π, π)
            if (r > Math.PI / 2) r -= Math.PI;
            else if (r <= -Math.PI / 2) r += Math.PI;
            return r;
        }
    }
}
