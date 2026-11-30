#nullable enable
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TurboSuite.Dali.Persistence;
using TurboSuite.Shared.Services;
using TurboSuite.Shared.Storage;

namespace TurboSuite.Dali.Services
{
    /// <summary>Shim-side <see cref="IDaliLoopStore"/> — persists the DALI declarations to the document's
    /// ExtensibleStorage via <see cref="DaliStorageService"/>. Called inside an <c>IRevitWorkQueue</c> work
    /// item, so the transaction runs on the Revit API thread.
    ///
    /// TurboDALI has <b>two</b> writers onto the one schema — the tab's loop auto-save and the window's
    /// numbering-lock — so both methods here <b>read-modify-write</b>: each loads the current persisted state,
    /// overwrites only its own field, and keeps the other's. Both run on the same single work queue, so the
    /// load/store pairs never interleave; the merge only has to survive ordering, which read-then-write does.
    ///
    /// <para><b>Worksharing:</b> the store is in TurboDALI's session lease (<see cref="DaliCommand"/>), so a
    /// rollback here is the rare implicit-borrow backstop — reported, never shown as saved.</para></summary>
    public sealed class DaliLoopStore : IDaliLoopStore
    {
        private readonly Document _doc;

        public DaliLoopStore(Document doc) => _doc = doc;

        /// <summary>Write the loops; preserve the persisted addressing Snapshot (the lock baseline).</summary>
        public void Save(DaliModuleState state)
        {
            var current = DaliStorageService.Load(_doc);
            if (state?.Loops != null)
            {
                // The tab rebuilds every loop from its rows; keep each loop's fields a newer build added.
                JsonExtensionCarry.CarryByKey(current.Loops, state.Loops, l => l.LoopId);
                current.Loops = state.Loops;
            }
            // Snapshot is left as loaded — the tab never authors it. Version rides up to Current once a lock
            // exists, and never drops below what was loaded.
            current.PayloadVersion = DaliPayload.VersionForSave(
                current.PayloadVersion, state?.PayloadVersion ?? current.PayloadVersion, current.Snapshot != null);
            ReportIfRolledBack(DaliStorageService.Save(_doc, current));
        }

        /// <summary>Write the numbering-lock baseline; preserve the persisted loops.</summary>
        public bool SaveSnapshot(DaliSnapshotDto? snapshot)
        {
            var current = DaliStorageService.Load(_doc);
            current.Snapshot = snapshot;
            current.PayloadVersion = DaliPayload.VersionForSave(current.PayloadVersion, DaliPayload.CurrentVersion, snapshot != null);
            return ReportIfRolledBack(DaliStorageService.Save(_doc, current));
        }

        /// <summary>Surface a rolled-back save (a Blocked one was already explained by the guard). True = saved.</summary>
        private static bool ReportIfRolledBack(StorageSaveOutcome outcome)
        {
            if (outcome == StorageSaveOutcome.RolledBack) TaskDialog.Show("TurboDALI", WorksharingMessages.RolledBack);
            return outcome == StorageSaveOutcome.Saved;
        }
    }
}
