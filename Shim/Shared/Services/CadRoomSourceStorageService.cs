using System;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using TurboSuite.Shared.Models;
using TurboSuite.Shared.Storage;

namespace TurboSuite.Shared.Services;

/// <summary>
/// Reads/writes <see cref="CadRoomSourceSettings"/> (TurboName CAD layer/block configuration) to
/// ExtensibleStorage in the project document.
///
/// SHAPE: the whole settings object is serialized to ONE JSON string field (plus a version int), exactly
/// like <c>DmxStorageService</c> — no native ES array fields. Payload-shape changes bump
/// <see cref="PayloadVersion"/> instead of the schema GUID.
///
/// NOTE (persistence gotcha): the command that saves these settings (TurboName) must return
/// <c>Result.Succeeded</c> — Revit DISCARDS a command's committed changes when it returns Cancelled/Failed,
/// which silently rolls back the saved DataStorage. See <c>NameCommand</c>.
///
/// Never change this schema's fields under its GUID — follow CLAUDE.md "ExtensibleStorage Schema
/// Changes". An incompatible payload change also bumps <c>StorageGeneration.Current</c>.
/// </summary>
public static class CadRoomSourceStorageService
{
    // Unique schema name (prior V3–V5 all reused "TurboSuiteCadRoomSource"; never reuse a name across GUIDs).
    private static readonly Guid SchemaGuid = new("f1e2d3c4-b5a6-4789-9abc-de0123456789");
    private const string SchemaName = "TurboSuiteCadRoomSourceV6";
    private const string StateJsonField = "StateJson";
    private const string PayloadVersionField = "PayloadVersion";
    private const int PayloadVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
    {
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

    public static CadRoomSourceSettings? Load(Document doc)
    {
        var schema = Schema.Lookup(SchemaGuid);
        if (schema == null) return null;

        var storage = DataStorageHelper.FindDataStorage(doc, schema);
        if (storage == null) return null;

        var entity = storage.GetEntity(schema);
        if (!entity.IsValid()) return null;

        if (schema.GetField(StateJsonField) == null) return null;
        string json = entity.Get<string>(StateJsonField);
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            return JsonSerializer.Deserialize<CadRoomSourceSettings>(json, JsonOptions);
        }
        catch (JsonException)
        {
            // Corrupt/forward-incompatible payload — start clean rather than crash.
            return null;
        }
    }

    /// <summary>The store's id, or null when this project has none yet — for TurboName's session lease.</summary>
    public static ElementId FindStorageId(Document doc) => DataStorageHelper.FindStorageId(doc, SchemaGuid);

    /// <returns>Saved, RolledBack (worksharing denial — report it), or Blocked (the guard already told the user).</returns>
    public static StorageSaveOutcome Save(Document doc, CadRoomSourceSettings settings)
    {
        if (settings == null) settings = CadRoomSourceSettings.CreateDefaults();
        var schema = GetOrCreateSchema();
        string json = JsonSerializer.Serialize(settings, JsonOptions);

        return DataStorageHelper.SaveEntity(doc, schema, "TurboName layer roles", "TurboSuite - Save CAD Room Source Settings", entity =>
        {
            entity.Set(StateJsonField, json);
            entity.Set(PayloadVersionField, PayloadVersion);
        }, stored => StoredPayloadReadable(schema, stored));
    }

    /// <summary>Never overwrite a payload this build can't parse (plan §2e) — <see cref="Load"/> would have
    /// shown it as empty, so saving would replace it with defaults.</summary>
    private static bool StoredPayloadReadable(Schema schema, Entity stored)
    {
        if (schema.GetField(StateJsonField) == null) return true;
        string json = stored.Get<string>(StateJsonField);
        bool present = !string.IsNullOrWhiteSpace(json);
        bool parsed = false;
        if (present)
        {
            try { JsonSerializer.Deserialize<CadRoomSourceSettings>(json, JsonOptions); parsed = true; }
            catch (JsonException) { }
        }
        return PayloadGate.CanWrite(present, parsed);
    }
}
