using System;
using System.Diagnostics;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;
using TmGui.Services;
using TmGui.Services.MessageBox;

namespace TmGui.ViewModels;

using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

public partial class TargetListViewModel : ViewModelBase, IDisposable
{
    private ITargetManager managerProxy;
    private ITargetManager.IUserContext managerCtx;
    
    private ConnectionList connList;

    private IMessageBoxFactory msgFactory;

    public ObservableCollection<TargetInfoViewModel> Targets { get; private set; } = new();
    private Dictionary<string, TargetInfoViewModel> targetMap = new();
    
    [ObservableProperty]
    public partial TargetInfoViewModel SelectedTarget { get; set; }
    
    [ObservableProperty]
    public partial TargetResult LastRefreshResult { get; private set; }
    
    [ObservableProperty]
    public partial TargetResult ConnectResult { get; private set; }

    [ObservableProperty]
    public partial bool IsRefreshing { get; private set; }

    [ObservableProperty]
    public partial bool IsConnecting { get; private set; }
    
    [ObservableProperty]
    public partial bool IsDisconnecting { get; private set; }


    public TargetListViewModel(ITargetManager proxy, IMessageBoxFactory msgFactory)
    {
        /* Init values. */
        managerProxy      = proxy;
        Targets           = new();
        LastRefreshResult = TargetResult.Success;
        IsRefreshing      = false;
        connList          = ConnectionList.Get();
        this.msgFactory = msgFactory;
        
        /* Start update loop. */
        _ = StartUpdateLoops();
    }

    public void Dispose()
    {
        foreach (var target in this.Targets)
            target.Dispose();
        this.managerCtx.Dispose();
    }

    private async Task StartUpdateLoops()
    {
        /* Create a manager context. */
        managerCtx = await managerProxy.InitializeUserContextAsync(ManagerContextFlags.TargetEvent | ManagerContextFlags.TargetDiscover);

        _ = TargetEventLoop();
        _ = DiscoverLoop();
    }

    private async Task TargetEventLoop()
    {
        while (true)
        {
            /* Wait for an update... */
            var ev = await managerCtx.GetTargetUpdateAsync();
            
            Debug.WriteLine("sn={0}, status={1}", ev.Info.SerialNumber, ev.Info.Status);
            
            /* Check if we already have it. */
            if (targetMap.ContainsKey(ev.Info.SerialNumber))
            {
                var targ = targetMap[ev.Info.SerialNumber];
                
                /* Update the preexisting target. */
                targ.OnTargetEvent(ev.EventType, ev.Info);
            }
            else
            {
                /* Otherwise, create a new target entry. */
                var targ = new TargetInfoViewModel(this.managerProxy, this.msgFactory);
                await targ.OnTargetEvent(ev.EventType, ev.Info);
                Targets.Add(targ);
                targetMap.Add(ev.Info.SerialNumber, targ);
            }
        }
    }

    private async Task DiscoverLoop()
    {
        while (true)
        {
            /* Wait for an update... */
            var ev = await managerCtx.DiscoverTargetAsync();
            
            /* Check if we already have it. */
            if (targetMap.ContainsKey(ev.Info.SerialNumber))
            {
                /* Update the preexisting target. */
                var targ = targetMap[ev.Info.SerialNumber];
                //targ.OnTargetEvent()
            }
            else
            {
                /* Otherwise, create a new target entry. */
                var targ = new TargetInfoViewModel(this.managerProxy, this.msgFactory);
                await targ.OnTargetEvent(TargetEventType.Disconnected, ev.Info);
                Targets.Add(targ);
                targetMap.Add(ev.Info.SerialNumber, targ);
            }
        }
    }

    private async Task ConnectImpl(TargetInfoViewModel target)
    {
        /* Set connecting flag. */
        IsConnecting = true;
        
        /* Ask the target to connect. */
        await target.ConnectAsync();

        /* We're done connecting, indicate so. */
        ConnectResult = target.ConnectResult;
        IsConnecting = false;
    }

    private async Task DisconnectImpl(TargetInfoViewModel target)
    {
        /* Set disconnecting flag. */
        IsDisconnecting = true;
        
        /* Ask the target to disconnect. */
        await target.DisconnectAsync();
        
        /* We're done disconnecting, indicate so. */
        IsDisconnecting = false;
    }
    
    [RelayCommand]
    private async Task Connect()
    {
        var sel = SelectedTarget;

        /* Connect or disconnect depending on the target's status. */
        if (sel.IsConnected)
        {
            await DisconnectImpl(sel);
        }
        else
        {
            await ConnectImpl(sel);
        }
    }
}