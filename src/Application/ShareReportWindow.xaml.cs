using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Core.Services;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;
using Microsoft.Win32;

namespace ITDeviceReporting.App;

/// <summary>
/// Gives one report to somebody else: as a file to paste into a chat or mail, as a saved copy, or as a masked copy.
/// The program itself sends nothing.
/// </summary>
public partial class ShareReportWindow : Window
{
    private readonly ILocalizer _loc;
    private readonly ReportArchiveEntry _entry;
    private readonly string _archiveRoot;
    private readonly bool _alreadyMasked;
    private string? _maskedPath;
    private string _maskedName = string.Empty;

    /// <summary>The file that is sent, or null when the report has neither a PDF nor an HTML file.</summary>
    private readonly string? _original;

    public ShareReportWindow(ILocalizer localizer, ReportArchiveEntry entry, string archiveRoot)
    {
        _loc = localizer;
        _entry = entry;
        _archiveRoot = archiveRoot;
        _original = ShareableFile(entry, archiveRoot);

        InitializeComponent();
        ThemeManager.AttachTitleBarTheme(this);

        bool hasJson = PathSecurity.IsAllowedReportFilePath(archiveRoot, entry.JsonPath, ".json");
        FullDeviceReport? saved = hasJson ? ReportDiffService.TryLoadJsonReport(entry.JsonPath, App.Logger) : null;
        _alreadyMasked = saved?.IsMasked == true;

        Title = _loc.Get("share.title");
        TxtHeading.Text = _loc.Get("share.title");
        TxtReportName.Text = entry.DisplayName;
        TxtCopyTitle.Text = _loc.Get("share.copy.title");
        TxtCopyHint.Text = _loc.Get("share.copy.hint");
        BtnCopy.Content = _loc.Get("share.copy.button");
        TxtMailTitle.Text = _loc.Get("share.mail.title");
        TxtMailHint.Text = _loc.Get("share.mail.hint");
        BtnMail.Content = _loc.Get("share.mail.button");
        TxtSaveTitle.Text = _loc.Get("share.save.title");
        TxtSaveHint.Text = _loc.Get("share.save.hint");
        BtnSave.Content = _loc.Get("share.save.button");
        TxtFolderTitle.Text = _loc.Get("share.folder.title");
        TxtFolderHint.Text = _loc.Get("share.folder.hint");
        BtnFolder.Content = _loc.Get("share.folder.button");
        BtnClose.Content = _loc.Get("share.close");

        TglHideIdentity.IsChecked = _alreadyMasked;
        TglHideIdentity.IsEnabled = saved is not null && !_alreadyMasked;
        TxtHideIdentityHint.Text = _loc.Get(_alreadyMasked ? "share.mask.already" : saved is null ? "share.mask.unavailable" : "share.mask.hint");
        ShowMaskState();
        Loaded += (_, _) => BtnCopy.Focus();
    }

    /// <summary>The PDF, because everybody can open it; the HTML file when there is no PDF.</summary>
    public static string? ShareableFile(ReportArchiveEntry? entry, string archiveRoot)
    {
        if (entry is null) return null;
        if (PathSecurity.IsAllowedReportFilePath(archiveRoot, entry.PdfPath, ".pdf")) return entry.PdfPath;
        return PathSecurity.IsAllowedReportFilePath(archiveRoot, entry.HtmlPath, ".html") ? entry.HtmlPath : null;
    }

    /// <summary>Opens the window, or says that the files of the report are gone.</summary>
    public static bool ShowFor(DependencyObject owner, ILocalizer localizer, ReportArchiveEntry? entry, string archiveRoot)
    {
        if (ShareableFile(entry, archiveRoot) is null)
        {
            AppDialog.Inform(owner, localizer, localizer.Get("share.title"), localizer.Get("center.missingFileWarn"), DialogKind.Warning);
            return false;
        }

        new ShareReportWindow(localizer, entry!, archiveRoot) { Owner = GetWindow(owner) }.ShowDialog();
        return true;
    }

    private void OnHideIdentityChanged(object sender, RoutedEventArgs e)
    {
        ShowMaskState();
        PanelStatus.Visibility = Visibility.Hidden;
    }

    private void ShowMaskState()
    {
        string label = _loc.Get("share.mask.label");
        TglHideIdentity.Content = _loc.Format(TglHideIdentity.IsChecked == true ? "home.toggle.on" : "home.toggle.off", label);
        System.Windows.Automation.AutomationProperties.SetName(TglHideIdentity, label);
    }

