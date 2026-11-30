#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using TurboSuite.Shared.Services;
using TurboSuite.Shared.Storage;
using TurboSuite.Zones.Models;

namespace TurboSuite.Zones.Services
{
    public static class ZonesPanelSettingsStorageService
    {
        // V4 (new GUID): added Orphan{Keys,Values}Field for the orphan-location → host-location pool
        // assignments (plan item 5). V3 added AllowRelayZeroTenPackingField. Those bumps predate the
        // carry-forward rules and stranded each prior store. Never change this schema's fields under its
        // GUID — follow CLAUDE.md "ExtensibleStorage Schema Changes". The per-panel string[] fields are
        // parallel by index, so a new per-panel attribute can't be a sibling array: use a self-keyed
        // sibling map, or a replacement GUID with a legacy reader and a StorageGeneration bump.
        private static readonly Guid SchemaGuid = new Guid("a7b3e9c1-2d4f-4b6a-9e8c-1f0d3a5b7c9e");
        private const string SchemaName = "TurboZonesPanelSettingsV4";
        private const string BrandField = "Brand";
        private const string UseDedicatedRelayModuleField = "UseDedicatedRelayModule";
        private const string AllowRelayZeroTenPackingField = "AllowRelayZeroTenPacking";
        private const string SpecialKeysField = "SpecialDeviceKeys";
        private const string SpecialValuesField = "SpecialDeviceValues";
        private const string PanelSizeKeysField = "PanelSizeKeys";
        private const string PanelSizeValuesField = "PanelSizeValues";
        private const string OrphanKeysField = "OrphanLocationKeys";
        private const string OrphanValuesField = "OrphanLocationValues";

        private static Schema GetOrCreateSchema()
        {
            var schema = Schema.Lookup(SchemaGuid);
            if (schema != null) return schema;

            var builder = new SchemaBuilder(SchemaGuid);
            builder.SetSchemaName(SchemaName);
            builder.SetReadAccessLevel(AccessLevel.Public);
            builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.AddSimpleField(BrandField, typeof(string));
            builder.AddSimpleField(UseDedicatedRelayModuleField, typeof(string));
            builder.AddSimpleField(AllowRelayZeroTenPackingField, typeof(string));
            builder.AddArrayField(SpecialKeysField, typeof(string));
            builder.AddArrayField(SpecialValuesField, typeof(string));
            builder.AddArrayField(PanelSizeKeysField, typeof(string));
            builder.AddArrayField(PanelSizeValuesField, typeof(string));
            builder.AddArrayField(OrphanKeysField, typeof(string));
            builder.AddArrayField(OrphanValuesField, typeof(string));
            return builder.Finish();
        }

        private static DataStorage FindDataStorage(Document doc, Schema schema)
            => DataStorageHelper.FindDataStorage(doc, schema);

        public static PanelSettings Load(Document doc)
        {
            var schema = Schema.Lookup(SchemaGuid);
            if (schema == null) return null;

            var storage = FindDataStorage(doc, schema);
            if (storage == null) return null;

            var entity = storage.GetEntity(schema);
            if (!entity.IsValid()) return null;

            return LoadFromEntity(entity, schema);
        }

        private static PanelSettings LoadFromEntity(Entity entity, Schema schema)
        {
            var settings = new PanelSettings
            {
                Brand = entity.Get<string>(BrandField),
                UseDedicatedRelayModule = string.Equals(entity.Get<string>(UseDedicatedRelayModuleField), "true", StringComparison.OrdinalIgnoreCase),
                AllowRelayZeroTenPacking = string.Equals(entity.Get<string>(AllowRelayZeroTenPackingField), "true", StringComparison.OrdinalIgnoreCase)
            };

            var keys = entity.Get<IList<string>>(SpecialKeysField);
            var values = entity.Get<IList<string>>(SpecialValuesField);
            if (keys != null && values != null)
            {
                for (int i = 0; i < Math.Min(keys.Count, values.Count); i++)
                    settings.SpecialDeviceSelections[keys[i]] = values[i];
            }

            var sizeKeys = entity.Get<IList<string>>(PanelSizeKeysField);
            var sizeValues = entity.Get<IList<string>>(PanelSizeValuesField);
            if (sizeKeys != null && sizeValues != null)
            {
                for (int i = 0; i < Math.Min(sizeKeys.Count, sizeValues.Count); i++)
                {
                    if (int.TryParse(sizeValues[i], out int size))
                        settings.PanelSizeOverrides[sizeKeys[i]] = size;
                }
            }

            var orphanKeys = entity.Get<IList<string>>(OrphanKeysField);
            var orphanValues = entity.Get<IList<string>>(OrphanValuesField);
            if (orphanKeys != null && orphanValues != null)
            {
                for (int i = 0; i < Math.Min(orphanKeys.Count, orphanValues.Count); i++)
                {
                    if (int.TryParse(orphanKeys[i], out int orphan) && int.TryParse(orphanValues[i], out int host))
                        settings.OrphanLocationAssignments[orphan] = host;
                }
            }

            return settings;
        }

        /// <summary>The store's id, or null when this project has none yet — for TurboZones' session lease.</summary>
        public static ElementId FindStorageId(Document doc) => DataStorageHelper.FindStorageId(doc, SchemaGuid);

        /// <returns>Saved, RolledBack (worksharing denial — report it), or Blocked (the guard already told the user).</returns>
        public static StorageSaveOutcome Save(Document doc, PanelSettings settings)
        {
            var schema = GetOrCreateSchema();

            return DataStorageHelper.SaveEntity(doc, schema, "TurboZones panel settings", "TurboZones - Save Panel Settings", entity =>
            {
                entity.Set(BrandField, settings.Brand ?? "Lutron");
                entity.Set(UseDedicatedRelayModuleField, settings.UseDedicatedRelayModule ? "true" : "false");
                entity.Set(AllowRelayZeroTenPackingField, settings.AllowRelayZeroTenPacking ? "true" : "false");
                entity.Set(SpecialKeysField, (IList<string>)settings.SpecialDeviceSelections.Keys.ToList());
                entity.Set(SpecialValuesField, (IList<string>)settings.SpecialDeviceSelections.Values.ToList());
                entity.Set(PanelSizeKeysField, (IList<string>)settings.PanelSizeOverrides.Keys.ToList());
                entity.Set(PanelSizeValuesField, (IList<string>)settings.PanelSizeOverrides.Values.Select(v => v.ToString()).ToList());
                entity.Set(OrphanKeysField, (IList<string>)settings.OrphanLocationAssignments.Keys.Select(k => k.ToString()).ToList());
                entity.Set(OrphanValuesField, (IList<string>)settings.OrphanLocationAssignments.Values.Select(v => v.ToString()).ToList());
            });
        }
    }
}
