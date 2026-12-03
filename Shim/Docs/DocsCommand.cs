using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Interop;
using TurboSuite.Docs.Models;
using TurboSuite.Docs.Services;
using TurboSuite.Docs.ViewModels;
using TurboSuite.Docs.Views;
using TurboSuite.Shared.Constants;
using TurboSuite.Shared.Services;
using TurboSuite.Zones.Models;

namespace TurboSuite.Docs;

/// <summary>
/// TurboDocs — opens the tabbed document-generation window (fixture schedule, cut sheets,
/// control BOM, load/panel schedules, cover/notes). Writes PDFs to user-chosen paths. Its only
/// model write is the eight Docs Information parameters on Project Information, saved from the
/// modal window via <see cref="DocsInfoParameterService"/>; returning
/// <c>Result.Succeeded</c> after the window closes is what keeps that write.
/// </summary>
[Transaction(TransactionMode.Manual)]
public class DocsCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
        UIDocument uidoc = commandData.Application.ActiveUIDocument;
        Document? doc = uidoc?.Document;

        if (doc == null)
        {
            TaskDialog.Show("TurboDocs", "No active document.");
            return Result.Failed;
        }

        // Collect cut sheet fixture data
        var symbolIds = new HashSet<ElementId>();
        var cutSheetFixtures = new List<FixtureSpecModel>();

        var instances = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_LightingFixtures)
            .OfClass(typeof(FamilyInstance))
            .Cast<FamilyInstance>();

        foreach (var fi in instances)
        {
            var symbol = fi.Symbol;
            if (symbol == null || !symbolIds.Add(symbol.Id)) continue;

            var tmParam = symbol.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_MARK);
            string typeMark = (tmParam is { HasValue: true }) ? tmParam.AsString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(typeMark)) continue;

            var urlParam = symbol.LookupParameter(ParameterNames.DataSheetUrl);
            string url = (urlParam is { HasValue: true }) ? urlParam.AsString() ?? "" : "";

            var catParts = new List<string>();
            for (int c = 1; c <= 6; c++)
            {
                var catParam = symbol.LookupParameter($"Catalog Number{c}");
                string val = (catParam is { HasValue: true }) ? catParam.AsString() ?? "" : "";
                if (!string.IsNullOrWhiteSpace(val)) catParts.Add(val.Trim());
            }
            string catalogNumber = string.Join(" | ", catParts);

            cutSheetFixtures.Add(new FixtureSpecModel
            {
                TypeMark = typeMark,
                FamilyName = symbol.FamilyName,
                DataSheetUrl = url,
                CatalogNumber = catalogNumber,
                SymbolId = symbol.Id
            });
        }

        cutSheetFixtures.Sort((a, b) => string.Compare(a.TypeMark, b.TypeMark, System.StringComparison.OrdinalIgnoreCase));

        // Collect schedule fixture data
        var scheduleFixtures = ScheduleCollectorService.Collect(doc);

        // Collect RPS (remote power supply) data
        var (rpsScheduleItems, rpsInstances, rpsCutSheetFixtures) = RPSCollectorService.Collect(doc);
        var rpsBreakdown = RPSCollectorService.CollectBreakdown(doc);

        // Collect load schedule circuit data + the project-wide Room Order (ordered names) that
        // drives the By-Room export. List position is the authoritative order (RoomOrderViewModel).
        var loadsCircuits = LoadsCollectorService.Collect(doc);
        var loadsRoomOrder = RoomOrderStorageService.Load(doc).Select(r => r.Name).ToList();

        // Collect panel schedule data
        PanelScheduleData? panelData = null;
        try { panelData = PanelScheduleCollectorService.Collect(doc); }
        catch { /* Panel data unavailable — tab will show empty state */ }

        // Collect counts (fixture quantities) data
        var countsFixtures = CountsCollectorService.Collect(doc);

        // Collect BOM data
        BomData? bomData = null;
        try { bomData = BomCollectorService.Collect(doc); }
        catch { /* BOM data unavailable — tab will show empty state */ }

        bool hasPanelData = panelData?.Allocation?.AllPanels.Count > 0;
        bool hasBomData = bomData?.Items.Count > 0;
        bool hasCountsData = countsFixtures.Count > 0;
        if (cutSheetFixtures.Count == 0 && scheduleFixtures.Count == 0 && rpsScheduleItems.Count == 0 && loadsCircuits.Count == 0 && !hasPanelData && !hasBomData && !hasCountsData)
        {
            TaskDialog.Show("TurboDocs", "No lighting fixture types found in the active document.");
            return Result.Cancelled;
        }

        // Collect notes from key schedules
        var generalNotes = NotesCollectorService.CollectGeneralNotes(doc);
        var controlNotes = NotesCollectorService.CollectControlNotes(doc);

        string projectName = doc.ProjectInformation?.Name ?? "Untitled Project";
        string projectNumber = doc.ProjectInformation?.Number ?? "";

        var docsInfo = DocsInfoParameterService.Read(doc);

        var viewModel = new DocsViewModel(cutSheetFixtures, rpsCutSheetFixtures, projectName, projectNumber,
            docsInfo, changes => DocsInfoParameterService.Write(doc, changes));
        viewModel.ScheduleVM.LoadFixtures(scheduleFixtures);
        viewModel.PowerSuppliesVM.LoadData(rpsScheduleItems, rpsInstances, rpsBreakdown);
        viewModel.LoadsVM.LoadCircuits(loadsCircuits, loadsRoomOrder);
        if (panelData != null)
            viewModel.PanelScheduleVM.LoadData(panelData);
        if (bomData != null)
            viewModel.BomVM.LoadData(bomData);
        viewModel.NotesVM.LoadNotes(generalNotes, controlNotes);
        viewModel.CountsVM.LoadData(countsFixtures);

        // Control Package cut sheets — BOM hardware keyed by part number (reuse the already-collected
        // bomData), plus placed keypad/repeater families keyed by Model. Defensive: a collection hiccup
        // must not sink the whole window.
        try
        {
            var (keypadModels, repeaterModels) = ControlDeviceModelCollector.Collect(doc);
            var controlRows = ControlCutSheetRowBuilder
                .Build(bomData?.Items ?? new List<BomLineItem>(), keypadModels, repeaterModels)
                .Select(r => new FixtureSpecModel
                {
                    TypeMark = r.Label,
                    FamilyName = r.Description,
                    DataSheetUrl = r.Url,
                    CatalogNumber = r.Key,
                })
                .ToList();
            viewModel.CutSheetsVM.LoadControlRows(controlRows);
        }
        catch { /* Control cut sheets unavailable — tab still works in Fixture mode */ }

        var window = new TurboDocsWindow { DataContext = viewModel };
        var helper = new WindowInteropHelper(window) { Owner = commandData.Application.MainWindowHandle };
        window.ShowDialog();

        if (viewModel.CloseOutcome is { IsFailure: true } failed)
            TaskDialog.Show("TurboDocs",
                "Docs Information was not saved to the model:\n" + failed.Message +
                "\n\nReopen TurboDocs to try again.");

        return Result.Succeeded;
        }
        catch (System.Exception ex)
        {
            TaskDialog.Show("TurboDocs Error", $"An unexpected error occurred:\n{ex.Message}");
            return Result.Failed;
        }
    }
}
