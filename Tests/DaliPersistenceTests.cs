using System.Collections.Generic;
using System.Text.Json;
using TurboSuite.Dali.Persistence;
using Xunit;

namespace TurboSuite.Tests.Dali
{
    /// <summary>
    /// Round-trip oracles for the DALI ExtensibleStorage payload shape. The actual ES read/write lives in
    /// the Revit-coupled <c>DaliStorageService</c> (manual-tested, like DMX); what is at risk in pure land
    /// is the DTO's JSON serializability and the tolerant-read contract the service relies on, so those are
    /// pinned here against the same serializer options the service uses.
    /// </summary>
    public class DaliPersistenceTests
    {
        // Mirrors DaliStorageService.JsonOptions (compact write, case-insensitive read).
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNameCaseInsensitive = true
        };

        private static DaliModuleState RoundTrip(DaliModuleState state) =>
            JsonSerializer.Deserialize<DaliModuleState>(JsonSerializer.Serialize(state, Options), Options)!;

        [Fact]
        public void FreshStateHasSensibleDefaults()
        {
            var state = new DaliModuleState();
            Assert.Equal(2, state.PayloadVersion);   // v2: DaliLoopDto.AssignedLocation
            Assert.Empty(state.Loops);
        }

        [Fact]
        public void DeclaredLoopsRoundTripIntact()
        {
            var state = new DaliModuleState
            {
                PayloadVersion = 1,
                Loops = new List<DaliLoopDto>
                {
                    new DaliLoopDto { LoopId = "l1", Name = "North", Order = 1, AssignedLocation = 4,
                                      ZoneValues = new List<string> { "Kitchen", "Hall" } },
                    new DaliLoopDto { LoopId = "l2", Name = "South", Order = 2,
                                      ZoneValues = new List<string> { "Bath" } },
                }
            };

            var back = RoundTrip(state);

            Assert.Equal(2, back.Loops.Count);
            Assert.Equal("North", back.Loops[0].Name);
            Assert.Equal("l1", back.Loops[0].LoopId);
            Assert.Equal(1, back.Loops[0].Order);
            Assert.Equal(4, back.Loops[0].AssignedLocation);
            Assert.Equal(new[] { "Kitchen", "Hall" }, back.Loops[0].ZoneValues);
            Assert.Equal("South", back.Loops[1].Name);
            Assert.Equal(0, back.Loops[1].AssignedLocation);   // never assigned ⇒ unassigned
            Assert.Equal(new[] { "Bath" }, back.Loops[1].ZoneValues);
        }

        [Fact]
        public void V1Payload_DefaultsAssignedLocationToUnassigned()
        {
            // A loop persisted before the AssignedLocation field carries none; it must read as 0 (unassigned),
            // so an older job's loops are ordered-but-warned rather than mis-placed into ZONE 0.
            const string json =
                "{\"payloadVersion\":1,\"loops\":[{\"loopId\":\"x\",\"name\":\"L\",\"order\":1," +
                "\"zoneValues\":[\"Z\"]}]}";

            var state = JsonSerializer.Deserialize<DaliModuleState>(json, Options)!;

            Assert.Equal(0, Assert.Single(state.Loops).AssignedLocation);
        }

        [Fact]
        public void ReadIsCaseInsensitiveOnPropertyNames()
        {
            // A hand-shaped payload with camelCase keys must still bind (the service reads tolerant).
            const string json =
                "{\"payloadVersion\":1,\"loops\":[{\"loopId\":\"x\",\"name\":\"L\",\"order\":3," +
                "\"zoneValues\":[\"Z\"]}]}";

            var state = JsonSerializer.Deserialize<DaliModuleState>(json, Options)!;

            var loop = Assert.Single(state.Loops);
            Assert.Equal("L", loop.Name);
            Assert.Equal(3, loop.Order);
            Assert.Equal(new[] { "Z" }, loop.ZoneValues);
        }

        [Fact]
        public void UnknownFieldsFromAFuturePayloadAreIgnored()
        {
            // Forward tolerance: a newer build's extra field must not break an older reader.
            const string json =
                "{\"payloadVersion\":2,\"loops\":[],\"somethingNew\":{\"a\":1},\"futureFlag\":true}";

            var state = JsonSerializer.Deserialize<DaliModuleState>(json, Options)!;

            Assert.Equal(2, state.PayloadVersion);
            Assert.Empty(state.Loops);
        }

