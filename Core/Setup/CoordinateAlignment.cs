using System;
using System.Collections.Generic;

namespace TurboSuite.Setup
{
    /// <summary>
    /// How our model's coordinates relate to the architect's link, decided from two independent facts:
    /// is the link placed Origin to Origin (identity transform), and do the two shared frames agree?
    /// </summary>
    public enum CoordinateState
    {
        /// <summary>Origin to Origin and the shared frames match: coordinates are already acquired.</summary>
        Aligned,

        /// <summary>Origin to Origin but the shared frames differ: Acquire Coordinates, then match the base point.</summary>
        NeedsAcquire,

        /// <summary>Not Origin to Origin, but the shared frames match: the link sits By Shared Coordinates.
        /// Nothing to do here; the architect must link our model By Shared Coordinates too.</summary>
        SharedOnly,

        /// <summary>Not Origin to Origin and the shared frames differ. Refused: acquiring would lock in a link
        /// placement that may simply be wrong.</summary>
        Misplaced,

        /// <summary>The link type is placed more than once. Refused: the API throws on Acquire in that case.</summary>
        MultiplePlacements,
    }

    /// <summary>A plain 3-vector in feet (Revit internal units), so Core stays Revit-free.</summary>
    public readonly record struct Vector3D(double X, double Y, double Z)
    {
        public static readonly Vector3D Zero = new(0, 0, 0);

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
    }

    /// <summary>
    /// One sample point read in both shared frames: the host's <c>GetProjectPosition(P)</c> and the link's
    /// <c>GetProjectPosition(T⁻¹·P)</c>. When the frames agree, the two readings are the same place.
    /// </summary>
    public readonly record struct SharedSample(
        double HostEastWest, double HostNorthSouth, double HostElevation,
        double LinkEastWest, double LinkNorthSouth, double LinkElevation)
    {
        /// <summary>Straight-line distance between the two readings, in feet.</summary>
        public double Delta
        {
            get
            {
                double dx = HostEastWest - LinkEastWest;
                double dy = HostNorthSouth - LinkNorthSouth;
                double dz = HostElevation - LinkElevation;
                return Math.Sqrt(dx * dx + dy * dy + dz * dz);
            }
        }
    }

    /// <summary>Everything the classifier needs, gathered by the shim's <c>CoordinateMatchService.Assess</c>.</summary>
    /// <param name="LinkPlacements">How many <c>RevitLinkInstance</c>s share the link's type.</param>
    /// <param name="LinkOffset">The link transform's origin, in host internal feet.</param>
    /// <param name="LinkRotationRad">The link transform's rotation about Z, in radians.</param>
    /// <param name="Samples">Sample points read in both shared frames.</param>
    /// <param name="PbpDelta">The architect's Project Base Point mapped into the host, minus ours (internal feet).</param>
    /// <param name="LinkPinned">Whether the link instance is pinned.</param>
    public sealed record CoordinateInput(
        int LinkPlacements,
        Vector3D LinkOffset,
        double LinkRotationRad,
        IReadOnlyList<SharedSample> Samples,
        Vector3D PbpDelta,
        bool LinkPinned);

    /// <summary>
    /// The three independent changes a match can make. Each one is planned on its own, so a model someone
    /// acquired by hand (reads <see cref="CoordinateState.Aligned"/>) is still offered the base-point move and
    /// the pin it never got.
    /// </summary>
    public readonly record struct CoordinateActions(bool Acquire, bool MovePbp, bool Pin)
    {
        public static readonly CoordinateActions None = new(false, false, false);

        /// <summary>True when there is nothing to change.</summary>
        public bool NothingToDo => !Acquire && !MovePbp && !Pin;
    }

    /// <summary>
    /// Pure classifier for TurboSetup's Match Coordinates to Link (and Project Setup's coordinates step).
    /// Revit-free and unit-tested (<c>Tests/CoordinateAlignmentTests</c>). The shim gathers a
    /// <see cref="CoordinateInput"/>; this decides the <see cref="CoordinateState"/> and the
    /// <see cref="CoordinateActions"/>.
    ///
    /// Spike-confirmed (Revit 2025, Cactus Wren): before Acquire the shared frames differ by 1360 ft (the
    /// architect's elevation) with a 160° angle; after Acquire they match to 0. Acquire never moves the Project
    /// Base Point, so the PBP delta is unchanged by it and still applies afterwards.
    /// </summary>
    public static class CoordinateAlignment
    {
        /// <summary>A link origin closer than this (feet) to ours counts as Origin to Origin.</summary>
        public const double IdentityOffsetTolerance = 1e-6;

        /// <summary>A link rotation smaller than this (radians) counts as unrotated.</summary>
        public const double IdentityRotationTolerance = 1e-6;

        /// <summary>Shared readings closer than this (feet) are the same place. Matches the spike's threshold.</summary>
        public const double SharedMatchTolerance = 1e-4;

        /// <summary>A base-point delta shorter than this (feet) needs no move.</summary>
        public const double PbpTolerance = 1e-6;

        /// <summary>True when the link sits Origin to Origin: no offset and no rotation (mod a full turn).</summary>
        public static bool IsIdentity(CoordinateInput input)
        {
            if (input.LinkOffset.Length > IdentityOffsetTolerance) return false;
            return Math.Abs(NormalizeAngle(input.LinkRotationRad)) <= IdentityRotationTolerance;
        }

        /// <summary>The largest sample delta, in feet. No samples → infinity (can't show a match).</summary>
        public static double WorstSharedDelta(IReadOnlyList<SharedSample> samples)
        {
            if (samples == null || samples.Count == 0) return double.PositiveInfinity;
            double worst = 0;
            foreach (var s in samples)
            {
                double d = s.Delta;
                if (double.IsNaN(d)) return double.PositiveInfinity;
                if (d > worst) worst = d;
            }
            return worst;
        }

        /// <summary>True when every sample reads the same place in both shared frames.</summary>
        public static bool SharedFramesMatch(CoordinateInput input) =>
            WorstSharedDelta(input.Samples) <= SharedMatchTolerance;

        public static CoordinateState Classify(CoordinateInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (input.LinkPlacements > 1) return CoordinateState.MultiplePlacements;

            bool identity = IsIdentity(input);
            bool match = SharedFramesMatch(input);
            return (identity, match) switch
            {
                (true, true) => CoordinateState.Aligned,
                (true, false) => CoordinateState.NeedsAcquire,
                (false, true) => CoordinateState.SharedOnly,
                _ => CoordinateState.Misplaced,
            };
        }

        /// <summary>
        /// The changes to make for <paramref name="state"/>. Only <see cref="CoordinateState.NeedsAcquire"/> and
        /// <see cref="CoordinateState.Aligned"/> plan anything; the refusal states plan nothing.
        /// </summary>
        public static CoordinateActions Plan(CoordinateState state, CoordinateInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (state != CoordinateState.NeedsAcquire && state != CoordinateState.Aligned)
                return CoordinateActions.None;

            return new CoordinateActions(
                Acquire: state == CoordinateState.NeedsAcquire,
                MovePbp: input.PbpDelta.Length > PbpTolerance,
                Pin: !input.LinkPinned);
        }

        /// <summary>Folds an angle into (−π, π].</summary>
        internal static double NormalizeAngle(double rad)
        {
            if (double.IsNaN(rad) || double.IsInfinity(rad)) return rad;
            double twoPi = 2 * Math.PI;
            double r = rad % twoPi;
            if (r > Math.PI) r -= twoPi;
            else if (r <= -Math.PI) r += twoPi;
            return r;
        }
    }
}
