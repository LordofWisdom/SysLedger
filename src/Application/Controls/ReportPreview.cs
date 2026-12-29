using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.DataCollection;
using ITDeviceReporting.Reporting;
using ITDeviceReporting.Security;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ITDeviceReporting.App.Controls;

/// <summary>
/// Shows the PDF or web page of a report. It opens local report files only and answers every other request with
/// nothing.
/// </summary>
public sealed class ReportPreview : Grid, IDisposable
{
    public static readonly DependencyProperty EntryProperty = DependencyProperty.Register(
        nameof(Entry), typeof(ReportArchiveEntry), typeof(ReportPreview), new PropertyMetadata(null, (d, _) => ((ReportPreview)d).Show()));

    public static readonly DependencyProperty FolderProperty = DependencyProperty.Register(
        nameof(Folder), typeof(string), typeof(ReportPreview), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty PrefersWebPageProperty = DependencyProperty.Register(
        nameof(PrefersWebPage), typeof(bool), typeof(ReportPreview), new PropertyMetadata(false, (d, _) => ((ReportPreview)d).Show()));

    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
        nameof(Zoom), typeof(double), typeof(ReportPreview), new PropertyMetadata(1.0, (d, _) => ((ReportPreview)d).UseZoom()));

    private readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 320, Margin = new Thickness(20) };
    private WebView2? _view;
    private Task? _starting;
    private string? _allowed;
    private bool _failed;
    private bool _disposed;

    public ReportPreview()
    {
        _note.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        Children.Add(_note);
        Say("center.preview.placeholder");
        IsVisibleChanged += (_, _) => Show();
    }

    /// <summary>
    /// The browser finds no address at all. The filter below does not see every way out: a page that somebody put into the
    /// report folder could still use web sockets, beacons, event streams or WebRTC.
    /// </summary>
    internal const string NoNetwork = "--host-resolver-rules=\"MAP * ~NOTFOUND\" --webrtc-ip-handling-policy=disable_non_proxied_udp";

    /// <summary>Tests have no use for a browser; they check everything around it.</summary>
    internal static bool IsOff { get; set; }

    public ReportArchiveEntry? Entry
    {
        get => (ReportArchiveEntry?)GetValue(EntryProperty);
        set => SetValue(EntryProperty, value);
    }

    public string Folder
    {
        get => (string)GetValue(FolderProperty);
        set => SetValue(FolderProperty, value);
    }

    public bool PrefersWebPage
    {
        get => (bool)GetValue(PrefersWebPageProperty);
        set => SetValue(PrefersWebPageProperty, value);
    }

    public double Zoom
    {
        get => (double)GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    private void UseZoom()
    {
        if (_view?.CoreWebView2 is not null) _view.ZoomFactor = Zoom;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _view?.Dispose();
        GC.SuppressFinalize(this);
    }

    private async void Show()
    {
        try
        {
            await ShowAsync();
        }
        catch (Exception ex)
        {
            App.Logger.Warning("ReportCenter", $"Preview failed: {ex.GetType().Name}");
            Say("center.preview.unavailable");
        }
    }

    private async Task ShowAsync()
    {
        if (_disposed) return;
        string? file = FindFile();
        if (file is null)
        {
            Say(Entry is null ? "center.preview.placeholder" : "center.preview.missing");
            _allowed = null;
            _view?.CoreWebView2?.Navigate("about:blank");
            return;
        }

        if (!IsVisible) return;
        if (IsOff || _failed)
        {
            Say(IsOff ? "center.preview.loading" : "center.preview.unavailable");
            return;
        }

        if (_view?.CoreWebView2 is null) Say("center.preview.loading");
        await (_starting ??= StartAsync());
        if (_disposed || _failed || _view?.CoreWebView2 is not { } core || FindFile() is not { } current) return;
        string address = new Uri(Path.GetFullPath(current)).AbsoluteUri;
        _note.Visibility = Visibility.Collapsed;
        _view.Visibility = Visibility.Visible;
        UseZoom();
        if (address == _allowed) return;
        _allowed = address;
        core.Navigate(address);
    }

    private string? FindFile()
    {
        if (Entry is not { } entry) return null;
        string folder = Folder;
        bool prefersWebPage = PrefersWebPage;
        return NetworkFolder.Ask(folder, () =>
        {
            string? pdf = PathSecurity.IsAllowedReportFilePath(folder, entry.PdfPath, ".pdf") && PdfReportGenerator.IsValidPdfFile(entry.PdfPath) ? entry.PdfPath : null;
            string? html = PathSecurity.IsAllowedReportFilePath(folder, entry.HtmlPath, ".html") ? entry.HtmlPath : null;
            return prefersWebPage ? html ?? pdf : pdf ?? html;
        });
    }

    private void Say(string key)
    {
        BindingOperations.SetBinding(_note, TextBlock.TextProperty, new Binding($"[{key}]") { Source = Texts.Current, Mode = BindingMode.OneWay });
        _note.Visibility = Visibility.Visible;
        if (_view is not null) _view.Visibility = Visibility.Collapsed;
    }

    private async Task StartAsync()
    {
        var view = new WebView2 { Visibility = Visibility.Visible };
        _view = view;
        Children.Insert(0, view);
        try
        {
            string profile = Path.Combine(UserDataFolder.Root, ElevationHelper.IsAdministrator() ? "WebView2-Admin" : "WebView2-User");
            try
            {
                await OpenAsync(view, profile);
            }
            catch (Exception first) when (!_disposed)
            {
                App.Logger.Warning("ReportCenter", $"Primary WebView2 profile failed ({first.GetType().Name}); retrying with a folder for this session.");
                await OpenAsync(view, Path.Combine(UserDataFolder.Root, "WebView2-Session", $"p-{Environment.ProcessId}"));
            }

            if (!_disposed && view.CoreWebView2 is { } core) Protect(core);
        }
        catch (Exception ex)
        {
            _failed = true;
            App.Logger.Warning("ReportCenter", $"WebView2 initialization failed: {ex.GetType().Name}");
            Say("center.preview.unavailable");
        }
    }

    private static async Task OpenAsync(WebView2 view, string profile)
    {
        Directory.CreateDirectory(profile);
        var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = NoNetwork };
        await view.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, profile, options));
    }

    private void Protect(CoreWebView2 core)
    {
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;

        core.NavigationStarting += (_, e) => e.Cancel = !IsAllowed(e.Uri);
        core.FrameNavigationStarting += (_, e) => e.Cancel = true;
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.DownloadStarting += (_, e) => e.Cancel = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            string address = e.Request.Uri ?? string.Empty;
            bool harmless = address.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) ||
                            address.StartsWith("edge://", StringComparison.OrdinalIgnoreCase) ||
                            address.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase);
            if (!harmless && !IsAllowed(address)) e.Response = core.Environment.CreateWebResourceResponse(null, 403, "Blocked", string.Empty);
        };
    }

    private bool IsAllowed(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return false;
        if (address.Equals("about:blank", StringComparison.OrdinalIgnoreCase)) return true;
        return _allowed is not null &&
            (address.Equals(_allowed, StringComparison.OrdinalIgnoreCase) || address.StartsWith(_allowed + "#", StringComparison.OrdinalIgnoreCase));
    }
}
