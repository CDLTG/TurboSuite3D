using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;
using TurboSuite.Docs.Models;
using TurboSuite.Docs.Services;
using TurboSuite.Shared.ViewModels;

namespace TurboSuite.Docs.ViewModels;

public class DocsViewModel : ViewModelBase
{
    private int _selectedTabIndex;
    private bool _isDocsInfoOpen;
    private string _statusText = string.Empty;
    private bool _isError;
    private string _logoFilePath = string.Empty;
    private string _companyAddress = string.Empty;
    private string _companyPhone = string.Empty;
    private string _companyEmail = string.Empty;
    private string _companyWebsite = string.Empty;
    private DateTime _headerDate = DateTime.Now;
    private bool _useLargeFormat;
    private string _coverBrandingVerticalPath = string.Empty;
    private string _coverBrandingHorizontalPath = string.Empty;
    private string _projectLocation = string.Empty;

    public string ProjectName { get; }
    public string ProjectNumber { get; }
    public CutSheetsViewModel CutSheetsVM { get; }
    public ScheduleViewModel ScheduleVM { get; }
    public PowerSuppliesViewModel PowerSuppliesVM { get; }
    public LoadsViewModel LoadsVM { get; }
    public PanelScheduleViewModel PanelScheduleVM { get; }
    public NotesViewModel NotesVM { get; }
    public BomViewModel BomVM { get; }
    public CountsViewModel CountsVM { get; }

