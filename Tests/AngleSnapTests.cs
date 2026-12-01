using System;
using TurboSuite.Shared.Helpers;
using Xunit;

namespace TurboSuite.Tests.Shared
{
    /// <summary>Pins the shared ~1° square-angle snap (TurboDriver, TurboDMX, TurboName).</summary>
    public class AngleSnapTests
    {
        private static double Rad(double deg) => deg * Math.PI / 180.0;

        [Theory]
        [InlineData(0, true)]
        [InlineData(88.9, false)]
        [InlineData(89.1, true)]
        [InlineData(89.5, true)]
        [InlineData(90, true)]
        [InlineData(90.5, true)]
        [InlineData(90.9, true)]
        [InlineData(91.1, false)]
        [InlineData(180, true)]
        [InlineData(-90, true)]
        [InlineData(270, true)]
        [InlineData(45, false)]
        [InlineData(-21.37, false)]
        [InlineData(160, false)]
        public void IsNearRightAngle(double deg, bool expected)
        {
            Assert.Equal(expected, AngleSnap.IsNearRightAngle(Rad(deg)));
        }

        [Fact]
        public void Tolerance_IsOneDegree()
        {
            Assert.Equal(Math.PI / 180.0, AngleSnap.Tolerance);
        }
    }
}
