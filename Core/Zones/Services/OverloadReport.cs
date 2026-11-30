#nullable disable
using System.Collections.Generic;
using TurboSuite.Zones.Models;

namespace TurboSuite.Zones.Services
{
    /// <summary>
    /// Every amp overload in an allocation, one line each, for the "generate anyway?" prompt before the
    /// Control BOM. Reads only the <see cref="ModuleResult.Overloads"/> the allocator wrote, so the prompt
    /// lists exactly what the tile and the Panel Schedule paint red.
    /// </summary>
    public static class OverloadReport
    {
        /// <summary>
        /// Lines like <c>1-A, Module #2 (LQSE-4A5-120-D): Slot 2 (ckt 5): 5.0 A &gt; 4.2 A</c>. Panels in
        /// <see cref="PanelAllocationResult.AllPanels"/> order, modules in panel order, slots ascending with the
        /// total last. <c>Module #N</c> is the module's 1-based position in the panel, exactly as the Panel
        /// Schedule numbers it (DALI modules take a position). DALI modules (<see cref="ModuleResult.OrderedBySubsystem"/>)
        /// are skipped: an over-cap DALI bus has its own BOM diagnostic. Returns every line; capping is the
        /// caller's job.
        /// </summary>
        public static IReadOnlyList<string> Build(PanelAllocationResult allocation)
        {
            var lines = new List<string>();
            if (allocation == null) return lines;

            foreach (var panel in allocation.AllPanels)
            {
                for (int i = 0; i < panel.Modules.Count; i++)
                {
                    var module = panel.Modules[i];
                    if (module.OrderedBySubsystem) continue;
                    foreach (var o in module.Overloads)
                        lines.Add($"{panel.PanelName}, Module #{i + 1} ({module.PartNumber}): {o.Describe()}");
                }
            }
            return lines;
        }
    }
}