        // ── v4: the addressing lock baseline, unit-anchored (TurboDALI) ──────────────────────────────────

        [Fact]
        public void V4Snapshot_RoundTripsIntact()
        {
            var state = new DaliModuleState
            {
                PayloadVersion = 4,
                Loops = new List<DaliLoopDto>
                {
                    new DaliLoopDto { LoopId = "l1", Name = "Kitchen", Order = 1, AssignedLocation = 3,
                                      ZoneValues = new List<string> { "Kitchen" } },
                },
                Snapshot = new DaliSnapshotDto
                {
                    NumberingState = "Locked",
                    Loops = new List<DaliSnapshotLoopDto>
                    {
                        new DaliSnapshotLoopDto { LoopId = "l1", LoopNumber = 1 },
                    },
                    Units = new List<DaliSnapshotUnitDto>
                    {
                        new DaliSnapshotUnitDto { UnitKey = "ckt-uid#1", LoopId = "l1",
                                                  LoopNumber = 1, LoadNumber = 2, Zone = "Kitchen" },
                    },
                },
            };

            var back = RoundTrip(state);

            Assert.Equal(4, back.PayloadVersion);
            Assert.NotNull(back.Snapshot);
            Assert.Equal("Locked", back.Snapshot!.NumberingState);
            var loop = Assert.Single(back.Snapshot.Loops);
            Assert.Equal("l1", loop.LoopId);
            Assert.Equal(1, loop.LoopNumber);
            var unit = Assert.Single(back.Snapshot.Units);
            Assert.Equal("ckt-uid#1", unit.UnitKey);
            Assert.Equal(2, unit.LoadNumber);
            Assert.Equal("Kitchen", unit.Zone);
        }

        [Fact]
        public void DiscardStaleSnapshot_DropsPreV4Baseline_ButKeepsLoops()
        {
            // A v3 (circuit-anchored) lock baseline can't be pinned under the unit grain, so it is dropped on
            // load — the declared loops survive and the job reverts to Unlocked for a re-lock.
            var state = new DaliModuleState
            {
                PayloadVersion = 3,
                Loops = new List<DaliLoopDto>
                {
                    new DaliLoopDto { LoopId = "l1", Name = "Kitchen", ZoneValues = new List<string> { "Kitchen" } },
                },
                Snapshot = new DaliSnapshotDto { NumberingState = "Locked" },
            };

            DaliPayload.DiscardStaleSnapshot(state);

            Assert.Null(state.Snapshot);                 // stale lock dropped
            Assert.Single(state.Loops);                  // loops preserved
        }

        [Fact]
        public void DiscardStaleSnapshot_KeepsCurrentVersionBaseline()
        {
            var state = new DaliModuleState
            {
                PayloadVersion = DaliPayload.CurrentVersion,
                Snapshot = new DaliSnapshotDto { NumberingState = "Locked" },
            };

            DaliPayload.DiscardStaleSnapshot(state);

            Assert.NotNull(state.Snapshot);              // current-grain baseline kept
        }

        [Fact]
        public void DiscardStaleSnapshot_KeepsANewerVersionBaseline()
        {
            // A future PayloadVersion bump must not make every unit-keyed lock look stale: the discard is
            // pinned to the v4 re-anchor, not to whatever CurrentVersion is.
            var state = new DaliModuleState
            {
                PayloadVersion = DaliPayload.CurrentVersion + 1,
                Snapshot = new DaliSnapshotDto { NumberingState = "Locked" },
            };

            DaliPayload.DiscardStaleSnapshot(state);

            Assert.NotNull(state.Snapshot);
        }

        [Theory]
        // loaded, authored, hasSnapshot → written
        [InlineData(2, 2, false, 2)]   // unlocked job stays at what the tab authors
        [InlineData(2, 2, true, 4)]    // a lock lifts it to Current
        [InlineData(3, 2, false, 3)]   // a pre-v4 payload (snapshot already discarded) isn't lowered
        [InlineData(6, 2, true, 6)]    // a newer build's payload keeps its version through an older save
        [InlineData(6, 2, false, 6)]
        public void VersionForSave_NeverWritesBelowWhatWasLoaded(int loaded, int authored, bool hasSnapshot, int expected)
        {
            Assert.Equal(expected, DaliPayload.VersionForSave(loaded, authored, hasSnapshot));
        }