    /// <summary>The file to send. The masked copy is made when it is needed for the first time.</summary>
    private async Task<string?> PrepareFileAsync()
    {
        bool mask = TglHideIdentity.IsChecked == true && !_alreadyMasked;
        if (!mask) return _original;
        if (_maskedPath is not null && File.Exists(_maskedPath)) return _maskedPath;

        SetBusy(true);
        try
        {
            string path = await Task.Run(() => MaskedReportCopy.Create(_archiveRoot, _entry.JsonPath, logger: App.Logger));
            _maskedPath = path;
            _maskedName = Path.GetFileNameWithoutExtension(path);
            return path;
        }
        catch (Exception ex)
        {
            // Never fall back to the original: it shows what the person wanted to hide
            App.Logger.Error("Share", "The masked copy could not be created.", ex);
            ShowStatus("share.mask.failed", isError: true);
            return null;
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        foreach (Button button in new[] { BtnCopy, BtnMail, BtnSave, BtnFolder }) button.IsEnabled = !busy;
        TglHideIdentity.IsEnabled = !busy;
        Cursor = busy ? Cursors.Wait : null;
        if (busy) ShowStatus("share.mask.running", isError: false);
    }

    private async void OnCopy(object sender, RoutedEventArgs e)
    {
        if (await PrepareFileAsync() is not { } file) return;
        bool copied = await CopyAsync(file);
        ShowStatus(copied ? "share.copy.done" : "share.copy.failed", isError: !copied);
    }

    private async void OnMail(object sender, RoutedEventArgs e)
    {
        if (await PrepareFileAsync() is not { } file) return;
        bool copied = await CopyAsync(file);
        string name = file == _maskedPath ? _maskedName : _entry.DisplayName;
        bool opened = ShellLauncher.OpenMailDraft(_loc.Format("share.mail.subject", name), _loc.Get("share.mail.body"));
        ShowStatus(!opened ? "share.mail.failed" : copied ? "share.mail.done" : "share.copy.failed", isError: !opened || !copied);
    }

    private async void OnSaveCopy(object sender, RoutedEventArgs e)
    {
        if (await PrepareFileAsync() is not { } file) return;
        string extension = Path.GetExtension(file);
        var dialog = new SaveFileDialog
        {
            Title = _loc.Get("share.save.button"),
            FileName = Path.GetFileName(file),
            DefaultExt = extension,
            Filter = $"{extension.TrimStart('.').ToUpper(CultureInfo.InvariantCulture)}|*{extension}",
            InitialDirectory = ElevationHelper.ResolveDefaultDesktopDirectory(),
        };
        if (dialog.ShowDialog(this) != true)
        {
            PanelStatus.Visibility = Visibility.Hidden;
            return;
        }

        try
        {
            if (!PathSecurity.IsSameFile(file, dialog.FileName)) File.Copy(file, dialog.FileName, overwrite: true);
            ShowStatus("share.save.done", isError: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            App.Logger.Error("Share", "The copy could not be saved.", ex);
            ShowStatus("error.outputNotWritable", isError: true);
        }
    }

    private async void OnShowInFolder(object sender, RoutedEventArgs e)
    {
        if (await PrepareFileAsync() is not { } file) return;
        if (!ShellLauncher.ShowInFolder(file)) ShowStatus("center.missingFileWarn", isError: true);
        else PanelStatus.Visibility = Visibility.Hidden;
    }

    /// <summary>Another program can hold the clipboard for a moment, so one failure is not the end.</summary>
    private static async Task<bool> CopyAsync(string file)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetFileDropList(new StringCollection { file });
                return true;
            }
            catch (Exception ex) when (ex is ExternalException or Win32Exception)
            {
                await Task.Delay(120);
            }
        }

        App.Logger.Warning("Share", "The clipboard is in use by another program.");
        return false;
    }

    private void ShowStatus(string key, bool isError)
    {
        PanelStatus.SetResourceReference(Border.BackgroundProperty, isError ? "BadgeAmberBgBrush" : "BadgeGreenBgBrush");
        TxtStatus.SetResourceReference(TextBlock.ForegroundProperty, isError ? "BadgeAmberFgBrush" : "BadgeGreenFgBrush");
        TxtStatus.Text = _loc.Get(key);
        PanelStatus.Visibility = Visibility.Visible;
    }
}
