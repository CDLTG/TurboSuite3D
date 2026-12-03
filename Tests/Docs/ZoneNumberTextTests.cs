using TurboSuite.Docs.Models;
using Xunit;

namespace TurboSuite.Tests.Docs
{
    /// <summary>
    /// Oracle suite for <see cref="ZoneNumberText"/>: Revit's unpaneled <c>&lt;unnamed&gt;</c> prints
    /// as <c>&lt;...&gt;</c>, case-blind; every other number (blank included) passes through.
    /// </summary>
    public class ZoneNumberTextTests
    {
        [Theory]
        [InlineData("<unnamed>", "<...>")]
        [InlineData("<UNNAMED>", "<...>")]
        [InlineData("12", "12")]
        [InlineData("1-12", "1-12")]
        [InlineData("", "")]
        public void Display_MapsOnlyUnnamed(string input, string expected) =>
            Assert.Equal(expected, ZoneNumberText.Display(input));

        [Fact]
        public void Display_NullPassesThrough() =>
            Assert.Null(ZoneNumberText.Display(null!));

        [Fact]
        public void Models_MapInTheirSetters()
        {
            Assert.Equal("<...>", new LoadsCircuitModel { CircuitNumber = "<unnamed>" }.CircuitNumber);
            Assert.Equal("<...>", new RPSInstanceModel { CircuitNumber = "<unnamed>" }.CircuitNumber);
            Assert.Equal("<...>", new RPSBreakdownModel { CircuitNumber = "<unnamed>" }.CircuitNumber);
        }
    }
}