    // Tab index of the Counts tab in TurboDocsWindow.xaml — gates the Counts-only footer
    // controls (the Legacy Counts button lives beside Generate, but only there).
    private const int CountsTabIndex = 7;

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            if (SetProperty(ref _selectedTabIndex, value))
                OnPropertyChanged(nameof(IsCountsTabActive));
        }
    }

    /// <summary>The Docs Information drawer is slid out over the tabs.</summary>
    public bool IsDocsInfoOpen
    {
        get => _isDocsInfoOpen;
        private set
        {
            if (SetProperty(ref _isDocsInfoOpen, value))
            {
                OnPropertyChanged(nameof(IsCountsTabActive));
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    // The Counts tab is the front tab (drawer closed). Shows the Legacy Counts footer button.
    public bool IsCountsTabActive => SelectedTabIndex == CountsTabIndex && !IsDocsInfoOpen;

    public string StatusText
    {
        get => _statusText;
        set
        {
            if (SetProperty(ref _statusText, value))
                IsError = value.StartsWith("Error:", StringComparison.OrdinalIgnoreCase);
        }
    }

    public bool IsError
    {
        get => _isError;
        set => SetProperty(ref _isError, value);
    }

    public string LogoFilePath
    {
        get => _logoFilePath;
        set { if (SetProperty(ref _logoFilePath, value)) BrandingEdited(DocsInfoField.Logo); }
    }

    public string CompanyAddress
    {
        get => _companyAddress;
        set => SetProperty(ref _companyAddress, value);
    }

    public string CompanyPhone
    {
        get => _companyPhone;
        set => SetProperty(ref _companyPhone, value);
    }

    public string CompanyEmail
    {
        get => _companyEmail;
        set => SetProperty(ref _companyEmail, value);
    }

    public string CompanyWebsite
    {
        get => _companyWebsite;
        set { if (SetProperty(ref _companyWebsite, value)) BrandingEdited(DocsInfoField.Website); }
    }

    public DateTime HeaderDate
    {
        get => _headerDate;
        set => SetProperty(ref _headerDate, value);
    }

    public bool UseLargeFormat
    {
        get => _useLargeFormat;
        set => SetProperty(ref _useLargeFormat, value);
    }

    public string CoverBrandingVerticalPath
    {
        get => _coverBrandingVerticalPath;
        set { if (SetProperty(ref _coverBrandingVerticalPath, value)) BrandingEdited(DocsInfoField.VerticalBanner); }
    }

    public string CoverBrandingHorizontalPath
    {
        get => _coverBrandingHorizontalPath;
        set { if (SetProperty(ref _coverBrandingHorizontalPath, value)) BrandingEdited(DocsInfoField.FooterBanner); }
    }

    public string ProjectLocation
    {
        get => _projectLocation;
        set => SetProperty(ref _projectLocation, value);
    }

    // ── Docs Information: what the documents print, stored as shared parameters on the model's
    // Project Information element. All eight fields are edited in the drawer and written back by
    // _writeDocsInfo. Project = Location (Name/Number are Revit's own, shown read-only); Company = the
    // firm's contact info + branding, whose defaults come from the template (a change here is an
    // intentional per-job override). The values feed the PDFs through the properties above.

    private readonly Func<IReadOnlyList<DocsInfoChange>, DocsInfoSaveOutcome>? _writeDocsInfo;
    private DocsInfoFields _loadedDocsInfo;
    // The value each status field (Website, Logo, banners) was last computed for (a share File.Exists can stall,
    // so file checks run only on drawer open and after Browse, never per keystroke).
    private readonly Dictionary<DocsInfoField, string> _statusCheckedFor = new();
    private string _logoStatus = string.Empty;
    private string _websiteStatus = string.Empty;
    private string _verticalBannerStatus = string.Empty;
    private string _footerBannerStatus = string.Empty;

    public bool IsLocationAvailable => _loadedDocsInfo[DocsInfoField.Location].IsPresent;
    public bool IsAddressAvailable => _loadedDocsInfo[DocsInfoField.Address].IsPresent;
    public bool IsPhoneAvailable => _loadedDocsInfo[DocsInfoField.Phone].IsPresent;
    public bool IsEmailAvailable => _loadedDocsInfo[DocsInfoField.Email].IsPresent;
    public bool IsLogoAvailable => _loadedDocsInfo[DocsInfoField.Logo].IsPresent;
    public bool IsWebsiteAvailable => _loadedDocsInfo[DocsInfoField.Website].IsPresent;
    public bool IsVerticalBannerAvailable => _loadedDocsInfo[DocsInfoField.VerticalBanner].IsPresent;
    public bool IsFooterBannerAvailable => _loadedDocsInfo[DocsInfoField.FooterBanner].IsPresent;

    // Parameter names, for the drawer's tooltips (the visible notes stay short so they fit one line).
    public string LocationParameterName => DocsInfoFields.ParameterName(DocsInfoField.Location);
    public string AddressParameterName => DocsInfoFields.ParameterName(DocsInfoField.Address);
    public string PhoneParameterName => DocsInfoFields.ParameterName(DocsInfoField.Phone);
    public string EmailParameterName => DocsInfoFields.ParameterName(DocsInfoField.Email);
    public string LogoParameterName => DocsInfoFields.ParameterName(DocsInfoField.Logo);
    public string WebsiteParameterName => DocsInfoFields.ParameterName(DocsInfoField.Website);
    public string VerticalBannerParameterName => DocsInfoFields.ParameterName(DocsInfoField.VerticalBanner);
    public string FooterBannerParameterName => DocsInfoFields.ParameterName(DocsInfoField.FooterBanner);

    /// <summary>Website / Logo / banner states: empty = OK, otherwise why the PDFs will go without it.
    /// File reachability is checked on drawer open and after Browse (a share File.Exists can stall).</summary>
    public string LogoStatus { get => _logoStatus; private set => SetProperty(ref _logoStatus, value); }
    public string WebsiteStatus { get => _websiteStatus; private set => SetProperty(ref _websiteStatus, value); }
    public string VerticalBannerStatus { get => _verticalBannerStatus; private set => SetProperty(ref _verticalBannerStatus, value); }
    public string FooterBannerStatus { get => _footerBannerStatus; private set => SetProperty(ref _footerBannerStatus, value); }

    /// <summary>The outcome of the write attempted as the window closed; the command reports a failure
    /// in a TaskDialog once the window is gone.</summary>
    public DocsInfoSaveOutcome? CloseOutcome { get; private set; }

    public RelayCommand GenerateCommand { get; }
    public RelayCommand LegacyCountsCommand { get; }
    public RelayCommand OpenDocsInfoCommand { get; }
    public RelayCommand CloseDocsInfoCommand { get; }
    public RelayCommand ToggleDocsInfoCommand { get; }
    public RelayCommand BrowseLogoCommand { get; }
    public RelayCommand BrowseVerticalBannerCommand { get; }
    public RelayCommand BrowseFooterBannerCommand { get; }

    public DocsViewModel(List<FixtureSpecModel> cutSheetFixtures, List<FixtureSpecModel> rpsCutSheetFixtures,
        string projectName, string projectNumber, DocsInfoFields docsInfo,
        Func<IReadOnlyList<DocsInfoChange>, DocsInfoSaveOutcome>? writeDocsInfo)
    {
        ProjectName = projectName;
        ProjectNumber = projectNumber;

        // Load shared settings (per-user page options; company info now comes from the model)
        var settings = DocsSettingsService.Load();
        _useLargeFormat = settings.ScheduleUseLargeFormat;
        _selectedTabIndex = settings.SelectedTabIndex;

        // Docs Information parameters, in display form (so an unedited value is never rewritten)
        _loadedDocsInfo = docsInfo.Normalized();
        _writeDocsInfo = writeDocsInfo;
        _projectLocation = _loadedDocsInfo[DocsInfoField.Location].Value;
        _companyAddress = _loadedDocsInfo[DocsInfoField.Address].Value;
        _companyPhone = _loadedDocsInfo[DocsInfoField.Phone].Value;
        _companyEmail = _loadedDocsInfo[DocsInfoField.Email].Value;
        _logoFilePath = _loadedDocsInfo[DocsInfoField.Logo].Value;
        _companyWebsite = _loadedDocsInfo[DocsInfoField.Website].Value;
        _coverBrandingVerticalPath = _loadedDocsInfo[DocsInfoField.VerticalBanner].Value;
        _coverBrandingHorizontalPath = _loadedDocsInfo[DocsInfoField.FooterBanner].Value;

        // Combine fixture + RPS cut sheets (fixtures first, then RPS)
        var allCutSheets = new List<FixtureSpecModel>(cutSheetFixtures);
        allCutSheets.AddRange(rpsCutSheetFixtures);

        CutSheetsVM = new CutSheetsViewModel(allCutSheets, projectName, this);
        ScheduleVM = new ScheduleViewModel(projectName, this);
        PowerSuppliesVM = new PowerSuppliesViewModel(projectName, this);
        LoadsVM = new LoadsViewModel(projectName, this);
        PanelScheduleVM = new PanelScheduleViewModel(projectName, this);
        NotesVM = new NotesViewModel(projectName, this);
        BomVM = new BomViewModel(projectName, this);
        CountsVM = new CountsViewModel(projectName, projectNumber, this);

        OpenDocsInfoCommand = new RelayCommand(OpenDocsInfo);
        CloseDocsInfoCommand = new RelayCommand(CloseDocsInfo);
        ToggleDocsInfoCommand = new RelayCommand(() =>
        {
            if (IsDocsInfoOpen) CloseDocsInfo();
            else OpenDocsInfo();
        });
        BrowseLogoCommand = new RelayCommand(
            () => BrowseImage(DocsInfoField.Logo, "Select Company Logo", p => LogoFilePath = p),
            () => IsLogoAvailable);
        BrowseVerticalBannerCommand = new RelayCommand(
            () => BrowseImage(DocsInfoField.VerticalBanner, "Select Cover Vertical Banner", p => CoverBrandingVerticalPath = p),
            () => IsVerticalBannerAvailable);
        BrowseFooterBannerCommand = new RelayCommand(
            () => BrowseImage(DocsInfoField.FooterBanner, "Select Cover Footer Banner", p => CoverBrandingHorizontalPath = p),
            () => IsFooterBannerAvailable);
        LegacyCountsCommand = new RelayCommand(
            () => CountsVM.LegacyCountsCommand.Execute(null),
            () => CountsVM.LegacyCountsCommand.CanExecute(null));

        // Forward status text from active tab VM
        CutSheetsVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CutSheetsViewModel.StatusText))
                StatusText = CutSheetsVM.StatusText;
        };
        ScheduleVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScheduleViewModel.StatusText))
                StatusText = ScheduleVM.StatusText;
        };
        LoadsVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LoadsViewModel.StatusText))
                StatusText = LoadsVM.StatusText;
        };
        PanelScheduleVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PanelScheduleViewModel.StatusText))
                StatusText = PanelScheduleVM.StatusText;
        };
        NotesVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NotesViewModel.StatusText))
                StatusText = NotesVM.StatusText;
        };
        BomVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BomViewModel.StatusText))
                StatusText = BomVM.StatusText;
        };
        PowerSuppliesVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PowerSuppliesViewModel.StatusText))
                StatusText = PowerSuppliesVM.StatusText;
        };
        CountsVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CountsViewModel.StatusText))
                StatusText = CountsVM.StatusText;
        };

        GenerateCommand = new RelayCommand(ExecuteGenerate, CanGenerate);

        // Re-evaluate CanGenerate when tab changes or generating state changes
        CutSheetsVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CutSheetsViewModel.IsGenerating))
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        };
        ScheduleVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ScheduleViewModel.IsGenerating))
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        };
        LoadsVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(LoadsViewModel.IsGenerating))
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        };
        PanelScheduleVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(PanelScheduleViewModel.IsGenerating))
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        };
        NotesVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(NotesViewModel.IsGenerating))
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        };
        BomVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(BomViewModel.IsGenerating))
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        };
        PowerSuppliesVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(PowerSuppliesViewModel.IsGenerating))
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        };
        CountsVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CountsViewModel.IsGenerating))
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        };
    }

    public void SaveSettings()
    {
        // Company info and branding are no longer written here (they live on Project Information);
        // the load-then-modify round-trips the old JSON values untouched for a rolled-back build.
        var settings = DocsSettingsService.Load();
        settings.ScheduleUseLargeFormat = UseLargeFormat;
        settings.SelectedTabIndex = SelectedTabIndex;
        DocsSettingsService.Save(settings);

        CutSheetsVM.SaveSettings();
        ScheduleVM.SaveSettings();
        PowerSuppliesVM.SaveSettings();
        LoadsVM.SaveSettings();
        PanelScheduleVM.SaveSettings();
        NotesVM.SaveSettings();
        BomVM.SaveSettings();
        CountsVM.SaveSettings();
    }

    private bool CanGenerate()
    {
        if (IsDocsInfoOpen) return false;

        // Tab 0 = Cover, 1 = Fixture Schedule, 2 = Power Supplies, 3 = Cut Sheets, 4 = Control BOM, 5 = Load Schedule, 6 = Panel Schedule, 7 = Counts
        return SelectedTabIndex switch
        {
            0 => NotesVM.GenerateCommand.CanExecute(null),
            1 => ScheduleVM.GenerateCommand.CanExecute(null),
            2 => PowerSuppliesVM.GenerateCommand.CanExecute(null),
            3 => CutSheetsVM.GenerateCommand.CanExecute(null),
            4 => BomVM.GenerateCommand.CanExecute(null),
            5 => LoadsVM.GenerateCommand.CanExecute(null),
            6 => PanelScheduleVM.GenerateCommand.CanExecute(null),
            7 => CountsVM.GenerateCommand.CanExecute(null),
            _ => false,
        };
    }

    private void ExecuteGenerate()
    {
        switch (SelectedTabIndex)
        {
            case 0:
                NotesVM.GenerateCommand.Execute(null);
                break;
            case 1:
                ScheduleVM.GenerateCommand.Execute(null);
                break;
            case 2:
                PowerSuppliesVM.GenerateCommand.Execute(null);
                break;
            case 3:
                CutSheetsVM.GenerateCommand.Execute(null);
                break;
            case 4:
                BomVM.GenerateCommand.Execute(null);
                break;
            case 5:
                LoadsVM.GenerateCommand.Execute(null);
                break;
            case 6:
                PanelScheduleVM.GenerateCommand.Execute(null);
                break;
            case 7:
                CountsVM.GenerateCommand.Execute(null);
                break;
        }
    }

    private void OpenDocsInfo()
    {
        foreach (var field in StatusFields)
            RefreshBrandingStatus(field, checkFile: true);
        IsDocsInfoOpen = true;
    }

    /// <summary>The one status that is a real problem (a path is set but points at nothing); the drawer
    /// shows it red. Every other note — "Not set", "Not in Project Information" — means the job is
    /// incomplete, not broken, and stays grey.</summary>
    public const string FileNotReachableStatus = "File not reachable";

    // The Company fields that show a status line (empty = OK): Website, and the three images.
    private static readonly DocsInfoField[] StatusFields =
    {
        DocsInfoField.Website, DocsInfoField.Logo, DocsInfoField.VerticalBanner, DocsInfoField.FooterBanner,
    };

    private string BrandingValue(DocsInfoField field) => field switch
    {
        DocsInfoField.Logo => LogoFilePath,
        DocsInfoField.Website => CompanyWebsite,
        DocsInfoField.VerticalBanner => CoverBrandingVerticalPath,
        DocsInfoField.FooterBanner => CoverBrandingHorizontalPath,
        _ => string.Empty,
    };

    private void SetBrandingStatus(DocsInfoField field, string status)
    {
        switch (field)
        {
            case DocsInfoField.Logo: LogoStatus = status; break;
            case DocsInfoField.Website: WebsiteStatus = status; break;
            case DocsInfoField.VerticalBanner: VerticalBannerStatus = status; break;
            case DocsInfoField.FooterBanner: FooterBannerStatus = status; break;
        }
    }

    /// <summary>Recomputes one branding field's status. <paramref name="checkFile"/> = also test the
    /// image path is reachable (skipped when that exact value was already checked).</summary>
    private void RefreshBrandingStatus(DocsInfoField field, bool checkFile)
    {
        string value = BrandingValue(field);
        if (checkFile && DocsInfoFields.IsImagePath(field))
        {
            if (_statusCheckedFor.TryGetValue(field, out var checkedFor) && checkedFor == value) return;
            _statusCheckedFor[field] = value;
            SetBrandingStatus(field, ImageStatus(field, DocsInfoFields.ToImagePath(value)));
        }
        else
        {
            SetBrandingStatus(field, TextStatus(field, value));
        }
    }

    // Typing in a branding box: update the cheap part of the status now; the file check waits for the
    // next drawer open (or Browse), since File.Exists on a share can stall per keystroke.
    private void BrandingEdited(DocsInfoField field)
    {
        _statusCheckedFor.Remove(field);
        RefreshBrandingStatus(field, checkFile: false);
    }

    private void BrowseImage(DocsInfoField field, string title, Action<string> apply)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Image Files|*.png;*.jpg;*.jpeg;*.bmp;*.pdf",
            Title = title,
        };
        if (dialog.ShowDialog() != true) return;

        apply(dialog.FileName);
        RefreshBrandingStatus(field, checkFile: true);
    }

    private void CloseDocsInfo()
    {
        if (!IsDocsInfoOpen) return;
        IsDocsInfoOpen = false;
        CommitDocsInfo();
    }

    // A typed or pasted image path ("Copy as path" quotes, file://) becomes a plain path before the PDFs
    // or the model see it. Done on drawer close, not per keystroke, so the caret isn't disturbed; Generate
    // is disabled while the drawer is open, so no PDF reads an uncleaned value.
    private void CleanImagePaths()
    {
        LogoFilePath = DocsInfoFields.ToImagePath(LogoFilePath);
        CoverBrandingVerticalPath = DocsInfoFields.ToImagePath(CoverBrandingVerticalPath);
        CoverBrandingHorizontalPath = DocsInfoFields.ToImagePath(CoverBrandingHorizontalPath);
    }

    private string TextStatus(DocsInfoField field, string value)
    {
        if (!_loadedDocsInfo[field].IsPresent)
            return "Not in Project Information";
        return string.IsNullOrWhiteSpace(value) ? "Not set" : string.Empty;
    }

    private string ImageStatus(DocsInfoField field, string path)
    {
        string status = TextStatus(field, path);
        if (status.Length > 0) return status;
        try { return File.Exists(path) ? string.Empty : FileNotReachableStatus; }
        catch { return FileNotReachableStatus; }
    }

    private DocsInfoFields CurrentDocsInfo()
    {
        var current = _loadedDocsInfo.Clone();
        void Put(DocsInfoField f, string value) =>
            current[f] = new DocsInfoValue(value, _loadedDocsInfo[f].IsPresent);
        Put(DocsInfoField.Location, ProjectLocation);
        Put(DocsInfoField.Address, CompanyAddress);
        Put(DocsInfoField.Phone, CompanyPhone);
        Put(DocsInfoField.Email, CompanyEmail);
        Put(DocsInfoField.Logo, LogoFilePath);
        Put(DocsInfoField.Website, CompanyWebsite);
        Put(DocsInfoField.VerticalBanner, CoverBrandingVerticalPath);
        Put(DocsInfoField.FooterBanner, CoverBrandingHorizontalPath);
        return current;
    }

    /// <summary>
    /// Writes the fields that changed to the model. On a block or rollback the typed values stay
    /// for this session (the PDFs still use them) and the footer shows the error.
    /// </summary>
    public DocsInfoSaveOutcome CommitDocsInfo()
    {
        CleanImagePaths();
        var current = CurrentDocsInfo();
        var changes = DocsInfoFields.Changed(_loadedDocsInfo, current);
        if (changes.Count == 0 || _writeDocsInfo == null) return DocsInfoSaveOutcome.NothingToSave;

        var outcome = _writeDocsInfo(changes);
        if (outcome.Status == DocsInfoSaveStatus.Saved)
        {
            foreach (var change in changes)
                current[change.Field] = new DocsInfoValue(change.Value, true);
            _loadedDocsInfo = current;
            StatusText = "Docs Information saved to the model.";
        }
        else if (outcome.IsFailure)
        {
            StatusText = $"Error: Docs Information not saved to the model — {outcome.Message}";
        }
        return outcome;
    }

    /// <summary>Window-close save: the pending Docs Information write, then the per-user settings.</summary>
    public void SaveOnClose()
    {
        _isDocsInfoOpen = false;
        CloseOutcome = CommitDocsInfo();
        SaveSettings();
    }
}
