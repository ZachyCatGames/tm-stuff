using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Threading;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using TmGui.Htcs;
using TmGui.Services;
using TmGui.Services.MessageBox;
using TmGui.Services.Rpc;
using TmLibrary;

namespace TmGui.ViewModels;

using System.Threading.Tasks;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TmGui.Views;

public partial class TargetInfoViewModel : ViewModelBase, IDisposable
{
    private TargetConnection manager;
    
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
    public partial TargetResult ConnectResult { get; private set; } = TargetResult.Success;

    public bool IsConnected => Status == TargetStatus.Connected;
    public bool IsDisconnected => Status == TargetStatus.Disconnected;
    
    public string ConnOptionString => Status == TargetStatus.Disconnected ? "Connect" : "Disconnect";

    public bool IsShellAttached => this.Status == TargetStatus.Connected;

    private readonly Dictionary<string, HtcsEntryViewModel> htcsEntriesDict = new();
    public ObservableCollection<HtcsEntryViewModel> HtcsEntries { get; private set; } = new();

    private bool remoteVideoActive = false;
    private IPEndPoint? remoteVideoAddress = null;

    private readonly IMessageBoxFactory msgFactory;

    public TargetInfoViewModel(TargetConnection manager, IMessageBoxFactory msgFacotry)
    {
        this.Status  = TargetStatus.Invalid;
        this.manager = manager;
        this.msgFactory = msgFacotry;

        /* Register port events. */
        this.manager.HtcsPortAddedEvent += this.OnPortAdded;
        this.manager.HtcsPortRemovedEvent += this.OnPortRemoved;
    }

    public void Dispose()
    {
    }

    public void Update(TargetInfo info)
    {
        /* Copy infos over. */
        SerialNumber   = info.SerialNumber;
        Address        = info.Address;
        ConnectionType = info.ConnectionType;
        Status         = info.Status;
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
    
    private void OnDisconnectedAsync()
    {
        Debug.WriteLine("[target] OnDisconnectedAsync start");

        /* Clear the port list. */
        this.htcsEntriesDict.Clear();
        this.HtcsEntries.Clear();
        
        Debug.WriteLine("[target] OnDisconnectedAsync end");
    }
    
    public void OnTargetEvent(TargetEventType type, TargetInfo info)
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
                this.OnDisconnectedAsync();
                break;
            }
            default: break;
        }
    }

    private void OnPortAdded(HtcsEndPoint info)
    {
        /* Drop it if we already have a port w/ this name. */
        if (this.htcsEntriesDict.ContainsKey(info.PortName))
            return;
                
        /* Construct a new port entry and register it. */
        var entry = new HtcsEntryViewModel(info);
        this.htcsEntriesDict.Add(info.PortName, entry);
        this.HtcsEntries.Add(entry);
    }

    private void OnPortRemoved(HtcsEndPoint info)
    {
        /* Drop if we don't have this port registered. */
        if (!this.htcsEntriesDict.TryGetValue(info.PortName, out var entry))
            return;
        
        /* Remove the port. */
        this.htcsEntriesDict.Remove(info.PortName);
        this.HtcsEntries.Remove(entry);
    }
}