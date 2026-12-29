using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Markup;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App.Controls;

/// <summary>The texts of the current language for bindings; all of them change at once with the language.</summary>
public sealed class Texts : INotifyPropertyChanged
{
    private ILocalizer? _localizer;

    public static Texts Current { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => _localizer?.Get(key) ?? key;

    public void Use(ILocalizer localizer)
    {
        _localizer = localizer;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));
    }
}

/// <summary>A text by its key: <c>{s:T home.title}</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string key) : MarkupExtension
{
    [ConstructorArgument("key")]
    public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Texts.Current, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
