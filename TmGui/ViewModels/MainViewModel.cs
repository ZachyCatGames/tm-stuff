using System;
using CommunityToolkit.Mvvm.ComponentModel;
using TmGui.Services.MessageBox;
using TmGui.Services.Rpc;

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