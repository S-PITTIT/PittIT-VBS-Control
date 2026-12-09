using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using PittIT.VbsControl.Models;

namespace PittIT.VbsControl.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}

public sealed class RelayCommand(Func<object?, Task> execute, Func<bool>? canExecute = null) : ICommand
{
    public RelayCommand(Action execute, Func<bool>? canExecute = null)
        : this(_ => { execute(); return Task.CompletedTask; }, canExecute) { }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
    public async void Execute(object? parameter) => await execute(parameter);
}

/// <summary>Zeile der Übersicht.</summary>
public sealed record CheckRow(string Title, string Actual, string Expected, Health Health, string Hint);

/// <summary>Schalter für eine Komponente oder ein Windows-Feature.</summary>
public sealed class ToggleItem : ObservableObject
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public bool IsFeature { get; init; }
    public bool BlocksVtx { get; init; }

    private bool _currentOn;
    public bool CurrentOn
    {
        get => _currentOn;
        set { if (Set(ref _currentOn, value)) OnPropertyChanged(nameof(Changed)); }
    }

    private bool _desiredOn;
    public bool DesiredOn
    {
        get => _desiredOn;
        set { if (Set(ref _desiredOn, value)) OnPropertyChanged(nameof(Changed)); }
    }

    private bool _available = true;
    public bool Available { get => _available; set => Set(ref _available, value); }

    private string _stateText = "";
    public string StateText { get => _stateText; set => Set(ref _stateText, value); }

    private Health _health;
    public Health Health { get => _health; set => Set(ref _health, value); }

    public bool Changed => Available && CurrentOn != DesiredOn;
}
