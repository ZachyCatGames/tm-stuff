using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TmGui.Services;
using Microsoft.VisualBasic;

namespace TmGui.ViewModels;

public partial class MessageBoxViewModel : ViewModelBase
{
    private readonly Func<Task> closeAction;

    [ObservableProperty]
    public partial string Message { get; set; }

    public Interaction<int, int> CloseWindowInteraction { get; } = new();

    public MessageBoxViewModel(string message, Func<Task> closeAction)
    {
        this.Message= message;
        this.closeAction = closeAction;
    }

    [RelayCommand]
    private async Task Close()
    {
        Task _ = this.closeAction();
        await this.CloseWindowInteraction.HandleAsync(0);
    }
}