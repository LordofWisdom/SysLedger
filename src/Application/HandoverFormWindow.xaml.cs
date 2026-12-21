using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting.Handover;
using ITDeviceReporting.Security;
using Microsoft.Win32;

namespace ITDeviceReporting.App;

/// <summary>Label/value pair for combo boxes. ToString returns the label because the themed ComboBox
/// template shows the selected item as text.</summary>
public sealed record UiOption(object? Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Detected equipment line the technician can leave out or give a condition.</summary>
public sealed class DetectedItemRow : INotifyPropertyChanged
{
    private bool _include = true;
    private HandoverItemCondition _condition;

    public int Index { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;

    public bool Include
    {
        get => _include;
        set { _include = value; OnChanged(); }
    }

    public HandoverItemCondition Condition
    {
        get => _condition;
        set { _condition = value; OnChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Equipment line typed by the technician (accessories and other items).</summary>
public sealed class ManualItemRow : INotifyPropertyChanged
{
    private HandoverItemType _itemType = HandoverItemType.Other;
    private string _name = string.Empty;
    private string _serial = string.Empty;
    private string _quantity = "1";
    private HandoverItemCondition _condition;

    public HandoverItemType ItemType { get => _itemType; set { _itemType = value; OnChanged(); } }
    public string Name { get => _name; set { _name = value; OnChanged(); } }
    public string Serial { get => _serial; set { _serial = value; OnChanged(); } }
    public string Quantity { get => _quantity; set { _quantity = value; OnChanged(); } }
    public HandoverItemCondition Condition { get => _condition; set { _condition = value; OnChanged(); } }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>
/// Creates a handover form (.docx + register record) from one saved, unmasked report. Rules live in
/// <see cref="HandoverFormRules"/>; this window only collects input and shows results.
/// </summary>
public partial class HandoverFormWindow : Window
{
    private readonly ILocalizer _loc;
    private readonly UserPreferences _prefs;
    private readonly FullDeviceReport _report;
    private readonly string _handoverDirectory;
    private readonly CultureInfo _culture;
    private readonly int _detectedCount;
    private List<HandoverRecord> _records = [];
    private string? _lastDocxPath;

    public ObservableCollection<DetectedItemRow> DetectedItems { get; } = [];
    public ObservableCollection<ManualItemRow> ManualItems { get; } = [];
    public List<UiOption> ConditionOptions { get; }
    public List<UiOption> ItemTypeOptions { get; }
    public string RemoveText { get; }
    public string IncludeTip { get; }

    public HandoverFormWindow(ILocalizer loc, UserPreferences prefs, FullDeviceReport report, string reportsDirectory)
    {
        _loc = loc;
        _prefs = prefs;
        _report = report;
        _handoverDirectory = Path.Combine(reportsDirectory, HandoverLedger.FolderName);
        _culture = CultureInfo.GetCultureInfo(loc.LanguageCode);

        ConditionOptions =
        [
            new UiOption(HandoverItemCondition.Unspecified, loc.Get("handover.ui.conditionUnspecified")),
            .. new[] { HandoverItemCondition.Good, HandoverItemCondition.Damaged, HandoverItemCondition.Missing }
                .Select(c => new UiOption(c, loc.Get($"handover.condition.{c}"))),
        ];
        ItemTypeOptions = Enum.GetValues<HandoverItemType>()
            .Select(t => new UiOption(t, loc.Get($"handover.itemType.{t}")))
            .ToList();
        RemoveText = loc.Get("handover.ui.items.remove");
        IncludeTip = loc.Get("handover.ui.items.include");

        InitializeComponent();
        ThemeManager.AttachTitleBarTheme(this);
        DataContext = this;
        ListDetected.ItemsSource = DetectedItems;
        ListManual.ItemsSource = ManualItems;

        List<HandoverItem> detected = HandoverItemBuilder.BuildDetectedItems(report, loc);
        _detectedCount = detected.Count;
        for (int i = 0; i < detected.Count; i++)
        {
            HandoverItem item = detected[i];
            DetectedItems.Add(new DetectedItemRow
            {
                Index = i,
                Title = $"{loc.Get($"handover.itemType.{item.ItemType}")} · {item.ItemName}",
                Detail = $"{loc.Get("handover.ui.col.serial")}: {item.SerialNumber}",
            });
        }

        ApplyLocalization();
        LoadRecords();
        ApplyDefaults();
        RefreshTemplates(_prefs.LastHandoverTemplate);
        UpdateTypeSpecificFields();
        SizeChanged += (_, _) => AdjustColumns();
    }

    private void ApplyLocalization()
    {
        string formNo = string.IsNullOrWhiteSpace(_report.Core.ComputerName) ? _report.ComputerName : _report.Core.ComputerName;
        Title = _loc.Format("handover.ui.title", formNo);
        TxtSectionTemplate.Text = _loc.Get("handover.ui.section.template");
        TxtSectionForm.Text = _loc.Get("handover.ui.section.form");
        TxtSectionPeople.Text = _loc.Get("handover.ui.section.people");
        TxtSectionItems.Text = _loc.Get("handover.ui.section.items");
        TxtTemplateLabel.Text = _loc.Get("handover.ui.template.label");
        TxtTemplateNone.Text = _loc.Get("handover.ui.template.none");
        TxtTemplateHint.Text = _loc.Get("handover.ui.template.hint");
        BtnImportTemplate.Content = _loc.Get("handover.ui.template.import");
        BtnSampleTemplate.Content = _loc.Get("handover.ui.template.sample");
        BtnTemplatesFolder.Content = _loc.Get("handover.ui.template.folder");
        TxtFormTypeLabel.Text = _loc.Get("handover.ui.formType");
        TxtFormDateLabel.Text = _loc.Get("handover.ui.formDate");
        TxtTemporaryUntilLabel.Text = _loc.Get("handover.ui.temporaryUntil");
        TxtReturnReasonLabel.Text = _loc.Get("handover.ui.returnReason");
        TxtRelatedLabel.Text = _loc.Get("handover.ui.relatedRecord");
        TxtDateFormatHint.Text = _loc.Format("handover.ui.dateFormat", _culture.DateTimeFormat.ShortDatePattern);
        TxtRecipientNameLabel.Text = _loc.Get("handover.ui.recipientName");
        TxtRecipientTitleLabel.Text = _loc.Get("handover.ui.recipientTitle");
        TxtDepartmentLabel.Text = _loc.Get("handover.ui.department");
        TxtOrganizationLabel.Text = _loc.Get("handover.ui.organization");
        TxtDeliveryLocationLabel.Text = _loc.Get("handover.ui.deliveryLocation");
        TxtTechnicianNameLabel.Text = _loc.Get("handover.ui.technicianName");
        TxtTechnicianTitleLabel.Text = _loc.Get("handover.ui.technicianTitle");
        TxtRememberNote.Text = _loc.Get("handover.ui.rememberNote");
        BtnForget.Content = _loc.Get("handover.ui.forget");
        TxtDetectedLabel.Text = _loc.Get("handover.ui.items.detected");
        TxtManualLabel.Text = _loc.Get("handover.ui.items.manual");
        BtnAddItem.Content = _loc.Get("handover.ui.items.add");
        TxtColType.Text = _loc.Get("handover.ui.col.type");
        TxtColName.Text = _loc.Get("handover.ui.col.name");
        TxtColSerial.Text = _loc.Get("handover.ui.col.serial");
        TxtColQty.Text = _loc.Get("handover.ui.col.qty");
        TxtColCondition.Text = _loc.Get("handover.ui.col.condition");
        BtnCreate.Content = _loc.Get("handover.ui.create");
        BtnClose.Content = _loc.Get("handover.ui.close");
        BtnOpenForm.Content = _loc.Get("handover.ui.openForm");
        BtnOpenFolder.Content = _loc.Get("handover.ui.openFolder");

        CmbFormType.ItemsSource = Enum.GetValues<HandoverFormType>()
            .Select(t => new UiOption(t, _loc.Get($"handover.formType.{t}")))
            .ToList();
        CmbReturnReason.ItemsSource = Enum.GetValues<HandoverReturnReason>()
            .Select(r => new UiOption(r, r == HandoverReturnReason.None
                ? _loc.Get("handover.ui.returnReasonNone")
                : _loc.Get($"handover.returnReason.{r}")))
            .ToList();
    }

    private void ApplyDefaults()
    {
        HandoverFormRequest d = HandoverFormRules.CreateDefaults(
            _report,
            _prefs.HandoverTechnicianName,
            _prefs.HandoverTechnicianTitle,
            _prefs.HandoverOrganization,
            _prefs.HandoverDeliveryLocation);

        CmbFormType.SelectedValue = HandoverFormType.Assign;
        CmbReturnReason.SelectedValue = HandoverReturnReason.None;
        TxtFormDate.Text = d.FormDate.ToString("d", _culture);
        TxtTemporaryUntil.Text = string.Empty;
        TxtRecipientName.Text = d.RecipientName;
        TxtRecipientTitle.Text = d.RecipientTitle;
        TxtDepartment.Text = d.Department;
        TxtOrganization.Text = d.Organization;
        TxtDeliveryLocation.Text = d.DeliveryLocation;
        TxtTechnicianName.Text = d.TechnicianName;
        TxtTechnicianTitle.Text = d.TechnicianTitle;
    }

    private void LoadRecords()
    {
        try
        {
            _records = Directory.Exists(_handoverDirectory) ? HandoverLedger.LoadRecords(_handoverDirectory) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Logger.Error("Handover", "Could not read handover records.", ex);
            _records = [];
        }
    }

    private void RefreshTemplates(string? preferName)
    {
        IReadOnlyList<string> templates = HandoverTemplateStore.List();
        List<UiOption> options = templates.Select(t => new UiOption(t, Path.GetFileNameWithoutExtension(t))).ToList();
        CmbTemplate.ItemsSource = options;
        TxtTemplateNone.Visibility = options.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        UiOption? pick = options.FirstOrDefault(o => string.Equals(Path.GetFileName((string)o.Value!), preferName, StringComparison.OrdinalIgnoreCase))
                         ?? options.FirstOrDefault();
        CmbTemplate.SelectedItem = pick;
    }

    private HandoverFormType SelectedFormType =>
        CmbFormType.SelectedValue is HandoverFormType t ? t : HandoverFormType.Assign;

    private void OnFormTypeChanged(object sender, SelectionChangedEventArgs e) => UpdateTypeSpecificFields();

    private void UpdateTypeSpecificFields()
    {
        if (PanelTemporaryUntil is null) return;
        HandoverFormType type = SelectedFormType;
        bool isReturn = HandoverFormRules.IsReturn(type);
        PanelTemporaryUntil.Visibility = HandoverFormRules.NeedsTemporaryUntil(type) ? Visibility.Visible : Visibility.Collapsed;
        PanelReturnReason.Visibility = isReturn ? Visibility.Visible : Visibility.Collapsed;
        PanelRelated.Visibility = isReturn ? Visibility.Visible : Visibility.Collapsed;

        if (isReturn)
        {
            var options = new List<UiOption> { new(null, _loc.Get("handover.ui.relatedNone")) };
            foreach (HandoverRecord r in HandoverFormRules.ReturnCandidates(_records, CurrentFormNo(), type))
            {
                string label = $"{r.FormDate.ToString("d", _culture)} · {_loc.Get($"handover.formType.{r.FormType}")} · {r.RecipientName}";
                options.Add(new UiOption(r.RecordId, label));
            }

            CmbRelated.ItemsSource = options;
            CmbRelated.SelectedIndex = options.Count > 1 ? 1 : 0;
        }
    }

    private string CurrentFormNo() =>
        string.IsNullOrWhiteSpace(_report.Core.ComputerName) ? _report.ComputerName : _report.Core.ComputerName;

    private void AdjustColumns()
    {
        int cols = ActualWidth >= 700 ? 2 : 1;
        GridForm.Columns = cols;
        GridPeople.Columns = cols;
    }

    private void OnImportTemplate(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = _loc.Get("handover.ui.template.import"),
            Filter = "Word (*.docx)|*.docx",
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            DocxTemplateValidationResult check = DocxTemplateEngine.Validate(dlg.FileName);
            if (!check.IsValid)
            {
                ShowTemplateStatus(_loc.Get("handover.ui.template.invalid") + Environment.NewLine + DescribeCodes(check.Errors), isError: true);
                return;
            }

            string stored = HandoverTemplateStore.Import(dlg.FileName);
            string message = _loc.Format("handover.ui.template.imported", Path.GetFileName(stored));
            if (check.Warnings.Count > 0)
            {
                message += Environment.NewLine + _loc.Get("handover.ui.template.warning") + " " + DescribeCodes(check.Warnings);
            }

            ShowTemplateStatus(message, isError: false);
            RefreshTemplates(Path.GetFileName(stored));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HandoverTemplateException)
        {
            App.Logger.Error("Handover", "Template import failed.", ex);
            string detail = ex is HandoverTemplateException { Validation: { } v } ? DescribeCodes(v.Errors) : _loc.Get("error.outputNotWritable");
            ShowTemplateStatus(_loc.Get("handover.ui.template.invalid") + Environment.NewLine + detail, isError: true);
        }
    }

    private void OnCreateSampleTemplate(object sender, RoutedEventArgs e)
    {
        try
        {
            string path = HandoverSampleTemplate.Save(HandoverTemplateStore.DefaultDirectory, _loc);
            ShowTemplateStatus(_loc.Format("handover.ui.template.sampleCreated", Path.GetFileName(path)), isError: false);
            RefreshTemplates(Path.GetFileName(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Logger.Error("Handover", "Sample template could not be written.", ex);
            ShowTemplateStatus(_loc.Get("error.outputNotWritable"), isError: true);
        }
    }

    private void OnOpenTemplatesFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(HandoverTemplateStore.DefaultDirectory);
            OpenWithShell(HandoverTemplateStore.DefaultDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Logger.Error("Handover", "Templates folder could not be opened.", ex);
        }
    }

    private void OnForgetRemembered(object sender, RoutedEventArgs e)
    {
        _prefs.LastHandoverTemplate = null;
        _prefs.HandoverTechnicianName = null;
        _prefs.HandoverTechnicianTitle = null;
        _prefs.HandoverOrganization = null;
        _prefs.HandoverDeliveryLocation = null;
        _prefs.Save();
        ShowResult(_loc.Get("handover.ui.forgotten"));
    }

    private void OnAddItem(object sender, RoutedEventArgs e) => ManualItems.Add(new ManualItemRow());

    private void OnRemoveItem(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ManualItemRow row }) ManualItems.Remove(row);
    }

    private void OnCreate(object sender, RoutedEventArgs e)
    {
        var errors = new List<string>();
        string datePattern = _culture.DateTimeFormat.ShortDatePattern;
        DateOnly formDate = ParseDate(TxtFormDate.Text, errors, datePattern) ?? DateOnly.FromDateTime(DateTime.Today);
        HandoverFormType type = SelectedFormType;
        DateOnly? until = HandoverFormRules.NeedsTemporaryUntil(type) && !string.IsNullOrWhiteSpace(TxtTemporaryUntil.Text)
            ? ParseDate(TxtTemporaryUntil.Text, errors, datePattern)
            : null;

        var request = new HandoverFormRequest
        {
            FormType = type,
            FormDate = formDate,
            TemporaryUntil = until,
            ReturnReason = HandoverFormRules.IsReturn(type) && CmbReturnReason.SelectedValue is HandoverReturnReason rr ? rr : HandoverReturnReason.None,
            RelatedRecordId = HandoverFormRules.IsReturn(type) ? CmbRelated.SelectedValue as Guid? : null,
            RecipientName = TxtRecipientName.Text.Trim(),
            RecipientTitle = TxtRecipientTitle.Text.Trim(),
            Department = TxtDepartment.Text.Trim(),
            Organization = TxtOrganization.Text.Trim(),
            DeliveryLocation = TxtDeliveryLocation.Text.Trim(),
            TechnicianName = TxtTechnicianName.Text.Trim(),
            TechnicianTitle = TxtTechnicianTitle.Text.Trim(),
        };

        foreach (DetectedItemRow row in DetectedItems)
        {
            if (!row.Include) request.ExcludedDetectedItems.Add(row.Index);
            else if (row.Condition != HandoverItemCondition.Unspecified) request.DetectedItemConditions[row.Index] = row.Condition;
        }

        foreach (ManualItemRow row in ManualItems)
        {
            request.ManualItems.Add(new HandoverItem
            {
                ItemType = row.ItemType,
                ItemName = row.Name.Trim(),
                SerialNumber = row.Serial.Trim(),
                Quantity = int.TryParse(row.Quantity, NumberStyles.Integer, CultureInfo.InvariantCulture, out int q) ? Math.Clamp(q, 1, 9999) : 1,
                Condition = row.Condition,
            });
        }

        string? templatePath = CmbTemplate.SelectedValue as string;
        errors.AddRange(HandoverFormRules.Validate(request, templatePath is not null && File.Exists(templatePath), _detectedCount)
            .Select(k => _loc.Get(k)));
        if (errors.Count > 0)
        {
            ShowErrors(errors);
            return;
        }

        try
        {
            Directory.CreateDirectory(_handoverDirectory);
            HandoverFormResult result = HandoverFormGenerator.Generate(_report, request, templatePath!, _handoverDirectory, _loc);
            _lastDocxPath = result.DocxPath;
            Remember(request, templatePath!);
            LoadRecords();

            TxtErrors.Visibility = Visibility.Collapsed;
            ShowResult(_loc.Format("handover.ui.success", Path.GetFileName(result.DocxPath)));
            BtnOpenForm.Visibility = Visibility.Visible;
            BtnOpenFolder.Visibility = Visibility.Visible;
            BtnCreate.IsEnabled = false;
            App.Logger.Info("Handover", $"Handover form created ({result.Record.FormType}, {result.Record.Items.Count} items).");
        }
        catch (HandoverTemplateException ex)
        {
            App.Logger.Error("Handover", "Template rejected during form generation.", ex);
            ShowErrors([_loc.Get("handover.ui.template.invalid"), DescribeCodes(ex.Validation?.Errors ?? [])]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            App.Logger.Error("Handover", "Handover form generation failed.", ex);
            ShowErrors([_loc.Get("handover.ui.error.generate")]);
        }
    }

    private DateOnly? ParseDate(string text, List<string> errors, string pattern)
    {
        if (DateOnly.TryParse(text.Trim(), _culture, DateTimeStyles.None, out DateOnly value)) return value;
        errors.Add(_loc.Format("handover.ui.error.date", pattern));
        return null;
    }

    private void Remember(HandoverFormRequest request, string templatePath)
    {
        _prefs.LastHandoverTemplate = Path.GetFileName(templatePath);
        _prefs.HandoverTechnicianName = NullIfEmpty(request.TechnicianName);
        _prefs.HandoverTechnicianTitle = NullIfEmpty(request.TechnicianTitle);
        _prefs.HandoverOrganization = NullIfEmpty(request.Organization);
        _prefs.HandoverDeliveryLocation = NullIfEmpty(request.DeliveryLocation);
        _prefs.Save();
    }

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private string DescribeCodes(IEnumerable<string> codes) =>
        string.Join(Environment.NewLine, codes.Select(code =>
        {
            int colon = code.IndexOf(':', StringComparison.Ordinal);
            return colon > 0
                ? _loc.Format($"handover.validation.{code[..colon]}", code[(colon + 1)..])
                : _loc.Get($"handover.validation.{code}");
        }).Select(s => "• " + s));

    private void ShowTemplateStatus(string text, bool isError)
    {
        TxtTemplateStatus.Text = text;
        TxtTemplateStatus.SetResourceReference(TextBlock.ForegroundProperty, isError ? "DangerTextBrush" : "SuccessBrush");
        TxtTemplateStatus.Visibility = Visibility.Visible;
    }

    private void ShowErrors(IEnumerable<string> errors)
    {
        TxtErrors.Text = _loc.Get("handover.ui.error.title") + Environment.NewLine +
                         string.Join(Environment.NewLine, errors.Select(e => e.StartsWith('•') ? e : "• " + e));
        TxtErrors.Visibility = Visibility.Visible;
    }

    private void ShowResult(string text)
    {
        TxtResult.Text = text;
        TxtResult.Visibility = Visibility.Visible;
    }

    private void OnOpenForm(object sender, RoutedEventArgs e)
    {
        if (_lastDocxPath is not null && PathSecurity.IsAllowedReportFilePath(_handoverDirectory, _lastDocxPath, ".docx"))
        {
            OpenWithShell(_lastDocxPath);
        }
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        if (Directory.Exists(_handoverDirectory)) OpenWithShell(_handoverDirectory);
    }

    private static void OpenWithShell(string path)
    {
        try
        {
            using Process? p = Process.Start(new ProcessStartInfo { FileName = Path.GetFullPath(path), UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            App.Logger.Error("Handover", "Could not open path with the shell.", ex);
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
