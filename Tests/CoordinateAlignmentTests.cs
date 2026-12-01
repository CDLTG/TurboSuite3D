using System;
using System.Collections.Generic;
using TurboSuite.Setup;
using Xunit;

namespace TurboSuite.Tests.Setup
{
    /// <summary>
    /// Oracle suite for <see cref="CoordinateAlignment"/>. The "before"/"after" samples are the real readings from
    /// the coordinates spike (Revit 2025, Cactus Wren linked Origin to Origin into a firm-template project):
    /// before Acquire the link reads 1360 ft higher at a 160° angle; after Acquire both frames read the same.
    /// </summary>
    public class CoordinateAlignmentTests
    {
        private static double Deg(double d) => d * Math.PI / 180.0;

        // Spike "ALIGNMENT — BEFORE": host (template frame) vs link (architect's frame), same five points.
        private static readonly SharedSample[] BeforeAcquire =
        {
            new(0, 0, 0, 0, 0, 1360),
            new(100, 0, 0, -93.9693, 34.2020, 1360),
            new(0, 100, 0, -34.2020, -93.9693, 1360),
            new(0, 0, 10, 0, 0, 1370),
            new(-250, 400, 30, 98.1151, -461.3821, 1390),
        };

        // After Acquire: the host adopts the link's frame, so each pair reads the link's values on both sides.
        private static readonly SharedSample[] AfterAcquire =
        {
            new(0, 0, 1360, 0, 0, 1360),
            new(-93.9693, 34.2020, 1360, -93.9693, 34.2020, 1360),
            new(-34.2020, -93.9693, 1360, -34.2020, -93.9693, 1360),
            new(0, 0, 1370, 0, 0, 1370),
            new(98.1151, -461.3821, 1390, 98.1151, -461.3821, 1390),
        };

        private static CoordinateInput Input(
            IReadOnlyList<SharedSample> samples,
            int placements = 1,
            Vector3D? offset = null,
            double rotation = 0,
            Vector3D? pbpDelta = null,
            bool pinned = false) =>
            new(placements, offset ?? Vector3D.Zero, rotation, samples, pbpDelta ?? Vector3D.Zero, pinned);

        // ── Classify: one per state ─────────────────────────────────────────────

        [Fact]
        public void OriginToOrigin_FramesDiffer_NeedsAcquire()
        {
            var input = Input(BeforeAcquire);
            Assert.Equal(CoordinateState.NeedsAcquire, CoordinateAlignment.Classify(input));
            Assert.True(CoordinateAlignment.WorstSharedDelta(input.Samples) >= 1360);
        }

        [Fact]
        public void OriginToOrigin_FramesMatch_Aligned()
        {
            var input = Input(AfterAcquire);
            Assert.Equal(CoordinateState.Aligned, CoordinateAlignment.Classify(input));
            Assert.Equal(0, CoordinateAlignment.WorstSharedDelta(input.Samples));
        }

        [Fact]
        public void Offset_FramesMatch_SharedOnly()
        {
            var input = Input(AfterAcquire, offset: new Vector3D(40, -12, 0), rotation: Deg(160));
            Assert.Equal(CoordinateState.SharedOnly, CoordinateAlignment.Classify(input));
        }

        [Fact]
        public void Offset_FramesDiffer_Misplaced()
        {
            var input = Input(BeforeAcquire, offset: new Vector3D(40, -12, 0));
            Assert.Equal(CoordinateState.Misplaced, CoordinateAlignment.Classify(input));
        }

        [Fact]
        public void RotationOnly_IsNotIdentity()
        {
            var input = Input(BeforeAcquire, rotation: Deg(30));
            Assert.Equal(CoordinateState.Misplaced, CoordinateAlignment.Classify(input));
        }

        [Theory]
        [InlineData(2, true)]
        [InlineData(2, false)]
        [InlineData(3, true)]
        public void MultiplePlacements_WinsOverEverything(int placements, bool aligned)
        {
            var input = Input(aligned ? AfterAcquire : BeforeAcquire, placements: placements);
            Assert.Equal(CoordinateState.MultiplePlacements, CoordinateAlignment.Classify(input));
        }

        [Fact]
        public void NoSamples_CannotShowAMatch()
        {
            var input = Input(Array.Empty<SharedSample>());
            Assert.Equal(CoordinateState.NeedsAcquire, CoordinateAlignment.Classify(input));
        }

        // ── Tolerance edges ─────────────────────────────────────────────────────

        [Fact]
        public void OffsetAtTolerance_IsIdentity_JustOver_IsNot()
        {
            double t = CoordinateAlignment.IdentityOffsetTolerance;
            Assert.True(CoordinateAlignment.IsIdentity(Input(AfterAcquire, offset: new Vector3D(t, 0, 0))));
            Assert.False(CoordinateAlignment.IsIdentity(Input(AfterAcquire, offset: new Vector3D(t * 2, 0, 0))));
        }

