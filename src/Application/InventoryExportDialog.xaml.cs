using System.Windows;
using ITDeviceReporting.Core.Inventory;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App;

/// <summary>Asks which inventory file(s) to write for the reports selected in the Report Center.</summary>
public partial class InventoryExportDialog : Window
{
    public InventoryExportFormat SelectedFormat { get; private set; } = InventoryExportFormat.Both;

    public InventoryExportDialog(ILocalizer loc, int selectedReports)
    {
        InitializeComponent();
        ThemeManager.AttachTitleBarTheme(this);
        Title = loc.Get("inventory.ui.title");
        TxtPrompt.Text = loc.Format("inventory.ui.prompt", selectedReports);
        TxtFormatLabel.Text = loc.Get("inventory.ui.format");
        RdoBoth.Content = loc.Get("inventory.ui.format.both");
        RdoSnipeIt.Content = loc.Get("inventory.ui.format.snipeit");
        RdoJson.Content = loc.Get("inventory.ui.format.json");
        BtnCancel.Content = loc.Get("uac.cancel");
        BtnExport.Content = loc.Get("inventory.ui.export");
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        SelectedFormat = RdoSnipeIt.IsChecked == true ? InventoryExportFormat.SnipeIt
            : RdoJson.IsChecked == true ? InventoryExportFormat.Json
            : InventoryExportFormat.Both;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
