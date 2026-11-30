using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TurboSuite.Shared.Storage;

/// <summary>
/// Base for every DTO in a JSON-backed ExtensibleStorage payload (TurboDMX, TurboDALI, TurboName's CAD room
/// source). System.Text.Json ignores properties it doesn't know on read, and every save writes the whole
/// payload back, so without this an <b>older build silently deletes a field a newer build added</b> the first
/// time it saves. <see cref="ExtensionData"/> captures those unknown properties on read and writes them back
/// unchanged, on the object they came from.
///
/// <para>It only survives where the object itself round-trips. A save that <b>rebuilds</b> a DTO from view
/// state (rather than editing the loaded one) must carry the loaded object's <see cref="ExtensionData"/> across
/// — see <see cref="JsonExtensionCarry"/>. A preserved field whose meaning depends on a known field can still
/// go stale when an older build edits that known field; keep new fields independent (CLAUDE.md
/// "ExtensibleStorage Schema Changes").</para>
/// </summary>
public abstract class JsonExtensible
{
    /// <summary>Properties this build doesn't know, kept verbatim. Null when there are none.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

/// <summary>Carries <see cref="JsonExtensible.ExtensionData"/> from loaded DTOs onto rebuilt ones.</summary>
public static class JsonExtensionCarry
{
    /// <summary>Give each rebuilt item the unknown properties of the loaded item with the same key. Items
    /// with no match (new, or a blank key) keep none; a duplicated key carries from its first loaded match.
    /// Only use a key that is stable for the object's lifetime — an index or display order would attach one
    /// object's data to another after a reorder.</summary>
    public static void CarryByKey<T>(IEnumerable<T>? loaded, IEnumerable<T>? rebuilt, Func<T, string?> key)
        where T : JsonExtensible
    {
        if (loaded == null || rebuilt == null) return;

        var byKey = new Dictionary<string, Dictionary<string, JsonElement>>(StringComparer.Ordinal);
        foreach (var item in loaded.Where(i => i?.ExtensionData != null))
        {
            string? k = key(item);
            if (!string.IsNullOrEmpty(k) && !byKey.ContainsKey(k!)) byKey[k!] = item.ExtensionData!;
        }
        if (byKey.Count == 0) return;

        foreach (var item in rebuilt.Where(i => i != null && i.ExtensionData == null))
        {
            string? k = key(item);
            if (!string.IsNullOrEmpty(k) && byKey.TryGetValue(k!, out var extra)) item.ExtensionData = extra;
        }
    }
}
