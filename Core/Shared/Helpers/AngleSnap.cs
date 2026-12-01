using System;

namespace TurboSuite.Shared.Helpers
{
    /// <summary>
    /// The "square-angle snap" shared by every placement that can follow a rotated view: TurboDriver and TurboDMX
    /// stacks, TurboName labels. Within <see cref="Tolerance"/> of a right-angle multiple (0/90/180/270°), placement
    /// snaps to the screen instead of tilting. ~1°: clean angles land exactly, and nobody crops to 89°.
    /// The Shim's <c>ViewOrientationHelper.IsNearRightAngle</c> delegates here, so all of them share one tolerance.
    /// </summary>
    public static class AngleSnap
    {
        /// <summary>One degree, in radians.</summary>
        public const double Tolerance = Math.PI / 180.0;

        /// <summary>True when <paramref name="angleRad"/> is within <see cref="Tolerance"/> of a right-angle multiple.</summary>
        public static bool IsNearRightAngle(double angleRad)
        {
            double halfPi = Math.PI / 2.0;
            double nearest = Math.Round(angleRad / halfPi) * halfPi;
            return Math.Abs(angleRad - nearest) <= Tolerance;
        }
    }
}
