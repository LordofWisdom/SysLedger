using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.DataCollection;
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
    private readonly bool _isThisComputer;
    private int _detectedCount;
    private PeripheralInventoryData? _connected;
    private bool _closed;
    private List<HandoverRecord> _records = [];
    private string? _lastDocxPath;
    private HandoverBranding _branding = new();
    private string? _customTerms;
    private bool _editingTerms;
    private bool _previewQueued;
    private readonly bool _ready;

    private static readonly HandoverItemType[] QuickAddTypes =
    [
        HandoverItemType.Charger, HandoverItemType.Mouse, HandoverItemType.Keyboard, HandoverItemType.Monitor,
        HandoverItemType.Dock, HandoverItemType.Headset, HandoverItemType.Cable, HandoverItemType.IpPhone,
    ];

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

        // Live reading is only meaningful on the computer the report was made on.
        _isThisComputer = string.Equals(report.ComputerName, Environment.MachineName, StringComparison.OrdinalIgnoreCase);
        ShowDetectedItems();

        ApplyLocalization();
        LoadRecords();
        _branding = HandoverBrandingStore.Load();
        _customTerms = NullIfEmpty(_prefs.HandoverCommitmentText ?? string.Empty);
        ApplyDefaults();
        RefreshTemplates(_prefs.LastHandoverTemplate);
        UpdateTypeSpecificFields();
        ShowLogo();

        // Ask for the organization details once; afterwards the section stays folded.
        ExpIdentity.IsExpanded = TxtOrganization.Text.Length == 0 || TxtTechnicianName.Text.Length == 0;

        AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => QueuePreview()));
        AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, _) => QueuePreview()));
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, _) => QueuePreview()));
        AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler((_, _) => QueuePreview()));
        ManualItems.CollectionChanged += (_, _) => { UpdateManualHeader(); QueuePreview(); };
        SizeChanged += (_, _) => AdjustColumns();
        Closing += (_, _) => SaveCommitment();
        Closed += (_, _) => _closed = true;
        Loaded += async (_, _) =>
        {
            FitToScreen();
            AdjustColumns();
            if (TxtRecipientName.Text.Length == 0) TxtRecipientName.Focus();

            // Only the Advanced report reads peripherals; for the others, look at what is connected now.
            if (_report.Peripherals is null && _isThisComputer) await ScanConnectedAsync();
        };
        _ready = true;
        UpdateManualHeader();
        UpdatePreview();
    }

    /// <summary>Lists the computer and its external equipment, keeping what the technician already unticked or rated.</summary>
    private void ShowDetectedItems()
    {
        Dictionary<string, DetectedItemRow> earlier = DetectedItems.GroupBy(r => r.Title + r.Detail).ToDictionary(g => g.Key, g => g.First());
        List<HandoverItem> detected = HandoverItemBuilder.BuildDetectedItems(_report, _loc, _connected);
        _detectedCount = detected.Count;
        DetectedItems.Clear();
        for (int i = 0; i < detected.Count; i++)
        {
            HandoverItem item = detected[i];
            string type = item.TypeLabel.Length > 0 ? item.TypeLabel : _loc.Get($"handover.itemType.{item.ItemType}");
            string title = $"{type} · {HandoverItemBuilder.ComposeDescription(item.Manufacturer, item.Model, _loc.Get("common.unverified"))}";
            string detail = $"{_loc.Get("handover.ui.col.serial")}: {item.SerialNumber}";
            earlier.TryGetValue(title + detail, out DetectedItemRow? old);
            DetectedItems.Add(new DetectedItemRow
            {
                Index = i, Title = title, Detail = detail, Include = old?.Include ?? true, Condition = old?.Condition ?? HandoverItemCondition.Unspecified,
            });
        }

        PeripheralInventoryData? p = _connected ?? _report.Peripherals;
        string hint = p is null
            ? _loc.Get("handover.ui.scan.notInReport")
            : detected.Count > 1 ? _loc.Format("handover.ui.scan.found", detected.Count - 1) : _loc.Get("handover.ui.scan.none");
        if (p is not null && p.Keyboards.Concat(p.Mice).Any(HandoverItemBuilder.IsWirelessReceiver)) hint += " " + _loc.Get("handover.ui.scan.receiver");
        TxtScanStatus.Text = hint;
    }

    private async void OnRescan(object sender, RoutedEventArgs e) => await ScanConnectedAsync();

    private async Task ScanConnectedAsync()
    {
        BtnRescan.IsEnabled = false;
        BtnCreate.IsEnabled = false; // the list must not change under a form that is being created
        TxtScanStatus.Text = _loc.Get("handover.ui.scan.running");
        try
        {
            _connected = await new WindowsPeripheralCollector(new WmiClient(App.Logger))
                .CollectAsync(new ReportOptions(), _loc, [], CancellationToken.None)
                .WaitAsync(TimeSpan.FromSeconds(20));
            if (_closed) return;
            ShowDetectedItems();
            QueuePreview();
        }
        catch (Exception ex)
        {
            // Started from an event handler: anything not caught here would close the app. The form works without the scan.
            App.Logger.Error("Handover", "Connected equipment could not be read.", ex);
            TxtScanStatus.Text = _loc.Get("handover.ui.scan.failed");
        }
        finally
        {
            BtnRescan.IsEnabled = true;
            BtnCreate.IsEnabled = true;
        }
    }

    private void ApplyLocalization()
    {
        string formNo = string.IsNullOrWhiteSpace(_report.Core.ComputerName) ? _report.ComputerName : _report.Core.ComputerName;
        Title = _loc.Format("handover.ui.title", formNo);
        TxtHeading.Text = Title;
        TxtSubtitle.Text = _loc.Get("handover.ui.subtitle");
        TxtSectionIdentity.Text = _loc.Get("handover.ui.section.identity");
        TxtIdentityHint.Text = _loc.Get("handover.ui.section.identityHint");
        TxtPreviewTitle.Text = _loc.Get("handover.ui.preview");
        TxtPreviewOwn.Text = _loc.Get("handover.ui.previewOwn");
        TxtQuickAdd.Text = _loc.Get("handover.ui.quickAdd");
        TxtLogoNone.Text = _loc.Get("handover.ui.logo.none");
        TxtLogoHint.Text = _loc.Get("handover.ui.logo.hint");
        BtnLogoChoose.Content = _loc.Get("handover.ui.logo.choose");
        BtnLogoRemove.Content = _loc.Get("handover.ui.logo.remove");
        TxtTermsLabel.Text = _loc.Get("handover.ui.terms.title");
        TxtTermsHint.Text = _loc.Get("handover.ui.terms.hint");
        BtnTermsEdit.Content = _loc.Get("handover.ui.terms.edit");
        BtnTermsReset.Content = _loc.Get("handover.ui.terms.reset");
        System.Windows.Automation.AutomationProperties.SetName(ExpIdentity, TxtSectionIdentity.Text);
        System.Windows.Automation.AutomationProperties.SetName(ExpTemplate, _loc.Get("handover.ui.section.template"));
        TxtSectionTemplate.Text = _loc.Get("handover.ui.section.template");
        TxtSectionForm.Text = _loc.Get("handover.ui.section.form");
        TxtSectionPeople.Text = _loc.Get("handover.ui.section.people");
        TxtSectionItems.Text = _loc.Get("handover.ui.section.items");
        TxtTemplateLabel.Text = _loc.Get("handover.ui.template.label");
        BtnImportTemplate.Content = _loc.Get("handover.ui.template.import");
        BtnEditStandard.Content = _loc.Get("handover.ui.template.saveCopy");
        BtnTemplatesFolder.Content = _loc.Get("handover.ui.template.folder");
        TxtFormDateLabel.Text = _loc.Get("handover.ui.formDate");
        TxtTemporaryUntilLabel.Text = _loc.Get("handover.ui.temporaryUntil");
        TxtReturnReasonLabel.Text = _loc.Get("handover.ui.returnReason");
        TxtRelatedLabel.Text = _loc.Get("handover.ui.relatedRecord");
        TxtDateFormatHint.Text = _loc.Format("handover.ui.dateFormat", _culture.DateTimeFormat.ShortDatePattern);
        TxtDepartmentLabel.Text = _loc.Get("handover.ui.department");
        TxtOrganizationLabel.Text = _loc.Get("handover.ui.organization");
        TxtDeliveryLocationLabel.Text = _loc.Get("handover.ui.deliveryLocation");
        TxtTechnicianTitleLabel.Text = _loc.Get("handover.ui.technicianTitle");
        TxtRememberNote.Text = _loc.Get("handover.ui.rememberNote");
        BtnForget.Content = _loc.Get("handover.ui.forget");
        TxtDetectedLabel.Text = _loc.Get("handover.ui.items.detected");
        TxtManualLabel.Text = _loc.Get("handover.ui.items.manual");
        BtnRescan.Content = _loc.Get("handover.ui.scan.again");
        BtnRescan.Visibility = _isThisComputer ? Visibility.Visible : Visibility.Collapsed;
        TxtAssetTagLabel.Text = _loc.Get("handover.ui.assetTag");
        TxtAssetTagHint.Text = _loc.Get("handover.ui.assetTagHint");
        foreach (HandoverItemType type in QuickAddTypes)
        {
            AddQuickButton("+ " + _loc.Get($"handover.itemType.{type}"), type);
        }

        AddQuickButton(_loc.Get("handover.ui.items.add"), HandoverItemType.Other);
        TxtColType.Text = _loc.Get("handover.ui.col.type");
        TxtColName.Text = _loc.Get("handover.ui.col.name");
        TxtColSerial.Text = _loc.Get("handover.ui.col.serial");
        TxtColQty.Text = _loc.Get("handover.ui.col.qty");
        TxtColCondition.Text = _loc.Get("handover.ui.col.condition");
        BtnCreate.Content = _loc.Get("handover.ui.create");
        BtnClose.Content = _loc.Get("handover.ui.close");
        BtnOpenForm.Content = _loc.Get("handover.ui.openForm");
        BtnOpenFolder.Content = _loc.Get("handover.ui.openFolder");

        ListFormType.ItemsSource = Enum.GetValues<HandoverFormType>()
            .Select(t => new UiOption(t, _loc.Get($"handover.ui.type.{t}")))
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

        ListFormType.SelectedValue = HandoverFormType.Assign;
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
        TxtAssetTag.Text = _report.Handover?.AssetTag ?? string.Empty;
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
        List<UiOption> options =
        [
            new UiOption(null, _loc.Get("handover.ui.template.standard")),
            .. templates.Select(t => new UiOption(t, Path.GetFileNameWithoutExtension(t))),
        ];
        CmbTemplate.ItemsSource = options;
        CmbTemplate.SelectedItem = options.FirstOrDefault(o =>
            o.Value is string path && string.Equals(Path.GetFileName(path), preferName, StringComparison.OrdinalIgnoreCase)) ?? options[0];
    }

    /// <summary>Path of the organization's own template, or null for the built-in standard form.</summary>
    private string? SelectedTemplatePath => (CmbTemplate.SelectedItem as UiOption)?.Value as string;

    private void OnTemplateChanged(object sender, SelectionChangedEventArgs e)
    {
        string? path = SelectedTemplatePath;
        TxtTemplateSummary.Text = path is null ? _loc.Get("handover.ui.template.standard") : Path.GetFileNameWithoutExtension(path);
        PreviewHost.Visibility = path is null ? Visibility.Visible : Visibility.Collapsed;
        PanelOwnForm.Visibility = path is null ? Visibility.Collapsed : Visibility.Visible;
        TxtTemplateCheck.Visibility = Visibility.Visible;
        ListCheck.ItemsSource = null;
        if (path is null)
        {
            TxtTemplateCheck.Text = _loc.Get("handover.ui.template.standardHint");
            return;
        }

        try
        {
            if (new FileInfo(path).Length > DocxTemplateEngine.MaxTemplateBytes) throw new InvalidDataException("Template is too large.");
            IReadOnlyList<HandoverCheckItem> checks = HandoverStandardCheck.Evaluate(File.ReadAllBytes(path), Path.GetFileName(path));
            List<string> missing = checks.Where(c => !c.Ok).Select(c => _loc.Get(c.Key)).ToList();
            TxtTemplateCheck.Text = _loc.Format("handover.check.title", checks.Count - missing.Count, checks.Count) + Environment.NewLine +
                                    (missing.Count == 0 ? _loc.Get("handover.check.complete") : _loc.Format("handover.check.missing", string.Join(", ", missing)));
            ListCheck.ItemsSource = checks.Select(c => (c.Ok ? "✓  " : "–  ") + _loc.Get(c.Key)).Prepend(TxtTemplateCheck.Text + Environment.NewLine).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Xml.XmlException)
        {
            App.Logger.Error("Handover", "Template could not be checked.", ex);
            TxtTemplateCheck.Visibility = Visibility.Collapsed;
        }
    }

    private HandoverFormType SelectedFormType =>
        ListFormType.SelectedValue is HandoverFormType t ? t : HandoverFormType.Assign;

    private void OnFormTypeChanged(object sender, SelectionChangedEventArgs e) => UpdateTypeSpecificFields();

    private void UpdateTypeSpecificFields()
    {
        if (PanelTemporaryUntil is null) return;
        HandoverFormType type = SelectedFormType;
        bool isReturn = HandoverFormRules.IsReturn(type);
        PanelTemporaryUntil.Visibility = HandoverFormRules.NeedsTemporaryUntil(type) ? Visibility.Visible : Visibility.Collapsed;
        PanelReturnReason.Visibility = isReturn ? Visibility.Visible : Visibility.Collapsed;
        PanelRelated.Visibility = isReturn ? Visibility.Visible : Visibility.Collapsed;
        TxtFormTypeHint.Text = _loc.Get($"handover.ui.typeHint.{type}");
        TxtRecipientNameLabel.Text = _loc.Get(isReturn ? "handover.ui.recipientReturn" : "handover.ui.recipientName") + " *";
        TxtRecipientTitleLabel.Text = _loc.Get(isReturn ? "handover.ui.recipientReturnTitle" : "handover.ui.recipientTitle");
        TxtTechnicianNameLabel.Text = _loc.Get(isReturn ? "handover.ui.technicianReturn" : "handover.ui.technicianName");
        ShowTerms();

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
        bool preview = ActualWidth >= 1060;
        PanelPreview.Visibility = preview ? Visibility.Visible : Visibility.Collapsed;
        ColPreview.Width = preview ? new GridLength(Math.Clamp(ActualWidth * 0.36, 380, 620)) : new GridLength(0);
        double form = ActualWidth - ColPreview.Width.Value;
        GridForm.Columns = form >= 680 ? 3 : form >= 480 ? 2 : 1;
        GridPeople.Columns = form >= 560 ? 2 : 1;
        GridIdentity.Columns = form >= 680 ? 3 : 1;
    }

    /// <summary>Small or scaled displays: never open larger than the usable desktop.</summary>
    private void FitToScreen()
    {
        Rect area = SystemParameters.WorkArea;
        if (Width > area.Width) { Width = area.Width; Left = area.Left; }
        if (Height > area.Height) { Height = area.Height; Top = area.Top; }
    }

    private void AddQuickButton(string text, HandoverItemType type)
    {
        var button = new Button
        {
            Content = text,
            Style = (Style)FindResource("SecondaryButton"),
            Padding = new Thickness(10, 4, 10, 4),
            Margin = new Thickness(0, 0, 6, 6),
        };
        button.Click += (_, _) => ManualItems.Add(new ManualItemRow
        {
            ItemType = type,
            Name = type == HandoverItemType.Other ? string.Empty : _loc.Get($"handover.itemType.{type}"),
        });
        PanelQuickAdd.Children.Add(button);
    }

    private void UpdateManualHeader()
    {
        Visibility v = ManualItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ManualHeader.Visibility = v;
        TxtManualLabel.Visibility = v;
    }

    private void ShowLogo()
    {
        ImgLogo.Source = HandoverLogoProcessor.ToImage(_branding.LogoPng);
        TxtLogoNone.Visibility = ImgLogo.Source is null ? Visibility.Visible : Visibility.Collapsed;
        BtnLogoRemove.Visibility = ImgLogo.Source is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnChooseLogo(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = _loc.Get("handover.ui.logo.choose"),
            Filter = _loc.Get("handover.ui.logo.filter") + " (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dlg.ShowDialog(this) == true) UseLogo(dlg.FileName);
    }

    private void UseLogo(string path)
    {
        try
        {
            HandoverBranding branding = HandoverLogoProcessor.Create(path);
            HandoverBrandingStore.Save(branding.LogoPng!);
            _branding = branding;
            TxtErrors.Visibility = Visibility.Collapsed;
            ShowLogo();
            QueuePreview();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            App.Logger.Error("Handover", "Logo could not be used.", ex);
            TxtErrors.Text = _loc.Get("handover.ui.logo.invalid");
            TxtErrors.Visibility = Visibility.Visible;
        }
    }

    private void OnRemoveLogo(object sender, RoutedEventArgs e) => RemoveLogo();

    private void RemoveLogo()
    {
        try
        {
            HandoverBrandingStore.Clear();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Logger.Error("Handover", "Logo could not be removed.", ex);
            ShowErrors([_loc.Get("error.outputNotWritable")]);
            return;
        }

        _branding = new HandoverBranding();
        ShowLogo();
        QueuePreview();
    }

    private void ShowTerms()
    {
        if (_editingTerms) CaptureTerms();
        _editingTerms = false;
        bool delivery = !HandoverFormRules.IsReturn(SelectedFormType) && SelectedFormType != HandoverFormType.ConditionReport;
        TxtTerms.IsReadOnly = true;
        TxtTerms.Text = string.Join(Environment.NewLine, HandoverStandardForm.Terms(_loc, SelectedFormType, _customTerms));
        BtnTermsEdit.IsEnabled = delivery;
        BtnTermsReset.IsEnabled = delivery && _customTerms is not null;
    }

    private void OnEditTerms(object sender, RoutedEventArgs e)
    {
        _editingTerms = true;
        TxtTerms.IsReadOnly = false;
        BtnTermsReset.IsEnabled = true;
        TxtTerms.Focus();
        TxtTerms.CaretIndex = TxtTerms.Text.Length;
    }

    private void OnResetTerms(object sender, RoutedEventArgs e)
    {
        _editingTerms = false;
        _customTerms = null;
        ShowTerms();
        QueuePreview();
    }

    /// <summary>Text equal to the built-in clauses is not stored, so later improvements of the built-in text still apply.</summary>
    private void CaptureTerms()
    {
        static string Normal(string s) => string.Join('\n', s.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        string text = Normal(TxtTerms.Text);
        _customTerms = text.Length == 0 || new[] { HandoverFormType.Assign, HandoverFormType.Additional, HandoverFormType.Temporary }
            .Any(t => text == Normal(string.Join('\n', HandoverStandardForm.Terms(_loc, t)))) ? null : text;
    }

    private void SaveCommitment()
    {
        if (_editingTerms) CaptureTerms();
        if (string.Equals(_prefs.HandoverCommitmentText, _customTerms, StringComparison.Ordinal)) return;
        _prefs.HandoverCommitmentText = _customTerms;
        _prefs.Save();
    }

    private void QueuePreview()
    {
        if (!_ready || _previewQueued) return;
        _previewQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _previewQueued = false;
            UpdatePreview();
        });
    }

    private void UpdatePreview()
    {
        if (_editingTerms) CaptureTerms();
        if (SelectedTemplatePath is not null) return;
        try
        {
            PreviewHost.Child = HandoverPreview.Build(_report, ReadRequest([]), _branding, _customTerms, _loc);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
        {
            // The preview is a convenience; the form itself is validated on creation.
            App.Logger.Error("Handover", "Preview could not be drawn.", ex);
        }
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
        if (dlg.ShowDialog(this) == true) ImportTemplate(dlg.FileName);
    }

    private void ImportTemplate(string path)
    {
        try
        {
            DocxTemplateValidationResult check = DocxTemplateEngine.Validate(path);
            if (!check.IsValid)
            {
                ShowTemplateStatus(_loc.Get("handover.ui.template.invalid") + Environment.NewLine + DescribeCodes(check.Errors), isError: true);
                return;
            }

            string stored;
            string message;
            if (check.FoundTags.Count == 0 && !check.HasItemsBlock)
            {
                // An ordinary form without tags: recognize its labels so the user does not have to edit it.
                HandoverAutoTagResult auto = HandoverTemplateAutoTagger.Apply(File.ReadAllBytes(path));
                if (!auto.Changed)
                {
                    ShowTemplateStatus(_loc.Get("handover.ui.template.nothingFound"), isError: true);
                    return;
                }

                stored = HandoverTemplateStore.ImportBytes(auto.Docx, Path.GetFileName(path));
                message = _loc.Format("handover.ui.template.imported", Path.GetFileName(stored)) + Environment.NewLine +
                          _loc.Format("handover.ui.template.autoTagged", auto.Tags.Count);
                check = DocxTemplateEngine.Validate(stored);
            }
            else
            {
                stored = HandoverTemplateStore.Import(path);
                message = _loc.Format("handover.ui.template.imported", Path.GetFileName(stored));
            }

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

    private void OnSaveStandardCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_editingTerms) CaptureTerms();
            string path = HandoverStandardForm.Save(HandoverTemplateStore.DefaultDirectory, _loc, new HandoverStandardFormOptions
            {
                FormType = SelectedFormType,
                Branding = _branding,
                CustomTerms = _customTerms,
            });
            ShowTemplateStatus(_loc.Format("handover.ui.template.copyCreated", Path.GetFileName(path)), isError: false);
            RefreshTemplates(Path.GetFileName(path));
            ShellLauncher.Open(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Logger.Error("Handover", "Standard form copy could not be written.", ex);
            ShowTemplateStatus(_loc.Get("error.outputNotWritable"), isError: true);
        }
    }

    private void OnOpenTemplatesFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(HandoverTemplateStore.DefaultDirectory);
            ShellLauncher.OpenFolder(this, _loc, HandoverTemplateStore.DefaultDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Logger.Error("Handover", "Templates folder could not be opened.", ex);
        }
    }

    private void OnForgetRemembered(object sender, RoutedEventArgs e)
    {
        if (!AppDialog.Confirm(this, _loc, _loc.Get("handover.ui.forgetTitle"), _loc.Get("handover.ui.forgetConfirm"), _loc.Get("handover.ui.forget"), DialogKind.Warning)) return;

        _prefs.LastHandoverTemplate = null;
        _prefs.HandoverTechnicianName = null;
        _prefs.HandoverTechnicianTitle = null;
        _prefs.HandoverOrganization = null;
        _prefs.HandoverDeliveryLocation = null;
        _prefs.HandoverCommitmentText = null;
        _prefs.Save();
        bool copiesDeleted = true;
        try
        {
            SettingsBackup.DeleteAll(UserDataFolder.Root);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            App.Logger.Error("Handover", "Copies of earlier settings could not be deleted.", ex);
            copiesDeleted = false;
        }

        _editingTerms = false;
        _customTerms = null;
        ShowTerms();
        RemoveLogo();
        ShowResult(copiesDeleted
            ? _loc.Get("handover.ui.forgotten")
            : _loc.Format("handover.ui.forgottenExceptCopies", SettingsBackup.Folder(UserDataFolder.Root)));
    }

    private void OnRemoveItem(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ManualItemRow row }) ManualItems.Remove(row);
    }

    private HandoverFormRequest ReadRequest(List<string> errors)
    {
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
            AssetTag = TxtAssetTag.Text.Trim(),
            ConnectedPeripherals = _connected,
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

        return request;
    }

    private void OnCreate(object sender, RoutedEventArgs e)
    {
        var errors = new List<string>();
        HandoverFormRequest request = ReadRequest(errors);
        SaveCommitment();
        string? templatePath = SelectedTemplatePath;
        errors.AddRange(HandoverFormRules.Validate(request, templatePath is null || File.Exists(templatePath), _detectedCount)
            .Select(k => _loc.Get(k)));
        if (errors.Count > 0)
        {
            ShowErrors(errors);
            if (request.RecipientName.Length == 0) TxtRecipientName.Focus();
            return;
        }

        try
        {
            Directory.CreateDirectory(_handoverDirectory);
            HandoverFormResult result = templatePath is null
                ? HandoverFormGenerator.GenerateStandard(_report, request, _branding, _customTerms, _handoverDirectory, _loc)
                : HandoverFormGenerator.Generate(_report, request, templatePath, _handoverDirectory, _loc);
            _lastDocxPath = result.DocxPath;
            Remember(request, templatePath);
            LoadRecords();

            TxtErrors.Visibility = Visibility.Collapsed;
            string done = _loc.Format("handover.ui.success", Path.GetFileName(result.DocxPath));
            ShowResult(result.RegisterUpdated ? done : done + Environment.NewLine + _loc.Get("handover.ui.registerBusy"));
            BtnOpenForm.Visibility = Visibility.Visible;
            BtnOpenFolder.Visibility = Visibility.Visible;
            BtnCreate.Visibility = Visibility.Collapsed; // one form per window, so a second click cannot double the register entry
            PanelForm.IsEnabled = false; // later changes would show in the preview but not in the saved form
            BtnOpenForm.Focus();
            App.Logger.Info("Handover", $"Handover form created ({result.Record.FormType}, {result.Record.Items.Count} items).");
        }
        catch (HandoverTemplateException ex)
        {
            App.Logger.Error("Handover", "Template rejected during form generation.", ex);
            ShowErrors([_loc.Get("handover.ui.template.invalid"), DescribeCodes(ex.Validation?.Errors ?? [])]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or System.Xml.XmlException)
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

    private void Remember(HandoverFormRequest request, string? templatePath)
    {
        _prefs.LastHandoverTemplate = Path.GetFileName(templatePath);
        _prefs.HandoverTechnicianName = NullIfEmpty(request.TechnicianName);
        _prefs.HandoverTechnicianTitle = NullIfEmpty(request.TechnicianTitle);
        _prefs.HandoverOrganization = NullIfEmpty(request.Organization);
        _prefs.HandoverDeliveryLocation = NullIfEmpty(request.DeliveryLocation);
        _prefs.Save();
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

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
            ShellLauncher.Open(_lastDocxPath);
        }
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        if (Directory.Exists(_handoverDirectory)) ShellLauncher.Open(_handoverDirectory);
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
