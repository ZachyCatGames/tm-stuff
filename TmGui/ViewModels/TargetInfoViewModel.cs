using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using TmGui.Htcs;
using TmGui.Services;
using TmLibrary;

namespace TmGui.ViewModels;

using System.Threading.Tasks;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TmGui.Views;

public partial class TargetInfoViewModel : ViewModelBase, IDisposable
{
    private ITargetManager manager;
    
    private ITarget.IUserContext? targetCtx;

    private ICommandShell? shell = null;
    private IPEndPoint?    shellIp = null;
    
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
    
    public bool IsShellAttached => this.shell != null;

    public bool IsConnected => Status == TargetStatus.Connected;
    public bool IsDisconnected => Status == TargetStatus.Disconnected;
    
    public string ConnOptionString => Status == TargetStatus.Disconnected ? "Connect" : "Disconnect";

    private readonly Dictionary<string, HtcsEntryViewModel> htcsEntriesDict = new();
    public ObservableCollection<HtcsEntryViewModel> HtcsEntries { get; private set; } = new();

    private Task?                   htcsLoopTask;
    private CancellationTokenSource htcsLoopCts = new();

    private bool remoteVideoActive = false;
    private IPEndPoint? remoteVideoAddress = null;

    private readonly IMessageBoxFactory msgFactory;

    public TargetInfoViewModel(ITargetManager manager, IMessageBoxFactory msgFacotry)
    {
        this.Status  = TargetStatus.Invalid;
        this.manager = manager;
        this.msgFactory = msgFacotry;

    }

    public void Dispose()
    {
        this.ClearShell();
        this.ClearTargetContext();
    }

    private void ClearTargetContext()
    {
        if (this.targetCtx != null)
        {
            this.targetCtx.Dispose();
            this.targetCtx = null;
        }
    }

    private void ClearShell()
    {
        if (this.IsShellAttached)
        {
            this.shell.Dispose();
            this.shell = null;
        }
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
        Debug.WriteLine("[target] ConnectAsync start");
        
        string serial = SerialNumber;
        ConnectionList connList = ConnectionList.Get();
        
        /* Set connecting flag. */
        IsConnecting = true;
        
        /* If this target is already connected (shouldn't be possible?), do nothing. */
        if (connList.IsConnected(serial))
        {
            Debug.WriteLine("[target] ConnectAsync: Already connected");
            IsConnecting = false;
            return;
        }
        
        try
        {
            /* Attempt to connect to the target. */
            ITarget targ = this.manager.CreateTarget(serial);
            var (result, info) = await targ.ConnectAsync();

            /* Check the result. */
            if (result != TargetResult.Success)
            {
                this.msgFactory.DisplayRetryBox(
                    string.Format("ConnectAsync Error: {0}", result),
                    this.ConnectAsync,
                    async () => { Console.WriteLine("[target] connect canceled"); }
                );
            }

            /* Update connection result. */
            ConnectResult = result;
        }
        catch (Exception e)
        {
            this.msgFactory.DisplayRetryBox(
                string.Format("ConnectAsync Exception:\n{0}", e.Message),
                this.ConnectAsync,
                async () => { Console.WriteLine("[target] connect canceled"); }
            );
        }


        /* We're done connecting, indicate so. */
        IsConnecting = false;
        
        Debug.WriteLine("[target] ConnectAsync end");
    }

    public async Task DisconnectAsync()
    {
        Debug.WriteLine("[target] DisconnectAsync start");
        
        string serial = SerialNumber;
        ConnectionList connList = ConnectionList.Get();
        
        /* Signal that we're disconnecting. */
        IsDisconnecting = true;

        /* Get the proxy object. */
        TargetProxy? targ = connList.GetTarget(serial);

        /* If this target is already disconnected, do nothing. */
        if (targ is null)
        {
            Debug.WriteLine("[target] DisconnectAsync: Not connected");
            IsDisconnecting = false;
            return;
        }
    
        /* Actually disconnect. */
        await targ.DisconnectAsync();
        
        /* We're done disconnecting, indicate so. */
        IsDisconnecting = false;
        
        Debug.WriteLine("[target] DisconnectAsync end");
    }

    [RelayCommand]
    private async Task Reboot()
    {
        Debug.WriteLine("[target] Reboot start");
        if (!this.IsShellAttached)
        {
            Debug.WriteLine("[target] cs not connected for Reboot");
            return;
        }
        
        await this.shell.Reboot();
        Debug.WriteLine("[target] Reboot end");
    }
    
    [RelayCommand]
    private async Task Shutdown()
    {
        Debug.WriteLine("[target] Shutdown start");
        if (!this.IsShellAttached)
        {
            Debug.WriteLine("[target] cs not connected for Shutdown");
            return;
        }
        
        await this.shell.Shutdown();
        Debug.WriteLine("[target] Shutdown end");
    }

