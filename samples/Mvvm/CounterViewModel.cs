using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Mvvm;

public sealed class CounterViewModel : INotifyPropertyChanged
{
    private string _name = "World";
    private int _count;

    public CounterViewModel() => IncrementCommand = new RelayCommand(() => Count++);

    public event PropertyChangedEventHandler? PropertyChanged;

    public ICommand IncrementCommand { get; }

    public string Name
    {
        get => _name;
        set { _name = value; Changed(); Changed(nameof(Greeting)); }
    }

    public string Greeting => $"Hello, {Name}!";

    public int Count
    {
        get => _count;
        set { _count = value; Changed(); }
    }

    private void Changed([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class RelayCommand(Action execute) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute();
}
