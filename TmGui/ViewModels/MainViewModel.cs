using System;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using TmGui.Services;
using TmGui.Services.MessageBox;

namespace TmGui.ViewModels;

public partial class MainViewModel : ViewModelBase, IDisposable
{
    public TargetListViewModel TargetList { get; init; }

    public MainViewModel(TargetManagerProxy proxy, IMessageBoxFactory msgFactory)
    {
        TargetList = new TargetListViewModel(proxy, msgFactory);
    }

    public void Dispose()
    {
        this.TargetList.Dispose();
    }
    
    [ObservableProperty] public partial string Greeting { get; set; } = "Welcome to Avalonia!";
}