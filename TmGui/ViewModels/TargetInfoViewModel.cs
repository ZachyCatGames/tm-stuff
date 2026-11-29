using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using TmGui.htcs;

namespace TmGui.ViewModels;

using System.Threading.Tasks;
using System.Collections.ObjectModel;
using Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

public partial class TargetInfoViewModel : ViewModelBase
{
    private TargetProxy.UserContext? targetCtx;
    
    [ObservableProperty]
    public partial string SerialNumber { get; private set; }
    
    [ObservableProperty]
    public partial string Address { get; private set; }
    
    [ObservableProperty]
    public partial string ConnectionType { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConnected))]
    [NotifyPropertyChangedFor(nameof(IsDisconnected))]
    [NotifyPropertyChangedFor(nameof(ConnOptionString))]
    public partial TargetStatus Status { get; set; } = TargetStatus.Disconnected;
    
    [ObservableProperty]
    public partial bool IsConnecting { get; private set; } = false;
    
    [ObservableProperty]
    public partial bool IsDisconnecting { get; private set; } = false;

    [ObservableProperty]
    public partial bool IsRefreshingPortList { get; private set; } = false;
    
    [ObservableProperty]
    public partial TargetResult ConnectResult { get; private set; } = TargetResult.Success;

    [ObservableProperty]
    public partial TargetResult PortRefreshResult { get; private set; } = TargetResult.Success;

    public bool IsConnected => Status == TargetStatus.Connected;
    public bool IsDisconnected => Status == TargetStatus.Disconnected;
    
    public string ConnOptionString => Status == TargetStatus.Disconnected ? "Connect" : "Disconnect";

    private readonly Dictionary<string, HtcsEntryViewModel> htcsEntriesDict = new();
    public ObservableCollection<HtcsEntryViewModel> HtcsEntries { get; private set; } = new();

    private Task?                   htcsLoopTask;
    private CancellationTokenSource htcsLoopCts = new();

    public TargetInfoViewModel()
    {
        this.Status = TargetStatus.Invalid;
    }

    public void Update(TargetInfo info)
    {
        /* Copy infos over. */
        SerialNumber   = info.SerialNumber;
        Address        = info.Address;
        ConnectionType = info.ConnectionType;
        Status         = info.Status;
    }
    
    /* NOTE: Connect/Disconnect don't update the target status, the parent
     * manager class _should_ receive a connect/disconnect event and update
     * this instance. */
    public async Task ConnectAsync()
    {
        string serial = SerialNumber;
        ConnectionList connList = ConnectionList.Get();
        
        /* Set connecting flag. */
        IsConnecting = true;
        
        /* If this target is already connected (shouldn't be possible?), do nothing. */
        if (connList.IsConnected(serial))
        {
            IsConnecting = false;
            return;
        }
        
        /* Attempt to connect to the target. */
        TargetProxy targ = new(serial);
        var (result, info) = await targ.ConnectAsync();
        
        /* Update connection result. */
        ConnectResult = result;
        
        /* If successful, register the connection. */
        if (result == TargetResult.Success)
        {
            connList.Register(serial, targ);
            Update(info);
        }

        /* We're done connecting, indicate so. */
        IsConnecting = false;
    }

    public async Task DisconnectAsync()
    {
        string serial = SerialNumber;
        ConnectionList connList = ConnectionList.Get();
        
        /* Signal that we're disconnecting. */
        IsDisconnecting = true;
        
        /* If this target is already disconnected, do nothing. */
        if (!connList.IsConnected(serial))
        {
            IsDisconnecting = false;
            return;
        }
        
        /* Get the proxy object. */
        TargetProxy? targ = connList.GetTarget(serial);
        Debug.Assert(targ != null);
    
        /* Actually disconnect. */
        await targ.DisconnectAsync();

        /* We're done disconnecting, indicate so. */
        IsDisconnecting = false;
    }

    private async Task OnConnectedAsync(TargetInfo info)
    {
        string serial = SerialNumber;
        ConnectionList connList = ConnectionList.Get();
        
        /* Create & register a target proxy object. */
        TargetProxy targ = new(serial);
        connList.Register(serial, targ);
        Update(info);
        
        /* Construct a user context. */
        var (res, ctx) = await targ.InitializeUserContextAsync(TargetContextFlags.HTCS);
        if (res != TargetResult.Success)
            return;
        
        /* Assign the user context. */
        this.targetCtx = ctx;

        /* Start the htcs event loop. */
        this.htcsLoopCts  = new();
        this.htcsLoopTask = this.HtcsEventLoop();
    }
    
    private async Task OnDisconnectedAsync()
    {
        string serial = SerialNumber;
        ConnectionList connList = ConnectionList.Get();
        
        /* Cancel the htcs event loop. */
        if (this.htcsLoopTask != null)
        {
            await this.htcsLoopCts.CancelAsync();
            await this.htcsLoopTask;
        }

        /* Clear the port list. */
        this.htcsEntriesDict.Clear();
        this.HtcsEntries.Clear();
        
        /* Unregister ourself. */
        connList.Unregister(serial);
    }
    
    public async Task OnTargetEvent(TargetEventType type, TargetInfo info)
    {
        var status = info.Status;
        if (status == this.Status)
            return;

        /* Update our status. */
        this.Update(info);
        
        switch (status)
        {
            case TargetStatus.Disconnected:
            {
                await this.OnDisconnectedAsync();
                break;
            }
            case TargetStatus.Connected:
            {
                await this.OnConnectedAsync(info);
                break;
            }
            default: break;
        }
    }

    private void OnPortAdded(PortInfo info)
    {
        /* Drop it if we already have a port w/ this name. */
        if (this.htcsEntriesDict.ContainsKey(info.PortName))
            return;
                
        /* Construct a new port entry and register it. */
        var entry = new HtcsEntryViewModel(info);
        this.htcsEntriesDict.Add(info.PortName, entry);
        this.HtcsEntries.Add(entry);
    }

    private void OnPortRemoved(PortInfo info)
    {
        /* Drop if we don't have this port registered. */
        if (!this.htcsEntriesDict.TryGetValue(info.PortName, out var entry))
            return;
        
        /* Remove the port. */
        this.htcsEntriesDict.Remove(info.PortName);
        this.HtcsEntries.Remove(entry);
    }
    
    public async Task HtcsEventLoop()
    {
        while (true)
        {
            var ctx = this.targetCtx;
            if (ctx == null)
                return;
            
            /* Wait for an update... */
            var (res, ev) = await ctx.GetPortEventAsync(this.htcsLoopCts.Token);
            if (res == TargetResult.OperationCanceled)
                return;

            if (ev == null)
                continue;

            if (ev.Type == PortEventType.Added)
            {
                this.OnPortAdded(ev.Info);
            }
            else if (ev.Type == PortEventType.Removed)
            {
                this.OnPortRemoved(ev.Info);
            }

        }
    }
}