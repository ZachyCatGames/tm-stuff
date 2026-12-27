

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Threading.Tasks.Dataflow;
using Avalonia.Automation.Peers;
using Avalonia.Metadata;
using Microsoft.VisualBasic;
using TmGui.Htcs;
using TmLibrary;

namespace TmGui.Services;

public class TargetConnection : IDisposable
{
    public delegate void OnTimeoutElapsed(TargetConnection conn);

    private const int ConnectTimeoutMs = 20 * 1000;

    private readonly TargetConnectionManager manager;
    private readonly ITarget targetImpl;
    private ITarget.IUserContext? implContext = null;

    private readonly OnTimeoutElapsed onTimeoutAction;

    private Task? connectTimeoutTask = null;
    private CancellationTokenSource? connectTimeoutCts = null;

    private Task? htcsMonitorTask = null;
    private readonly List<HtcsEndPoint> htcsPorts = new();
    private readonly Dictionary<string, HtcsEndPoint> htcsPortMap = new();

    private readonly bool requireShell;
    private bool deferShell;
    private Task? shellInitTask = null;
    private CancellationTokenSource? shellInitCts = null;

    public TargetInfo Info { get; private set; }

    public ITarget? TargetProxy { get; private set; } = null;
    public ITarget.IUserContext? UserContext { get; private set; } = null;
    
    public ICommandShell? Shell { get; private set; } = null;
    public IPEndPoint? ShellAddress { get; private set; } = null;

    public delegate void HtcsPortAddedFunc(HtcsEndPoint ep);
    public delegate void HtcsPortRemovedFunc(HtcsEndPoint ep);

    public event HtcsPortAddedFunc? HtcsPortAddedEvent;
    public event HtcsPortRemovedFunc HtcsPortRemovedEvent;

    public bool IsMissingRequiredShell => this.Shell is null && !this.requireShell; 

    public bool CanSendCommands => this.Shell is not null && this.Info.Status == TargetStatus.Connected;

    public TargetConnection(TargetConnectionManager mgr, ITarget targetImpl, TargetInfo info, bool requireShell, OnTimeoutElapsed onTimeoutAction)
    {
        this.manager = mgr;
        this.targetImpl = targetImpl;
        this.requireShell = requireShell;
        this.Info = info;
        this.onTimeoutAction = onTimeoutAction;

        /* Start the timeout task. */
        this.StartTimeoutTask();
    }

    public void UpdateInfo(TargetInfo info)
    {
        this.Info = info;
    }

    private async Task ConnectTimeoutWorker()
    {
        /* Wait until the timeout or the connection finishes. */
        try
        {
            await Task.Delay(ConnectTimeoutMs, this.connectTimeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        /* Notify parent that we hit the timeout. */
        if (this.Shell is null)
            this.onTimeoutAction(this);
    }

    public void Dispose()
    {
        /* Destroy the shell if it's active. */
        if (this.Shell is not null)
            this.Shell.Dispose();

        /* Close our user context. */
        if (this.implContext is not null)
            this.implContext.Dispose();
    }

    private void StartTimeoutTask()
    {
        this.connectTimeoutCts  = new CancellationTokenSource();
        this.connectTimeoutTask = this.ConnectTimeoutWorker();
    }

    private async Task CancelTimeoutTask()
    {
        /* Cancel the timeout task. */
        if (this.connectTimeoutTask is not null)
        {
            Debug.Assert(this.connectTimeoutCts is not null);

            this.connectTimeoutCts.Cancel();

            await this.connectTimeoutTask;
        }

    }

    private async Task ConnectShell(HtcsEndPoint ep, CancellationToken ct)
    {
        /* Destroy current shell if we have one. */
        if (this.Shell is not null)
            this.Shell.Dispose();

        /* Create a new shell. */
        this.Shell = await ScsShell.Create(new IPEndPoint(new IPAddress(ep.Ip.ToByteArray()), (int)ep.Port), ct);
    
        this.shellInitTask = null;
    }

    private async Task OnHtcsPortAdded(HtcsEndPoint ev)
    {
        /* If a port w/ this name already exists, remove it. */
        await this.OnHtcsPortRemoved(ev);

        /* Register the new port. */
        this.htcsPortMap.Add(ev.PortName, ev);
        this.htcsPorts.Add(ev);

        /* Process special ports. */
        if (ev.PortName == CommandShellBuilderImpl.CsName)
        {
            /* Cancel any ongoing init attempt. */
            if (this.shellInitTask is not null)
            {
                Debug.Assert(this.shellInitCts is not null);
                this.shellInitCts.Cancel();

                try
                {
                    await this.shellInitTask;
                }
                catch (Exception) {}
            }

            /* Begin connecting to the shell. */
            this.shellInitCts  = new CancellationTokenSource(5000);
            this.shellInitTask = this.ConnectShell(ev, this.shellInitCts.Token);
        }

        /* Notify observers. */
        this.HtcsPortAddedEvent?.Invoke(ev);
    }

    private async Task OnHtcsPortRemoved(HtcsEndPoint ev)
    {
        /* Do nothing if this port doesn't exist. */
        if (!this.htcsPortMap.TryGetValue(ev.PortName, out var oldPort))
        {
            return;
        }

        /* Unregister the port. */
        this.htcsPorts.Remove(oldPort);
        this.htcsPortMap.Remove(ev.PortName);

        /* Notify observers. */
        this.HtcsPortRemovedEvent(ev);

        /* Process special ports. */
        if (ev.PortName == CommandShellBuilderImpl.CsName)
        {
            /* Cancel any ongoing init attempt. */
            if (this.shellInitTask is not null)
            {
                Debug.Assert(this.shellInitCts is not null);
                this.shellInitCts.Cancel();

                try
                {
                    await this.shellInitTask;
                }
                catch (Exception) {}
            }

            /* Destroy the shell. */
            if (this.Shell is not null)
            {
                this.Shell.Dispose();
                this.Shell = null;

                /* TODO: restart the shell timeout task? */
            }
        }
    }

    private async Task HtcsMonitorWorker()
    {
        while (true)
        {
            /* Wait for an event. */
            var (res, reply) = await this.implContext.GetPortEventAsync();
            if (res != TargetResult.Success || reply == null)
                continue;

            /* Update our port list. */
            if (reply.Type == PortEventType.Added)
                await this.OnHtcsPortAdded(reply.Info);
            else
                await this.OnHtcsPortRemoved(reply.Info);
        }
    }

    public async Task OnTargetEvent(TargetEventType type, TargetInfo info)
    {
        /* Initialize context if needed. */
        if (this.implContext is null && type != TargetEventType.Disconnected)
        {
            /* Initiate the context. */
            var (res, ctx) = await this.targetImpl.InitializeUserContextAsync(TargetContextFlags.HTCS);
            if (res != TargetResult.Success || ctx is null)
            {
                return;
            }

            this.implContext = ctx;

            /* Start the htcs port monitor worker. */
            this.htcsMonitorTask = this.HtcsMonitorWorker();

            /* If a shell isn't needed, we're done. */
            if (!this.requireShell)
                await this.CancelTimeoutTask();
            
            /* If a shell is required but the system isn't fully awake, defer shell creation. */
            if (this.requireShell && info.Status != TargetStatus.Connected)
            {
                await this.CancelTimeoutTask();
                this.deferShell = true;
            }
        }

        /* If connected and shell session creation was deferred, restart the timeout wait. */
        if (this.Shell is null && this.deferShell && info.Status == TargetStatus.Connected)
            this.StartTimeoutTask();

        /* Update our info. */
        this.UpdateInfo(info);
    }
}