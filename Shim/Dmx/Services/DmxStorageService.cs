#nullable disable
using System;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using TurboSuite.Dmx.Persistence;
using TurboSuite.Shared.Services;
using TurboSuite.Shared.Storage;

namespace TurboSuite.Dmx.Services
{
    /// <summary>
    /// The TurboDMX module's own document-side ExtensibleStorage — the single home for the design-intent
    /// overlays (module settings, declared loops, physical clusters, control-system tags, and the later
    /// solve snapshot). Doc-singleton, stored on a <see cref="DataStorage"/> element like the other
    /// settings services (NOT the shared TurboSuite Settings dialog).
    ///
    /// SHAPE: the whole <see cref="DmxModuleState"/> bundle is serialized to
    /// one JSON document in the <c>StateJson</c> field, with a parallel <c>PayloadVersion</c> int for
    /// at-a-glance migration gating. Backing the nested overlays with JSON (rather than native ES
    /// array/map fields) keeps the ES field set fixed so Phases 1–3 grow the payload via PayloadVersion —
    /// no new schema GUID per shape change. The one exception that does NOT live here is the
    /// <c>Control Zone</c> instance parameter (native, on the tape) — this schema only references zones by
    /// their string value.
    ///
    /// Never change this schema's fields under its GUID — follow CLAUDE.md "ExtensibleStorage Schema
    /// Changes". Payload-shape growth bumps PayloadVersion; an incompatible payload change also bumps
    /// <c>StorageGeneration.Current</c>.
    /// </summary>
    public static class DmxStorageService
    {
        private static readonly Guid SchemaGuid = new("e5f6a7b8-c9d0-1234-efab-456789012abc");
        private const string SchemaName = "TurboSuiteDmxModule";
        private const string StateJsonField = "StateJson";
        private const string PayloadVersionField = "PayloadVersion";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            // Compact on disk; tolerant on read.
            WriteIndented = false,
            PropertyNameCaseInsensitive = true
        };

        private static Schema GetOrCreateSchema()
        {
            var schema = Schema.Lookup(SchemaGuid);
            if (schema != null) return schema;

            var builder = new SchemaBuilder(SchemaGuid);
            builder.SetSchemaName(SchemaName);
            builder.SetReadAccessLevel(AccessLevel.Public);
            builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.AddSimpleField(StateJsonField, typeof(string));
            builder.AddSimpleField(PayloadVersionField, typeof(int));
            return builder.Finish();
        }

        /// <summary>Reads the module state from the document. Returns a fresh default
        /// <see cref="DmxModuleState"/> when nothing is stored yet (or the payload can't be parsed).</summary>
        public static DmxModuleState Load(Document doc)
        {
            var schema = Schema.Lookup(SchemaGuid);
            if (schema == null) return new DmxModuleState();

            var storage = DataStorageHelper.FindDataStorage(doc, schema);
            if (storage == null) return new DmxModuleState();

            var entity = storage.GetEntity(schema);
            if (!entity.IsValid()) return new DmxModuleState();

            if (schema.GetField(StateJsonField) == null) return new DmxModuleState();
            string json = entity.Get<string>(StateJsonField);
            if (string.IsNullOrWhiteSpace(json)) return new DmxModuleState();

            try
            {
                return JsonSerializer.Deserialize<DmxModuleState>(json, JsonOptions) ?? new DmxModuleState();
            }
            catch (JsonException)
            {
                // Corrupt/forward-incompatible payload — start clean rather than crash the window.
                return new DmxModuleState();
            }
        }

        /// <summary>The store's id, or null when this project has none yet — for TurboDMX' session lease.</summary>
        public static ElementId FindStorageId(Document doc) => DataStorageHelper.FindStorageId(doc, SchemaGuid);

        /// <summary>Writes the module state to the document inside its own transaction.</summary>
        /// <returns>Saved, RolledBack (worksharing denial — report it), or Blocked (the guard already told the user).</returns>
        public static StorageSaveOutcome Save(Document doc, DmxModuleState state)
        {
            if (state == null) state = new DmxModuleState();
            var schema = GetOrCreateSchema();
            string json = JsonSerializer.Serialize(state, JsonOptions);

            return DataStorageHelper.SaveEntity(doc, schema, "TurboDMX data", "TurboDMX - Save Module State", entity =>
            {
                entity.Set(StateJsonField, json);
                entity.Set(PayloadVersionField, state.PayloadVersion);
            }, stored => StoredPayloadReadable(schema, stored));
        }

        /// <summary>Never overwrite a payload this build can't parse (plan §2e): <see cref="Load"/> showed it as a
        /// fresh empty state, so saving would replace the project's TurboDMX data with that empty state.</summary>
        private static bool StoredPayloadReadable(Schema schema, Entity stored)
        {
            if (schema.GetField(StateJsonField) == null) return true;
            string json = stored.Get<string>(StateJsonField);
            bool present = !string.IsNullOrWhiteSpace(json);
            bool parsed = false;
            if (present)
            {
                try { JsonSerializer.Deserialize<DmxModuleState>(json, JsonOptions); parsed = true; }
                catch (JsonException) { }
            }
            return PayloadGate.CanWrite(present, parsed);
        }
    }
}
