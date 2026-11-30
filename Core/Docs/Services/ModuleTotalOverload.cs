#nullable disable
using System.Globalization;
using System.Linq;
using TurboSuite.Zones.Models;

namespace TurboSuite.Docs.Services;

/// <summary>
/// The Panel Schedule's module-header suffix for a module over its <b>total</b> amp limit. A slot overload
/// already shows as a red row; a module over only its total had no flag on the issued document. Reads the
/// allocator's <see cref="ModuleResult.Overloads"/>, never re-judging amps.
/// </summary>
public static class ModuleTotalOverload
{
    /// <summary><c> — exceeds 20 A module total (37.0 A)</c>, or null when the module isn't over its total.</summary>
    public static string Describe(ModuleResult module)
    {
        var total = Find(module);
        return total == null
            ? null
            : string.Format(CultureInfo.InvariantCulture, " — exceeds {0:0.#} A module total ({1:0.0} A)",
                total.Limit, total.Amps);
    }

    /// <summary>The narrow form, when <see cref="Describe"/> would collide with the header's watts label.</summary>
    public static string DescribeShort(ModuleResult module)
    {
        var total = Find(module);
        return total == null
            ? null
            : string.Format(CultureInfo.InvariantCulture, " — over {0:0.#} A total", total.Limit);
    }

    private static ModuleOverload Find(ModuleResult module)
        => module?.Overloads?.FirstOrDefault(o => o.Kind == OverloadKind.Total);
}
