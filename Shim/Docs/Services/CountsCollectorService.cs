using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TurboSuite.Docs.Models;
using TurboSuite.Shared.Constants;
using TurboSuite.Shared.Helpers;

namespace TurboSuite.Docs.Services;

public static class CountsCollectorService
{
    private static readonly BuiltInCategory[] Categories =
    [
        BuiltInCategory.OST_LightingFixtures,
        BuiltInCategory.OST_LightingDevices,
        BuiltInCategory.OST_ElectricalFixtures,
    ];

    public static List<CountsFixtureModel> Collect(Document doc)
    {
        // Key: Type Mark → aggregated data
        // Keyed by Type Mark identity (TypeMarkText: "A1" / "a1 " are one type). Every raw spelling is kept so
        // the row can show the group's most common one at the end.
        var byTypeMark = new Dictionary<string, CountsFixtureModel>(TypeMarkText.Comparer);
        var spellingsByModel = new Dictionary<CountsFixtureModel, List<string>>();
        var seenSymbols = new HashSet<ElementId>();

        foreach (var category in Categories)
        {
            var instances = new FilteredElementCollector(doc)
                .OfCategory(category)
                .OfClass(typeof(FamilyInstance))
                .Cast<FamilyInstance>();

            foreach (var fi in instances)
            {
                var symbol = fi.Symbol;
                if (symbol == null) continue;

                var tmParam = symbol.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_MARK);
                string typeMark = (tmParam is { HasValue: true }) ? tmParam.AsString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(typeMark)) continue;

                if (!byTypeMark.TryGetValue(typeMark, out var model))
                {
                    model = new CountsFixtureModel { TypeMark = typeMark.Trim() };
                    byTypeMark[typeMark] = model;
                    spellingsByModel[model] = new List<string>();
                }
                spellingsByModel[model].Add(typeMark);

                // Count every instance
                model.Count++;

                // Sum Linear Length from instances. Bucket per-instance rounded inches for
                // Catalog NumberX length token expansion (zero-length instances skipped).
                var llParam = fi.LookupParameter(ParameterNames.LinearLength);
                if (llParam is { HasValue: true, StorageType: StorageType.Double })
                {
                    double llFeet = llParam.AsDouble();
                    model.LinearLength += llFeet;
                    int inches = (int)Math.Round(llFeet * 12.0);
                    if (inches > 0)
                    {
                        model.LinearLengthBuckets.TryGetValue(inches, out var n);
                        model.LinearLengthBuckets[inches] = n + 1;
                    }
                }

                // Read type-level parameters once per symbol
                if (!seenSymbols.Add(symbol.Id)) continue;

                var mfrParam = symbol.get_Parameter(BuiltInParameter.ALL_MODEL_MANUFACTURER);
                if (mfrParam is { HasValue: true })
                    model.Manufacturer = mfrParam.AsString() ?? string.Empty;

                for (int c = 0; c < 6; c++)
                {
                    var catParam = symbol.LookupParameter($"Catalog Number{c + 1}");
                    if (catParam is { HasValue: true })
                        model.CatalogNumbers[c] = catParam.AsString()?.Trim() ?? string.Empty;

                    var qtyParam = symbol.LookupParameter($"Catalog Qty{c + 1}");
                    if (qtyParam is { HasValue: true })
                        model.CatalogQtys[c] = qtyParam.AsString()?.Trim() ?? string.Empty;
                }

                for (int n = 0; n < 6; n++)
                {
                    var noteParam = symbol.LookupParameter($"Schedule Notes{n + 1}");
                    if (noteParam is { HasValue: true })
                        model.Notes[n] = noteParam.AsString()?.Trim() ?? string.Empty;
                }
            }
        }

        foreach (var kv in spellingsByModel)
            kv.Key.TypeMark = TypeMarkText.DisplaySpelling(kv.Value);

        var result = byTypeMark.Values.ToList();
        result.Sort((a, b) => string.Compare(a.TypeMark, b.TypeMark, StringComparison.OrdinalIgnoreCase));
        return result;
    }
}
