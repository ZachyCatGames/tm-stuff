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

public partial class TargetListViewModel : ViewModelBase
{
    private TargetConnectionManager manager;

    private IMessageBoxFactory msgFactory;

    public ObservableCollection<TargetInfoViewModel> Targets { get; private set; } = new();
    private Dictionary<string, TargetInfoViewModel> targetMap = new();
    
    [ObservableProperty]
    public partial TargetInfoViewModel? SelectedTarget { get; set; } = null;
    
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
        this.manager.RegisterTargetEventHandler(this.TargetEventHandler);
        this.manager.RegisterTargetDiscoveryHandler(this.TargetDiscoveredEventHandler);
        this.manager.TargetConnectionFailureEvent += this.TargetConnectionFailureEvent;
    }

    private void TargetEventHandler(TargetConnection conn, TargetEventType type, TargetInfo info)
    {
        Debug.WriteLine("sn={0}, status={1}", info.SerialNumber, info.Status);

        /* Check if we already have it. */
        if (targetMap.ContainsKey(info.SerialNumber))
        {
            var targ = targetMap[info.SerialNumber];
            
            /* Update the preexisting target. */
            targ.OnTargetEvent(conn, type, info);
        }
        else
        {
            /* Otherwise, create a new target entry. */
            var targ = new TargetInfoViewModel(info, this.msgFactory);
            targ.OnTargetEvent(conn, type, info);
            Targets.Add(targ);
            targetMap.Add(info.SerialNumber, targ);
        }

        //if (type == TargetEventType.Connected)
        //    this.manager.Test();
    }

    private void TargetDiscoveredEventHandler(TargetInfo info)
    {
        /* Check if we already have it. */
        if (!targetMap.ContainsKey(info.SerialNumber))
        {
            /* Otherwise, create a new target entry. */
            Debug.Assert(info.Status == TargetStatus.Disconnected); // TODO
            var targ = new TargetInfoViewModel(info, this.msgFactory);
            Targets.Add(targ);
            targetMap.Add(info.SerialNumber, targ);
        }
    }

    private void TargetConnectionFailureEvent(TargetConnection conn, string message)
    {
        /* Display the message. */
        string msgFormatted = string.Format("Failed to connect to {0}:\n\n{1}", conn.Info.SerialNumber, message);
        this.msgFactory.DisplayMessageBox(msgFormatted, async () => {});
    }

    private async Task ConnectImpl(TargetInfoViewModel target)
    {
        /* Ask the target to connect. */
        await manager.ConnectToTarget(target.SerialNumber, true);
    }

    private async Task DisconnectImpl(TargetInfoViewModel target)
    {
        /* Ask the target to disconnect. */
        await manager.DisconnectTargetAsync(target.SerialNumber);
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