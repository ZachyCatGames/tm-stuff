using System;
using System.Diagnostics;
using TmGui.Services;
using TmGui.Services.MessageBox;
using TmGui.Services.Rpc;

namespace TmGui.ViewModels;

using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

public partial class TargetListViewModel : ViewModelBase, IDisposable
{
    private TargetConnectionManager manager;

    private IMessageBoxFactory msgFactory;

    public ObservableCollection<TargetInfoViewModel> Targets { get; private set; } = new();
    private Dictionary<string, TargetInfoViewModel> targetMap = new();
    
    [ObservableProperty]
    public partial TargetInfoViewModel SelectedTarget { get; set; }
    
    [ObservableProperty]
    public partial TargetResult LastRefreshResult { get; private set; }

    [ObservableProperty]
    public partial bool IsRefreshing { get; private set; }

    [ObservableProperty]
    public partial bool IsConnecting { get; private set; }
    
    [ObservableProperty]
    public partial bool IsDisconnecting { get; private set; }


    public TargetListViewModel(TargetConnectionManager proxy, IMessageBoxFactory msgFactory)
    {
        /* Init values. */
        manager           = proxy;
        Targets           = new();
        LastRefreshResult = TargetResult.Success;
        IsRefreshing      = false;
        this.msgFactory = msgFactory;

        /* Register event handlers. */
        this.manager.TargetUpdateEvent += this.TargetEventHandler;
        this.manager.TargetDiscoveredEvent += this.TargetDiscoveredEventHandler;
    }

    public void Dispose()
    {
        foreach (var target in this.Targets)
            target.Dispose();
    }

    private void TargetEventHandler(TargetConnection conn, TargetEventType type, TargetInfo info)
    {
        Debug.WriteLine("sn={0}, status={1}", info.SerialNumber, info.Status);

        /* Check if we already have it. */
        if (targetMap.ContainsKey(info.SerialNumber))
        {
            var targ = targetMap[info.SerialNumber];
            
            /* Update the preexisting target. */
            targ.OnTargetEvent(type, info);
        }
        else
        {
            /* Otherwise, create a new target entry. */
            var targ = new TargetInfoViewModel(conn, this.msgFactory);
            targ.OnTargetEvent(type, info);
            Targets.Add(targ);
            targetMap.Add(info.SerialNumber, targ);
        }
    }

    private void TargetDiscoveredEventHandler(TargetInfo info)
    {
        /* Check if we already have it. */
        if (!targetMap.ContainsKey(info.SerialNumber))
        {
            /* Otherwise, create a new target entry. */
            var targ = new TargetInfoViewModel(this.managerProxy, this.msgFactory); // TODO
            targ.OnTargetEvent(TargetEventType.Disconnected, info);
            Targets.Add(targ);
            targetMap.Add(info.SerialNumber, targ);
        }
    }

    private async Task ConnectImpl(TargetInfoViewModel target)
    {
        /* Ask the target to connect. */
        await manager.ConnectToTarget(target.SerialNumber, true);
    }

    private async Task DisconnectImpl(TargetInfoViewModel target)
    {
        /* Ask the target to disconnect. */
        await manager.DisconnectTarget(target.SerialNumber);
    }
    
    [RelayCommand]
    private async Task Connect()
    {
        var sel = SelectedTarget;

        /* Connect or disconnect depending on the target's status. */
        if (sel.IsConnected)
            await DisconnectImpl(sel);
        else
            await ConnectImpl(sel);
    }
}