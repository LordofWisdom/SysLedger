using System.Windows.Controls;
using System.Windows.Input;
using ITDeviceReporting.App.ViewModels;

namespace ITDeviceReporting.App.Views;

public partial class ReportsPage : UserControl
{
    public ReportsPage() => InitializeComponent();

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Two quick clicks on the check box tick it twice; they do not open the report
        if (e.ChangedButton != MouseButton.Left || Mouse.DirectlyOver is not System.Windows.DependencyObject over || IsInCheckBox(over)) return;
        if (DataContext is MainViewModel model && sender is ListBoxItem { DataContext: ReportItem item } && model.OpenCommand.CanExecute(item)) model.OpenCommand.Execute(item);
    }

    private static bool IsInCheckBox(System.Windows.DependencyObject? element)
    {
        for (; element is System.Windows.Media.Visual; element = System.Windows.Media.VisualTreeHelper.GetParent(element))
        {
            if (element is CheckBox) return true;
        }

        return false;
    }
}
