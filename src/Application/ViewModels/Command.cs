using System.Windows.Input;

namespace ITDeviceReporting.App.ViewModels;

/// <summary>A button action. WPF asks again whether it is possible after every input.</summary>
public sealed class Command(Action<object?> run, Func<object?, bool>? possible = null) : ICommand
{
    public Command(Action run, Func<bool>? possible = null)
        : this(_ => run(), possible is null ? null : _ => possible())
    {
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => possible?.Invoke(parameter) ?? true;

    public void Execute(object? parameter)
    {
        if (CanExecute(parameter)) run(parameter);
    }
}

public abstract class Observable : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    protected void Changed([System.Runtime.CompilerServices.CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Changed(name);
        return true;
    }
}
