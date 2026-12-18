#nullable disable
using System;

namespace TurboSuite.Schedule.Services;

/// <summary>
/// VM-facing seam for the one-way Excel export (model → <c>.xlsx</c>), mirroring how
/// <c>ScheduleMainViewModel</c> already gets <c>IScheduleWriter</c> + <c>IRevitWorkQueue</c>. The shim
/// implementation (<c>ScheduleExportService</c>) owns the Save-As dialog, the file-lock check, collecting the
/// current model on the API thread, and the ClosedXML write (<see cref="ScheduleWorkbookExport"/>). It
/// never writes to the model.
/// </summary>
public interface IScheduleExporter
{
    /// <summary>
    /// Prompt for a target file and export the model's current schedule to it. Callbacks land on the WPF
    /// thread; exactly one fires. <paramref name="onDone"/> carries the status line;
    /// <paramref name="onCancelled"/> = the user dismissed the Save-As dialog.
    /// </summary>
    void Export(Action<string> onDone, Action<string> onError, Action onCancelled);
}