    [RelayCommand]
    private async Task LaunchApplication()
    {
        Debug.WriteLine("[target] LaunchApplication start");
        if (!this.IsShellAttached)
        {
            Debug.WriteLine("[target] cs not connected for LaunchApplication");
            return;
        }

        /* Per https://github.com/AvaloniaUI/AvaloniaUI.QuickGuides/blob/main/FileOps/ViewModels/MainWindowViewModel.cs */
        /* Will rework this "later" ("eventually" ("maybe never")) */
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop ||
            desktop.MainWindow?.StorageProvider is not { } provider)
            throw new NullReferenceException("Missing StorageProvider instance.");

        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions()
        {
            Title = "Pick Application Package",
            AllowMultiple = false
        });

        if (files.Count == 0)
            return;

        await this.shell.LaunchProgramFromHost(files[0].Path.AbsolutePath, "", "", 0);
        Debug.WriteLine("[target] LaunchApplication end");
    }

    [RelayCommand]
    private async Task ToggleRemoteVideo()
    {
        TargetProxy? targ = ConnectionList.Get().GetTarget(this.SerialNumber);
        if (targ == null)
            return;

        Debug.WriteLine("toggle remote video");
        if (!this.remoteVideoActive)
        {
            var (res, ip) = await targ.StartRemoteVideo();
            if (res == TargetResult.Success)
            {
                this.remoteVideoActive = true;
                this.remoteVideoAddress = ip;
            }
        }
        else
        {
            await targ.EndRemoteVideo();
            this.remoteVideoActive = false;
            this.remoteVideoAddress = null;
        }
    }

    IRetryDialogue? _win;
    [RelayCommand]
    private async Task Test()
    {
        _win = this.msgFactory.CreateRetryBox("Hello World!", async () => Console.WriteLine("Retry"), async () => Console.WriteLine("Cancel"));
        _win.Show();
    }

    private async Task CreateUserContext()
    {
        var connList = ConnectionList.Get();
        try
        {
            /* Find the context. */
            var targ = connList.GetTarget(SerialNumber);
            if (targ is null)
                return;

            /* Construct a user context. */
            var (res, ctx) = await targ.InitializeUserContextAsync(TargetContextFlags.HTCS);
            if (res != TargetResult.Success)
            {
                Debug.WriteLine("[target] OnConnectedAsync: User context init failed {0}", res);
                this.msgFactory.DisplayRetryBox(
                    string.Format("CreateUserContext error: {0}", res),
                    this.CreateUserContext,
                    async () => {
                        Console.WriteLine("[target] CreateUserContext canceled");

                        /* Disconnect on failure. */
                        _ = this.DisconnectAsync();
                    }
                );
                return;
            }

            /* Assign the user context. */
            this.targetCtx = ctx;

            /* Start the htcs event loop. */
            this.htcsLoopCts  = new();
            this.htcsLoopTask = this.HtcsEventLoop();
        }
        catch (Exception e)
        {
            this.msgFactory.DisplayRetryBox(
                string.Format("CreateUserContext exception:\n{0}", e.Message),
                this.CreateUserContext,
                async () => {
                    Console.WriteLine("[target] CreateUserContext canceled");

                    /* Disconnect on failure. */
                    _ = this.DisconnectAsync();
                }
            );
        }
    }

    private async Task OnConnectedAsync(TargetInfo info)
    {
        Debug.WriteLine("[target] OnConnectedAsync start");
        
        string serial = SerialNumber;
        ConnectionList connList = ConnectionList.Get();
        
        /* Create & register a target proxy object. */
        TargetProxy targ = new(serial);
        connList.Register(serial, targ);
        

        
        Debug.WriteLine("[target] OnConnectedAsync end");
    }
    
    private async Task OnDisconnectedAsync()
    {
        Debug.WriteLine("[target] OnDisconnectedAsync start");
        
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
        
        /* If we still have a shell session, destroy it. */
        this.ClearShell();
        
        /* Unregister ourself. */
        connList.Unregister(serial);
        
        Debug.WriteLine("[target] OnDisconnectedAsync end");
    }
    
    public async Task OnTargetEvent(TargetEventType type, TargetInfo info)
    {
        Debug.WriteLine("[target] OnTargetEvent: {0} (current = {1})", info.Status, this.Status);
        
        TargetStatus status = info.Status;
        if (status == this.Status)
        {
            Debug.WriteLine("[target] status unchanged");
            return;
        }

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

    private async Task ConnectShellAsync()
    {
        try
        {
            this.shell = await ScsShell.Create(this.shellIp, 5000);
        }
        catch (Exception e)
        {
            var retryWin = this.msgFactory.DisplayRetryBox(
                string.Format("ConnectShellAsync failed:\n{0}", e.Message),
                this.ConnectShellAsync,
                async() => { Console.WriteLine("[target] canceled connecting to cs"); });
        }

        Debug.WriteLine("[target] cs connected");
    }

    private async Task OnPortAdded(HtcsEndPoint info)
    {
        /* Drop it if we already have a port w/ this name. */
        if (this.htcsEntriesDict.ContainsKey(info.PortName))
            return;
                
        /* Construct a new port entry and register it. */
        var entry = new HtcsEntryViewModel(info);
        this.htcsEntriesDict.Add(info.PortName, entry);
        this.HtcsEntries.Add(entry);
        
        /* Check if it's the cs port, open a shell session if it is. */
        if (info.PortName == CommandShellBuilderImpl.CsName)
        {
            Debug.WriteLine("[target] cs connecting");
            this.shellIp = new IPEndPoint(new IPAddress(info.Ip.ToByteArray()), (int)info.Port);
            Task _ = this.ConnectShellAsync();

        }
    }

    private void OnPortRemoved(HtcsEndPoint info)
    {
        /* Drop if we don't have this port registered. */
        if (!this.htcsEntriesDict.TryGetValue(info.PortName, out var entry))
            return;
        
        /* Remove the port. */
        this.htcsEntriesDict.Remove(info.PortName);
        this.HtcsEntries.Remove(entry);
        
        /* Check if it's the cs port, close the shell session if it is. */
        if (info.PortName == CommandShellBuilderImpl.CsName)
        {
            Debug.WriteLine("[target] cs disconnecting");
            this.ClearShell();
            Debug.WriteLine("[target] cs disconnected");
        }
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
                await this.OnPortAdded(ev.Info);
            }
            else if (ev.Type == PortEventType.Removed)
            {
                this.OnPortRemoved(ev.Info);
            }

        }
    }
}