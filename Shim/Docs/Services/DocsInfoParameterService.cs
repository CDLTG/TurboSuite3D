using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using TurboSuite.Docs.Models;
using TurboSuite.Shared.Services;

namespace TurboSuite.Docs.Services;

/// <summary>
/// Reads and writes TurboDocs' eight Docs Information shared parameters, stored on the model's Project
/// Information element (see <see cref="DocsInfoFields"/>). All eight are editable; the Company fields
/// take their defaults from the template and are written only when the designer changes them.
///
/// <see cref="Write"/> runs from WPF handlers inside TurboDocs' modal <c>ShowDialog()</c>, which is
/// still API context (TurboSpike-confirmed, Revit 2026): the lease, transaction and commit all
/// succeed there, and the command's <c>Result.Succeeded</c> keeps the write.
/// </summary>
public static class DocsInfoParameterService
{
    public static DocsInfoFields Read(Document doc)
    {
        var fields = new DocsInfoFields();
        ProjectInfo? pi = doc.ProjectInformation;

        foreach (var field in DocsInfoFields.All)
        {
            Parameter? p = pi?.LookupParameter(DocsInfoFields.ParameterName(field));
            bool usable = p != null && p.StorageType == StorageType.String && !p.IsReadOnly;
            fields[field] = new DocsInfoValue(usable ? p!.AsString() : null, usable);
        }
        return fields;
    }

    /// <summary>
    /// Writes <paramref name="changes"/> in one transaction, after borrowing the Project Information
    /// element (our model's only; linked models are untouched). Nothing is written unless the lease is
    /// granted, and a rolled-back commit is reported, never treated as saved.
    /// </summary>
    public static DocsInfoSaveOutcome Write(Document doc, IReadOnlyList<DocsInfoChange> changes)
    {
        if (changes.Count == 0) return DocsInfoSaveOutcome.NothingToSave;

        ProjectInfo? pi = doc.ProjectInformation;
        if (pi == null) return DocsInfoSaveOutcome.Blocked("this model has no Project Information element.");

        var lease = WorksharingLease.Acquire(doc, new[] { pi.Id }, "Project Information");
        if (!lease.IsGranted) return DocsInfoSaveOutcome.Blocked(lease.DenialMessage);

        try
        {
            using var tx = new Transaction(doc, "TurboDocs: Docs Information");
            tx.Start();
            foreach (var change in changes)
            {
                Parameter? p = pi.LookupParameter(DocsInfoFields.ParameterName(change.Field));
                if (p == null || p.IsReadOnly || p.StorageType != StorageType.String) continue;
                p.Set(change.Value);
            }

            return CommitGuard.TryCommit(tx)
                ? DocsInfoSaveOutcome.Saved
                : DocsInfoSaveOutcome.RolledBack("Revit rolled back the change.");
        }
        catch (Exception ex)
        {
            return DocsInfoSaveOutcome.RolledBack(ex.Message);
        }
    }
}
