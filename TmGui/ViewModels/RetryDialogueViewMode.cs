using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.VisualBasic;
using TmGui.Services;

namespace TmGui.ViewModels;

public partial class RetryDialogueViewModel : ViewModelBase
{
    private readonly Func<Task> retryAction;
    private readonly Func<Task> cancelAction;

    [ObservableProperty]
    public partial string Message { get; set; }

    public Interaction<int, int> CloseWindowInteraction { get; } = new();

    public RetryDialogueViewModel(string message, Func<Task> retryAction, Func<Task> cancelAction)
    {
        this.Message = message;
        this.retryAction = retryAction;
        this.cancelAction = cancelAction;
    }

    [RelayCommand]
    private async Task Retry()
    {
        await this.retryAction();
        await this.CloseImpl();
    }

    [RelayCommand]
    private async Task Cancel()
    {
        await cancelAction();
        await this.CloseImpl();
    }

    private async Task CloseImpl()
    {
        await this.CloseWindowInteraction.HandleAsync(0); 
    }
}