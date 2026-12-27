using System;
using CommunityToolkit.Mvvm.ComponentModel;
using TmGui.Services;
using TmGui.Services.MessageBox;
using TmGui.Services.Rpc;

namespace TmGui.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public TargetListViewModel TargetList { get; init; }

    public MainViewModel(TargetConnectionManager manager, IMessageBoxFactory msgFactory)
    {
        TargetList = new TargetListViewModel(manager, msgFactory);
    }
    
    [ObservableProperty] public partial string Greeting { get; set; } = "Welcome to Avalonia!";
}