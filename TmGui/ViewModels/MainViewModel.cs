using System;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using TmGui.Services;

namespace TmGui.ViewModels;

public partial class MainViewModel : ViewModelBase, IDisposable
{
    public TargetListViewModel TargetList { get; init; }

    public MainViewModel(TargetManagerProxy proxy, IRetryDialogueCreator retryCreator)
    {
        TargetList = new TargetListViewModel(proxy, retryCreator);
    }

    public void Dispose()
    {
        this.TargetList.Dispose();
    }
    
    [ObservableProperty] public partial string Greeting { get; set; } = "Welcome to Avalonia!";
}