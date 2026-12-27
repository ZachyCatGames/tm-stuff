

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Threading.Tasks.Dataflow;
using Avalonia.Metadata;
using Microsoft.VisualBasic;
using TmGui.Htcs;
using TmLibrary;

namespace TmGui.Services;

public class TargetConnection : IDisposable
{
    private const int ConnectTimeoutMs = 20 * 1000;

    private readonly TargetConnectionManager manager;
    private readonly ITarget targetImpl;
    private readonly ITarget.IUserContext implContext;

    private readonly Action onTimeoutAction;
    private readonly Action onConnectDoneAction;

    private readonly Task connectTimeoutTask;
    private readonly CancellationTokenSource connectTimeoutCts = new();

    private Task? htcsMonitorTask = null;
    private readonly List<HtcsEndPoint> htcsPorts = new();
    private readonly Dictionary<string, HtcsEndPoint> htcsPortMap = new();

    private readonly bool requireShell;
    private bool deferShell;

    private Task? shellInitTask = null;

    public TargetInfo Info { get; private set; }

    public ITarget? TargetProxy { get; private set; } = null;
    public ITarget.IUserContext? UserContext { get; private set; } = null;
    
    public ICommandShell? Shell { get; private set; } = null;
    public IPEndPoint? ShellAddress { get; private set; } = null;

    public delegate void HtcsPortAddedFunc(HtcsEndPoint ep);
    public delegate void HtcsPortRemovedFunc(HtcsEndPoint ep);

    public event HtcsPortAddedFunc? HtcsPortAddedEvent;
    public event HtcsPortRemovedFunc HtcsPortRemovedEvent;

    public bool IsMissingRequiredShell => this.Shell == null && !this.requireShell; 

    public TargetConnection(TargetConnectionManager mgr, ITarget targetImpl, TargetInfo info, bool requireShell)
    {
        this.manager = mgr;
        this.targetImpl = targetImpl;
        this.requireShell = requireShell;
        this.Info = info;

        /* Start the timeout task. */
        this.connectTimeoutTask = this.ConnectTimeoutWorker();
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
        this.onTimeoutAction();
    }

    public void Dispose()
    {
        
    }

    private void OnHtcsPortAdded(HtcsEndPoint ev)
    {
        /* If a port w/ this name already exists, remove it. */
        this.OnHtcsPortRemoved(ev);

        /* Register the new port. */
        this.htcsPortMap.Add(ev.PortName, ev);
        this.htcsPorts.Add(ev);

        /* Notify observers. */
        this?.HtcsPortAddedEvent(ev);
    }

    private void OnHtcsPortRemoved(HtcsEndPoint ev)
    {
        /* Do nothing if this port doesn't exist. */
        if (this.htcsPortMap.TryGetValue(ev.PortName, out var oldPort))
        {
            this.htcsPorts.Remove(oldPort);
            this.htcsPortMap.Remove(ev.PortName);
            this.HtcsPortRemovedEvent(ev);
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
                this.OnHtcsPortAdded(reply.Info);
            else
                this.OnHtcsPortRemoved(reply.Info);
        }
    }

    public void OnTargetEvent(TargetEventType type, TargetInfo info)
    {
        /* Start htcs monitor. */


        /* Check if transitioning from a Connecting state. */
        if (this.Info.Status == TargetStatus.Connecting)
        {
            
        }
    }
}