        [Fact]
        public void OlderBuildSave_KeepsANewerBuildsLockAndFields()
        {
            // The downgrade-then-discard path: a newer build (v5) saved a locked job; an older (v4) build loads
            // it, the tab rebuilds the loops, and it saves. The newer build must still see its lock and the
            // per-loop field it added. Mirrors DaliLoopStore.Save's steps.
            int newer = DaliPayload.CurrentVersion + 1;
            string stored =
                "{\"PayloadVersion\":" + newer + "," +
                "\"Loops\":[{\"LoopId\":\"a\",\"Name\":\"Kitchen\",\"FutureLoop\":\"keep\"}]," +
                "\"Snapshot\":{\"NumberingState\":\"Locked\",\"Units\":[{\"UnitKey\":\"u#1\",\"LoadNumber\":3}]}}";

            // Older build: load, rebuild loops from the tab (no unknown fields), save.
            var current = JsonSerializer.Deserialize<DaliModuleState>(stored, Options)!;
            DaliPayload.DiscardStaleSnapshot(current);
            var fromTab = new DaliModuleState
            {
                PayloadVersion = 2,
                Loops = new List<DaliLoopDto> { new DaliLoopDto { LoopId = "a", Name = "Kitchen (renamed)" } },
            };
            TurboSuite.Shared.Storage.JsonExtensionCarry.CarryByKey(current.Loops, fromTab.Loops, l => l.LoopId);
            current.Loops = fromTab.Loops;
            current.PayloadVersion = DaliPayload.VersionForSave(current.PayloadVersion, fromTab.PayloadVersion, current.Snapshot != null);
            string written = JsonSerializer.Serialize(current, Options);

            // Newer build reloads.
            var back = JsonSerializer.Deserialize<DaliModuleState>(written, Options)!;
            DaliPayload.DiscardStaleSnapshot(back);

            Assert.Equal(newer, back.PayloadVersion);
            Assert.NotNull(back.Snapshot);
            Assert.Equal("Locked", back.Snapshot!.NumberingState);
            Assert.Equal(3, Assert.Single(back.Snapshot.Units).LoadNumber);
            var loop = Assert.Single(back.Loops);
            Assert.Equal("Kitchen (renamed)", loop.Name);                       // the older build's edit landed
            Assert.Equal("keep", loop.ExtensionData!["FutureLoop"].GetString()); // and the newer field survived
        }

        [Fact]
        public void V2Payload_HasNullSnapshot()
        {
            // A pre-TurboDALI payload carries no snapshot ⇒ null = Unlocked/unaddressed, the safe default.
            const string json =
                "{\"payloadVersion\":2,\"loops\":[{\"loopId\":\"x\",\"name\":\"L\",\"order\":1," +
                "\"zoneValues\":[\"Z\"],\"assignedLocation\":4}]}";

            var state = JsonSerializer.Deserialize<DaliModuleState>(json, Options)!;

            Assert.Null(state.Snapshot);
            Assert.Equal(4, Assert.Single(state.Loops).AssignedLocation);
        }

        [Fact]
        public void V3Payload_DegradesCleanlyForAReaderThatIgnoresTheSnapshot()
        {
            // An old v2 reader seeing a v3 payload must still get its loops intact — the snapshot field it
            // doesn't consume is simply ignored, never corrupting the loops it does need. We characterize this
            // with tolerant read (unknown/unused fields dropped, loops preserved).
            const string json =
                "{\"payloadVersion\":3,\"loops\":[{\"loopId\":\"l1\",\"name\":\"Kitchen\",\"order\":1," +
                "\"zoneValues\":[\"Kitchen\"],\"assignedLocation\":3}]," +
                "\"snapshot\":{\"numberingState\":\"Locked\"," +
                "\"loops\":[{\"loopId\":\"l1\",\"loopNumber\":1}]," +
                "\"circuits\":[{\"circuitKey\":\"u-1\",\"loopId\":\"l1\",\"loopNumber\":1," +
                "\"loadNumber\":2,\"zone\":\"Kitchen\"}]}}";

            var state = JsonSerializer.Deserialize<DaliModuleState>(json, Options)!;

            var loop = Assert.Single(state.Loops);
            Assert.Equal("Kitchen", loop.Name);
            Assert.Equal(3, loop.AssignedLocation);
            Assert.Equal(new[] { "Kitchen" }, loop.ZoneValues);
        }
    }
}
