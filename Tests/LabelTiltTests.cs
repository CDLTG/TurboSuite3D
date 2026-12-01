using System;
using TurboSuite.Name;
using TurboSuite.Shared.Helpers;
using Xunit;

namespace TurboSuite.Tests.Name
{
    /// <summary>
    /// Oracle suite for <see cref="LabelTilt"/>. The "spike" rows are the text-fan spike's summary table (Revit 2025):
    /// the CAD's on-screen angle in each view, and the tilt the user confirmed against the walls.
    /// </summary>
    public class LabelTiltTests
    {
        private const double Eps = 1e-9;
        private static double Rad(double deg) => deg * Math.PI / 180.0;
        private static double Deg(double rad) => rad * 180.0 / Math.PI;

        [Theory]
        [InlineData(0, 0)]               // acquired 3D, Project North
        [InlineData(160, -20)]           // acquired 3D, True North
        [InlineData(30, 30)]             // acquired 3D, crop 30°; 2D Project3, Project North
        [InlineData(90, 0)]              // acquired 3D, crop −90° (snap)
        [InlineData(-21.3706, -21.3706)] // 2D Project2-style, Project North
        public void SpikeRows(double screenDeg, double expectedDeg)
        {
            Assert.Equal(expectedDeg, Deg(LabelTilt.FromScreenAngle(Rad(screenDeg))), 6);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(90)]
        [InlineData(180)]
        [InlineData(-90)]
        [InlineData(270)]
        [InlineData(-180)]
        [InlineData(89.5)]
        [InlineData(180.5)]
        [InlineData(-90.5)]
        public void NearRightAngles_SnapToZero(double screenDeg)
        {
            Assert.Equal(0, LabelTilt.FromScreenAngle(Rad(screenDeg)));
        }

        [Theory]
        [InlineData(91.5, -88.5)]
        [InlineData(120, -60)]
        [InlineData(-135, 45)]
        [InlineData(-100, 80)]
        [InlineData(200, 20)]
        [InlineData(-160, 20)]
        [InlineData(45, 45)]
        [InlineData(-45, -45)]
        [InlineData(88.5, 88.5)]
        [InlineData(-88.5, -88.5)]
        [InlineData(380, 20)]
        public void Folds_IntoReadableRange(double screenDeg, double expectedDeg)
        {
            Assert.Equal(expectedDeg, Deg(LabelTilt.FromScreenAngle(Rad(screenDeg))), 6);
        }

        [Fact]
        public void Sweep_AlwaysReadable_AndParallelOrSnapped()
        {
            for (double deg = -720; deg <= 720; deg += 0.37)
            {
                double input = Rad(deg);
                double tilt = LabelTilt.FromScreenAngle(input);

                Assert.True(tilt > -Math.PI / 2 && tilt <= Math.PI / 2 + Eps, $"{deg}° → {Deg(tilt)}° out of range");

                if (AngleSnap.IsNearRightAngle(input))
                {
                    Assert.Equal(0, tilt);
                }
                else
                {
                    // Same line as the input: they differ by a whole number of half turns.
                    double halfTurns = (input - tilt) / Math.PI;
                    Assert.True(Math.Abs(halfTurns - Math.Round(halfTurns)) < 1e-9, $"{deg}° → {Deg(tilt)}° not parallel");
                }
            }
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        public void NonFinite_IsSquare(double input)
        {
            Assert.Equal(0, LabelTilt.FromScreenAngle(input));
        }
    }
}
