

using System;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace TmGui.Services;

// based on https://github.com/AvaloniaUI/Avalonia.Samples/blob/main/src/Avalonia.Samples/ViewInteraction/MvvmDialogSample/Core/Interaction.cs
public class Interaction<TInput, TOutput> : IDisposable, ICommand
{
    private Func<TInput, Task<TOutput>>? handler;

    public event EventHandler? CanExecuteChanged;

    public Task<TOutput> HandleAsync(TInput input)
    {
        if (this.handler == null)
            throw new InvalidOperationException("Handler isn't assigned");
        return this.handler(input);
    }

    public IDisposable RegisterHandler(Func<TInput, Task<TOutput>> handler)
    {
        if (this.handler != null)
            throw new InvalidOperationException("Handler is already assigned");
        
        this.handler = handler;
        if (this.CanExecuteChanged != null)
            this.CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        
        return this;
    }

    public void Dispose() => this.handler = null;

    public bool CanExecute(object? parameter) => this.handler != null;
    public void Execute(object? parameter)
    {
        if (parameter is not TInput input)
            throw new InvalidOperationException("Handler isn't assigned");
        this.HandleAsync(input);
    }
}