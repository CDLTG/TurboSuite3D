#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using Autodesk.Revit.DB;
using Microsoft.Win32;
using TurboSuite.Abstractions;
using TurboSuite.Schedule.Models;
using TurboSuite.Shared.Helpers;

namespace TurboSuite.Schedule.Services
{
    /// <summary>
    /// Shim implementation of <see cref="IScheduleExporter"/>: a read-only export of the model's current
    /// schedule to <c>.xlsx</c>. The Save-As dialog and the file write run on the WPF thread; the collect runs
    /// on the API thread through the <see cref="IRevitWorkQueue"/>. Nothing is written to the model, so there
    /// is nothing to lease and no ExtensibleStorage — the target folder is remembered for the Revit session
    /// only.
    ///
    /// <para><c>doc.PathName</c>/<c>Title</c> are captured at construction (on the API thread, in
    /// <c>ScheduleCommand</c>) so the Save-As defaults need no Revit call on the UI thread.</para>
    /// </summary>
    public class ScheduleExportService : IScheduleExporter
    {
        // Last folder exported to, for the life of the Revit session.
        private static string _lastFolder;

        private readonly Document _doc;
        private readonly IRevitWorkQueue _workQueue;
        private readonly string _docPathName;
        private readonly string _docTitle;

        public ScheduleExportService(Document doc, IRevitWorkQueue workQueue)
        {
            _doc = doc;
            _workQueue = workQueue;
            _docPathName = doc.PathName ?? "";
            _docTitle = doc.Title ?? "Schedule";
        }

        public void Export(Action<string> onDone, Action<string> onError, Action onCancelled)
        {
            string path = PromptSaveAs();
            if (path == null) { onCancelled?.Invoke(); return; }
            if (File.Exists(path) && FileLockHelper.IsFileLocked(path)) { onError(LockMessage(path)); return; }

            _workQueue.Enqueue(
                () => (object)ScheduleTypeCollector.Collect(_doc),
                pagesObj =>
                {
                    if (pagesObj is not List<FixtureTypeSpec> pages) { onError("Export failed."); return; }
                    try
                    {
                        ScheduleWorkbookExport.Write(path, pages);
                        _lastFolder = Path.GetDirectoryName(path);
                        onDone(ScheduleWorkbookExport.Summary(pages, Path.GetFileName(path)));
                    }
                    catch (Exception ex) { onError(WriteError(ex, path)); }
                });
        }

        private string PromptSaveAs()
        {
            var dlg = new SaveFileDialog
            {
                Filter = "Excel Workbook|*.xlsx",
                Title = "Export fixture schedule",
                FileName = DefaultFileName(),
                AddExtension = true,
                DefaultExt = ".xlsx",
                OverwritePrompt = true,
            };
            var dir = ExistingDir(_lastFolder) ?? ExistingDir(SafeGetDirectory(_docPathName));
            if (dir != null) dlg.InitialDirectory = dir;
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }

        private string DefaultFileName()
        {
            var baseName = string.IsNullOrWhiteSpace(_docPathName)
                ? _docTitle
                : Path.GetFileNameWithoutExtension(_docPathName);
            if (string.IsNullOrWhiteSpace(baseName)) baseName = "Schedule";
            return $"{baseName}_Schedule_{DateTime.Now:yyyy-MM-dd}.xlsx";
        }

        private static string SafeGetDirectory(string pathName)
        {
            try { return string.IsNullOrWhiteSpace(pathName) ? null : Path.GetDirectoryName(pathName); }
            catch { return null; }
        }

        private static string ExistingDir(string dir) =>
            !string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir) ? dir : null;

        private static string LockMessage(string path) =>
            $"{Path.GetFileName(path)} is open in Excel (or by another user). Close it and try again.";

        private static string WriteError(Exception ex, string path) =>
            ex is IOException
                ? $"Couldn't write {Path.GetFileName(path)} — it may be open in Excel. Close it and try again."
                : $"Couldn't write the workbook: {ex.Message}";
    }
}