        [Fact]
        public void RotationAtTolerance_IsIdentity_JustOver_IsNot()
        {
            double t = CoordinateAlignment.IdentityRotationTolerance;
            Assert.True(CoordinateAlignment.IsIdentity(Input(AfterAcquire, rotation: t)));
            Assert.True(CoordinateAlignment.IsIdentity(Input(AfterAcquire, rotation: -t)));
            Assert.False(CoordinateAlignment.IsIdentity(Input(AfterAcquire, rotation: t * 2)));
        }

        [Theory]
        [InlineData(2 * Math.PI)]
        [InlineData(-2 * Math.PI)]
        [InlineData(4 * Math.PI)]
        public void FullTurn_IsIdentity(double rotation)
        {
            Assert.True(CoordinateAlignment.IsIdentity(Input(AfterAcquire, rotation: rotation)));
        }

        [Fact]
        public void SharedDeltaAtTolerance_Matches_JustOver_Differs()
        {
            double t = CoordinateAlignment.SharedMatchTolerance;
            var at = Input(new[] { new SharedSample(0, 0, 0, t, 0, 0) });
            var over = Input(new[] { new SharedSample(0, 0, 0, t * 2, 0, 0) });
            Assert.Equal(CoordinateState.Aligned, CoordinateAlignment.Classify(at));
            Assert.Equal(CoordinateState.NeedsAcquire, CoordinateAlignment.Classify(over));
        }

        [Fact]
        public void OneBadSample_IsEnoughToDiffer()
        {
            var samples = new List<SharedSample>(AfterAcquire) { new(0, 0, 0, 0, 0, 1) };
            Assert.Equal(CoordinateState.NeedsAcquire, CoordinateAlignment.Classify(Input(samples)));
        }

        [Fact]
        public void NaNSample_CannotShowAMatch()
        {
            var input = Input(new[] { new SharedSample(0, 0, 0, double.NaN, 0, 0) });
            Assert.Equal(CoordinateState.NeedsAcquire, CoordinateAlignment.Classify(input));
        }

        // ── Plan: the action matrix ─────────────────────────────────────────────

        private static readonly Vector3D PbpOff = new(-14.2258, 2.5375, 3.0); // spike A1's move

        private static CoordinateActions PlanFor(CoordinateInput input) =>
            CoordinateAlignment.Plan(CoordinateAlignment.Classify(input), input);

        [Fact]
        public void Aligned_PbpOff_MovesPbpOnly()
        {
            var a = PlanFor(Input(AfterAcquire, pbpDelta: PbpOff, pinned: true));
            Assert.Equal(new CoordinateActions(false, true, false), a);
        }

        [Fact]
        public void Aligned_Unpinned_PinsOnly()
        {
            var a = PlanFor(Input(AfterAcquire, pinned: false));
            Assert.Equal(new CoordinateActions(false, false, true), a);
        }

        [Fact]
        public void Aligned_HandAcquired_OffersPbpAndPin()
        {
            var a = PlanFor(Input(AfterAcquire, pbpDelta: PbpOff, pinned: false));
            Assert.Equal(new CoordinateActions(false, true, true), a);
        }

        [Fact]
        public void Aligned_AllDone_NothingToDo()
        {
            var a = PlanFor(Input(AfterAcquire, pinned: true));
            Assert.True(a.NothingToDo);
            Assert.Equal(CoordinateActions.None, a);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void NeedsAcquire_AlwaysAcquires_PlusPbpAndPinAsNeeded(bool pbpOff, bool pinned)
        {
            var a = PlanFor(Input(BeforeAcquire, pbpDelta: pbpOff ? PbpOff : Vector3D.Zero, pinned: pinned));
            Assert.True(a.Acquire);
            Assert.Equal(pbpOff, a.MovePbp);
            Assert.Equal(!pinned, a.Pin);
            Assert.False(a.NothingToDo);
        }

        [Fact]
        public void PbpDeltaAtTolerance_NoMove_JustOver_Moves()
        {
            double t = CoordinateAlignment.PbpTolerance;
            Assert.False(PlanFor(Input(AfterAcquire, pbpDelta: new Vector3D(0, 0, t), pinned: true)).MovePbp);
            Assert.True(PlanFor(Input(AfterAcquire, pbpDelta: new Vector3D(0, 0, t * 2), pinned: true)).MovePbp);
        }

        [Theory]
        [InlineData(CoordinateState.SharedOnly)]
        [InlineData(CoordinateState.Misplaced)]
        [InlineData(CoordinateState.MultiplePlacements)]
        public void RefusalStates_PlanNothing_EvenWhenPbpOffAndUnpinned(CoordinateState state)
        {
            var input = Input(BeforeAcquire, pbpDelta: PbpOff, pinned: false);
            Assert.Equal(CoordinateActions.None, CoordinateAlignment.Plan(state, input));
        }

        [Fact]
        public void RefusalStates_FromClassify_PlanNothing()
        {
            Assert.True(PlanFor(Input(AfterAcquire, offset: new Vector3D(40, 0, 0), pbpDelta: PbpOff)).NothingToDo);
            Assert.True(PlanFor(Input(BeforeAcquire, offset: new Vector3D(40, 0, 0), pbpDelta: PbpOff)).NothingToDo);
            Assert.True(PlanFor(Input(BeforeAcquire, placements: 2, pbpDelta: PbpOff)).NothingToDo);
        }
    }
}
