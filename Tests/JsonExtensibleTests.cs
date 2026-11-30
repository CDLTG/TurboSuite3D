using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using TurboSuite.Dali.Persistence;
using TurboSuite.Dmx.Persistence;
using TurboSuite.Shared.Models;
using TurboSuite.Shared.Storage;
using Xunit;

namespace TurboSuite.Tests.Storage
{
    /// <summary>
    /// An older build must write back, unchanged, the JSON fields a newer build added — on the object they came
    /// from — instead of silently deleting them on its first save (<see cref="JsonExtensible"/>). Pinned against
    /// the serializer options all three JSON-backed stores use.
    /// </summary>
    public class JsonExtensibleTests
    {
        // Mirrors DmxStorageService / DaliStorageService / CadRoomSourceStorageService JsonOptions.
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNameCaseInsensitive = true
        };

        private static T RoundTrip<T>(string json) =>
            JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(JsonSerializer.Deserialize<T>(json, Options), Options), Options)!;

        private static string Extra(JsonExtensible dto, string key) =>
            dto.ExtensionData![key].GetString()!;

        [Fact]
        public void Dmx_UnknownFieldsSurviveOnEveryLevel()
        {
            const string json =
                "{\"PayloadVersion\":1,\"FutureRoot\":\"r\"," +
                "\"Settings\":{\"Profile\":\"Lutron\",\"FutureSetting\":\"s\"}," +
                "\"Loops\":[{\"LoopId\":\"0\",\"Name\":\"L\",\"FutureLoop\":\"l\"}]," +
                "\"Snapshot\":{\"NumberingState\":\"Locked\",\"Zones\":[{\"ZoneValue\":\"Z\",\"FutureZone\":\"z\"}]}}";

            var back = RoundTrip<DmxModuleState>(json);

            Assert.Equal("r", Extra(back, "FutureRoot"));
            Assert.Equal("s", Extra(back.Settings, "FutureSetting"));
            Assert.Equal("l", Extra(back.Loops.Single(), "FutureLoop"));
            Assert.Equal("z", Extra(back.Snapshot!.Zones.Single(), "FutureZone"));
            Assert.Equal("Lutron", back.Settings.Profile);   // known fields untouched
        }

        [Fact]
        public void Dali_UnknownFieldsSurviveOnEveryLevel()
        {
            const string json =
                "{\"PayloadVersion\":4,\"FutureRoot\":{\"nested\":[1,2]}," +
                "\"Loops\":[{\"LoopId\":\"a\",\"FutureLoop\":\"l\",\"ZoneSorts\":[{\"ZoneValue\":\"Z\",\"FutureSort\":\"s\"}]}]," +
                "\"Snapshot\":{\"NumberingState\":\"Locked\",\"Units\":[{\"UnitKey\":\"u#1\",\"FutureUnit\":\"u\"}]}}";

            var back = RoundTrip<DaliModuleState>(json);

            Assert.Equal("[1,2]", back.ExtensionData!["FutureRoot"].GetProperty("nested").GetRawText());
            Assert.Equal("l", Extra(back.Loops.Single(), "FutureLoop"));
            Assert.Equal("s", Extra(back.Loops.Single().ZoneSorts.Single(), "FutureSort"));
            Assert.Equal("u", Extra(back.Snapshot!.Units.Single(), "FutureUnit"));
        }

        [Fact]
        public void CadRoomSource_UnknownFieldSurvives()
        {
            var back = RoundTrip<CadRoomSourceSettings>("{\"Mode\":\"Text\",\"FutureSetting\":\"f\"}");

            Assert.Equal("f", Extra(back, "FutureSetting"));
            Assert.Equal("Text", back.Mode);
        }

        [Fact]
        public void NoUnknownFields_WritesNoExtraProperty()
        {
            var back = JsonSerializer.Deserialize<DaliModuleState>("{\"PayloadVersion\":4}", Options)!;

            Assert.Null(back.ExtensionData);
            Assert.DoesNotContain("ExtensionData", JsonSerializer.Serialize(back, Options));
        }

        // ── CarryByKey: a rebuilt DTO list keeps each loaded item's unknown fields ──

        private static DaliLoopDto Loop(string id, string? extra = null) => new DaliLoopDto
        {
            LoopId = id,
            ExtensionData = extra == null ? null : new Dictionary<string, JsonElement>
            {
                ["Future"] = JsonDocument.Parse($"\"{extra}\"").RootElement.Clone()
            }
        };

        [Fact]
        public void CarryByKey_MatchesByKeyNotPosition()
        {
            var loaded = new[] { Loop("a", "fromA"), Loop("b", "fromB") };
            var rebuilt = new[] { Loop("b"), Loop("a"), Loop("new") };   // reordered + one added

            JsonExtensionCarry.CarryByKey(loaded, rebuilt, l => l.LoopId);

            Assert.Equal("fromB", Extra(rebuilt[0], "Future"));
            Assert.Equal("fromA", Extra(rebuilt[1], "Future"));
            Assert.Null(rebuilt[2].ExtensionData);
        }

        [Fact]
        public void CarryByKey_SkipsBlankKeysAndKeepsExistingData()
        {
            var loaded = new[] { Loop("", "blank"), Loop("a", "loaded") };
            var rebuilt = new[] { Loop(""), Loop("a", "own") };

            JsonExtensionCarry.CarryByKey(loaded, rebuilt, l => l.LoopId);

            Assert.Null(rebuilt[0].ExtensionData);           // a blank key can't identify an object
            Assert.Equal("own", Extra(rebuilt[1], "Future")); // never overwrites what the rebuild set
        }

        [Fact]
        public void CarryByKey_NullListsAreANoOp()
        {
            JsonExtensionCarry.CarryByKey<DaliLoopDto>(null, new[] { Loop("a") }, l => l.LoopId);
            JsonExtensionCarry.CarryByKey(new[] { Loop("a", "x") }, null, l => l.LoopId);
        }
    }
}
