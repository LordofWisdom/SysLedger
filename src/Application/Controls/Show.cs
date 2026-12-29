using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace ITDeviceReporting.App.Controls;

/// <summary>
/// Shows an element for certain values of a property: <c>Visibility="{s:Show Page, Home|Options}"</c>.
/// Without values it asks whether there is something to show; "!" turns the question around. See <see cref="ShowIf"/>.
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class ShowExtension : MarkupExtension
{
    public ShowExtension(string path) => Path = path;

    public ShowExtension(string path, string values)
    {
        Path = path;
        Values = values;
    }

    [ConstructorArgument("path")]
    public string Path { get; set; }

    [ConstructorArgument("values")]
    public string? Values { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new Binding(Path) { Converter = ShowIf.Instance, ConverterParameter = Values, Mode = BindingMode.OneWay };

        // Without data an element stays hidden; a check mark that asks the same question is simply not set
        if ((serviceProvider.GetService(typeof(IProvideValueTarget)) as IProvideValueTarget)?.TargetProperty is DependencyProperty { PropertyType: var type } && type == typeof(Visibility)) binding.FallbackValue = Visibility.Collapsed;
        return binding.ProvideValue(serviceProvider);
    }
}
