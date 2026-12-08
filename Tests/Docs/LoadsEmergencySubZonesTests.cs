using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using TurboSuite.Docs.Models;
using TurboSuite.Docs.Services;
using Xunit;

namespace TurboSuite.Tests.Docs
{
    /// <summary>
    /// Oracle suite for <see cref="LoadsEmergencySubZones"/>: when a zone gets its
    /// <c>{zone}.1 EMERGENCY</c> marker row, that the row always follows its parent (in both the
    /// By Zone list and By Room sections), and its columns: Dimming <c>EM</c>, the emergency
    /// fixtures' types, then Qty/Supply/Watts blank.
    /// </summary>
    public class LoadsEmergencySubZonesTests
    {
        private static LoadsCircuitModel Zone(string number, string room = "Entry", double va = 64, bool em = false) =>
            new LoadsCircuitModel
            {
                CircuitNumber = number,
                LoadName = $"Load {number}",
                RoomName = room,
                DimmingProtocol = "0-10V",
                ApparentLoadVA = va,
                FixtureGroups = new List<LoadsFixtureGroup> { new LoadsFixtureGroup { TypeMark = "RB", Quantity = 4 } },
                DriverSwitchIDs = new List<string> { "X01a" },
                HasEmergencySubZone = em,
                EmergencyFixtureGroups = em
                    ? new List<LoadsFixtureGroup> { new LoadsFixtureGroup { TypeMark = "RA", Quantity = 2 } }
                    : new List<LoadsFixtureGroup>(),
            };

        [Theory]
        [InlineData(0, 4, false)] // no emergency fixtures
        [InlineData(2, 4, true)]  // some
        [InlineData(4, 4, false)] // all: prints as a regular zone
        [InlineData(0, 0, false)] // no fixtures at all
        public void Applies_OnlyWhenSomeButNotAll(int emergency, int total, bool expected) =>
            Assert.Equal(expected, LoadsEmergencySubZones.Applies(emergency, total));

        [Fact]
        public void SubRow_IsZoneDotOne_Emergency_Em_EmergencyTypes_RestBlank()
        {
            var sub = LoadsEmergencySubZones.SubRowFor(Zone("102", em: true));

            Assert.True(sub.IsEmergencySubZone);
            Assert.Equal("102.1", sub.CircuitNumber);
            Assert.Equal("EMERGENCY", sub.LoadName);
            Assert.Equal("Entry", sub.RoomName);
            Assert.Equal("EM", sub.DimmingProtocol);
            Assert.Equal("RA", sub.FixturesDisplay);   // the emergency fixtures only, not the parent's RB
            Assert.Equal("", sub.QuantityDisplay);
            Assert.Equal("", sub.DriverDisplay);
            Assert.Equal("", sub.TotalWattsDisplay);
        }

        [Fact]
        public void Expand_InsertsAfterParent_KeepsCallerOrder()
        {
            var rows = LoadsEmergencySubZones.Expand(new[] { Zone("101"), Zone("102", em: true), Zone("103") });

            Assert.Equal(new[] { "101", "102", "102.1", "103" }, rows.Select(r => r.CircuitNumber));
        }

        [Fact]
        public void Expand_IsIdempotent()
        {
            var once = LoadsEmergencySubZones.Expand(new[] { Zone("102", em: true) });
            var twice = LoadsEmergencySubZones.Expand(once);

            Assert.Equal(new[] { "102", "102.1" }, twice.Select(r => r.CircuitNumber));
        }

        [Fact]
        public void UnpaneledZone_GetsNoSubRow()
        {
            var plain = Zone("<unnamed>");
            var withEm = Zone("<unnamed>", em: true);
            withEm.LoadName = "Cove";

            var rows = LoadsEmergencySubZones.Expand(new[] { plain, withEm });

            // Local switching / DMX / DALI zones: emergency fixtures there print no sub-row.
            Assert.Equal(new[] { "<...>", "<...>" }, rows.Select(r => r.CircuitNumber));
            Assert.DoesNotContain(rows, r => r.IsEmergencySubZone);
        }

        [Fact]
        public void ByRoom_SubRowFollowsParent_RoomTotalUnchanged()
        {
            // "102-1" is the kind of sibling a sort on the ".1" number could slot between the two.
            var zones = new[] { Zone("102-1", va: 10), Zone("102", em: true, va: 64), Zone("101", va: 20) };

            var sections = LoadScheduleSectioner.Section(zones, new[] { "Entry" });

            var section = Assert.Single(sections);
            var numbers = section.Circuits.Select(c => c.CircuitNumber).ToList();
            Assert.Equal(numbers.IndexOf("102") + 1, numbers.IndexOf("102.1"));
            Assert.Equal(4, numbers.Count);
            Assert.Equal(94, section.Circuits.Sum(c => c.ApparentLoadVA));
        }

        [Fact]
        public void ByRoom_IgnoresSubRowsAlreadyInInput()
        {
            var expanded = LoadsEmergencySubZones.Expand(new[] { Zone("102", em: true) });

            var section = Assert.Single(LoadScheduleSectioner.Section(expanded, new[] { "Entry" }));

            Assert.Equal(new[] { "102", "102.1" }, section.Circuits.Select(c => c.CircuitNumber));
        }

        [Fact]
        public void Excel_SubRow_ZoneDescriptionDimmingFixtures_RestEmpty()
        {
            var rows = LoadsEmergencySubZones.Expand(new[] { Zone("102", em: true) });
            var ws = new XLWorkbook(new MemoryStream(LoadsWorkbookService.Render(rows, "Proj"))).Worksheet(1);

            Assert.Equal("102.1", ws.Cell(3, 1).GetString());
            Assert.Equal("EMERGENCY", ws.Cell(3, 2).GetString());
            Assert.Equal("EM", ws.Cell(3, 3).GetString());
            Assert.Equal("RA", ws.Cell(3, 4).GetString());
            for (int col = 5; col <= 7; col++)   // Qty (not the point count), Supply, Watts
                Assert.True(ws.Cell(3, col).IsEmpty(), $"column {col} should be empty");
            Assert.Equal(64d, ws.Cell(2, 7).GetDouble()); // the parent keeps its watts
        }
    }
}
