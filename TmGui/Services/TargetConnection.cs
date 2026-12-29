using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Core;
using TmGui.Htcs;
using TmGui.Services.Rpc;
using TmLibrary;
using TmLibrary.nn;

namespace TmGui.Services;

public class TargetConnection : IDisposable, ICommandShell
{
    public interface IManagerInterface
    {
        public Task OnTimeoutElapsed(TargetConnection conn);
        public Task OnShellConnected(TargetConnection conn);
        public Task OnConnectionFailure(TargetConnection conn, string message = "");
    }

    private const int ConnectTimeoutMs = 20 * 1000;

    private readonly IManagerInterface manager;
    private readonly ITarget targetImpl;
    private ITarget.IUserContext? implContext = null;

    private Task? connectTimeoutTask = null;
    private CancellationTokenSource? connectTimeoutCts = null;

    private Task? htcsMonitorTask = null;
    private CancellationTokenSource? htcsMonitorCts = null;
    private readonly List<HtcsEndPoint> htcsPorts = new();
    private readonly Dictionary<string, HtcsEndPoint> htcsPortMap = new();

    private readonly bool requireShell;
    private bool deferShell;
    private Task? shellInitTask = null;
    private CancellationTokenSource? shellInitCts = null;

    public TargetInfo Info { get; private set; }
    public TargetEventType LastEvent { get; private set; } = TargetEventType.Unknown;

    public ITarget? TargetProxy { get; private set; } = null;
    public ITarget.IUserContext? UserContext { get; private set; } = null;
    
    public ICommandShell? Shell { get; private set; } = null;
    public IPEndPoint? ShellAddress { get; private set; } = null;

    public delegate void HtcsPortAddedFunc(HtcsEndPoint ep);
    public delegate void HtcsPortRemovedFunc(HtcsEndPoint ep);

    private event HtcsPortAddedFunc? HtcsPortAddedEvent;
    private event HtcsPortRemovedFunc? HtcsPortRemovedEvent;

    public bool IsMissingRequiredShell => this.Shell is null && !this.requireShell; 

    public bool IsShellAttached => this.Shell is not null && this.Info.Status == TargetStatus.Connected;

    private string LogPrefix => string.Format("[target {0}] ", this.Info.SerialNumber);

    public TargetConnection(IManagerInterface mgr, ITarget targetImpl, TargetInfo info, bool requireShell)
    {
        this.manager = mgr;
        this.targetImpl = targetImpl;
        this.requireShell = requireShell;
        this.Info = info;

        /* Start the timeout task. */
        this.StartTimeoutTask();
    }

    public void UpdateInfo(TargetInfo info)
    {
        this.Info = info;
    }

    public void RegisterPortAddedHandler(HtcsPortAddedFunc f)
    {
        /* Send notifications for all current ports. */
        foreach (var port in this.htcsPorts)
            f(port);

        /* Register the handler. */
        this.HtcsPortAddedEvent += f;
    }

    public void UnregisterPortAddedHandler(HtcsPortAddedFunc f) => this.HtcsPortAddedEvent -= f;

    public void RegisterPortRemovedHandler(HtcsPortRemovedFunc f) => this.HtcsPortRemovedEvent += f;
    public void UnregisterPortRemovedHandler(HtcsPortRemovedFunc f) => this.HtcsPortRemovedEvent -= f;

    public List<HtcsEndPoint> GetPortList() => this.htcsPorts;

    private void StartTimeoutTask()
    {
        if (this.connectTimeoutCts is not null)
        {
            Debug.Assert(this.connectTimeoutTask is not null);
            return;
        }
        this.connectTimeoutCts  = new CancellationTokenSource();
        this.connectTimeoutTask = this.ConnectTimeoutWorker();
    }

    private void CancelTimeoutTask()
    {
        /* Cancel the timeout task. */
        if (this.connectTimeoutTask is not null)
        {
            Debug.Assert(this.connectTimeoutCts is not null);
            this.connectTimeoutCts.Cancel();
        }
    }

    private async Task ConnectTimeoutWorker()
    {
        /* Wait until the timeout or the connection finishes. */
        bool cancel = false;
        try
        {
            await Task.Delay(ConnectTimeoutMs, this.connectTimeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            cancel = true;
        }

        /* Notify parent that we hit the timeout. */
        if (!cancel && this.Shell is null)
        {
            Debug.WriteLine(LogPrefix + "Connection timeout elapsed");
            this.manager.OnTimeoutElapsed(this);
        }

        /* Clear timeout state. */
        this.connectTimeoutCts = null;
        this.connectTimeoutTask = null;
    }

    public void Dispose()
    {
        /* Stop the htcs monitor. */
        this.StopHtcsMonitor();

        /* Stop the timeout monitor. */
        this.CancelTimeoutTask();

        /* Destroy the shell if it's active. */
        if (this.Shell is not null)
            this.Shell.Dispose();

        /* Close our user context. */
        if (this.implContext is not null)
            this.implContext.Dispose();
    }

    public async Task DisconnectImplAsync()
    {
        Debug.WriteLine(LogPrefix + "disconnect");

        /* Cleanup. */
        this.Dispose();

        await this.targetImpl.DisconnectAsync();

        Debug.WriteLine(LogPrefix + "disconnected");
    }

    private async Task ConnectShell(HtcsEndPoint ep, CancellationToken ct)
    {
        Debug.WriteLine(LogPrefix + "connecting to shell");

        /* Destroy current shell if we have one. */
        if (this.Shell is not null)
            this.Shell.Dispose();

        /* Create a new shell. */
        bool success = false;
        for (int i = 0; i < 5; i++)
        {
            success = true;
            try
            {
                this.Shell = await ScsShell.Create(new IPEndPoint(new IPAddress(ep.Ip.ToByteArray()), (int)ep.Port), ct);
            }
            catch (Exception e)
            {
                Console.WriteLine("ConnectShell failed, retrying...\n{0}", e);
                success = false;
            }

            if (success)
                break;
        }

        this.shellInitTask = null;

        /* Handle connection failure. */
        if (!success)
        {
            Debug.WriteLine(LogPrefix + "shell connection failed");
            await this.manager.OnConnectionFailure(this, "failed to connect to shell");
            return;
        }

        await this.manager.OnShellConnected(this);

        Debug.WriteLine(LogPrefix + "shell connected");
    }

    private async Task OnHtcsPortAdded(HtcsEndPoint ev)
    {
        /* If a port w/ this name already exists, remove it. */
        await this.OnHtcsPortRemoved(ev);

        /* Register the new port. */
        this.htcsPortMap.Add(ev.PortName, ev);
        this.htcsPorts.Add(ev);

        Debug.WriteLine(LogPrefix + string.Format("Added port: peer={1}, name={2}, ip={3}, port={4}", this.Info.SerialNumber, ev.PeerName, ev.PortName, ev.Ip, ev.Port));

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
        try
        {
            this.HtcsPortAddedEvent?.Invoke(ev);
        }
        catch (Exception e)
        {
            Debug.WriteLine(LogPrefix + "OnHtcsPortAdded: unknown exception in handler:\n" + e);
            DebugUtil.DebugBreak();
        }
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

        Debug.WriteLine(LogPrefix + string.Format("Removed port: peer={1}, name={2}, ip={3}, port={4}", this.Info.SerialNumber, ev.PeerName, ev.PortName, ev.Ip, ev.Port));

        /* Notify observers. */
        try
        {
            this.HtcsPortRemovedEvent?.Invoke(ev);
        }
        catch (Exception e)
        {
            Debug.WriteLine(LogPrefix + "OnHtcsPortRemoved: unknown exception in handler:\n" + e);
            DebugUtil.DebugBreak();
        }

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
                Debug.WriteLine(LogPrefix + "disconnecting shell");
                this.Shell.Dispose();
                this.Shell = null;
                Debug.WriteLine(LogPrefix + "disconnected shell");

                /* TODO: restart the shell timeout task? */
            }
        }
    }

    private void StartHtcsMonitor()
    {
        if (this.htcsMonitorTask is not null)
        {
            Debug.Assert(this.htcsMonitorCts is not null);
            return;
        }

        this.htcsMonitorCts = new CancellationTokenSource();
        this.htcsMonitorTask = this.HtcsMonitorWorker();
    }

    private void StopHtcsMonitor()
    {
        if (this.htcsMonitorCts is not null)
        {
            Debug.Assert(this.htcsMonitorTask is not null);
            this.htcsMonitorCts.Cancel();
        }
    }

    private async Task HtcsMonitorWorker()
    {
        bool done = false;
        while (!done)
        {
            /* Wait for an event. */
            TargetResult res;
            PortEvent reply;
            try
            {
                (res, reply) = await this.implContext!.GetPortEventAsync(this.htcsMonitorCts!.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (RpcException e)
            {
                /* Signal a connection failure if this wasn't due to a cancellation. */
                if (e.StatusCode != StatusCode.Cancelled)
                    _ = this.manager.OnConnectionFailure(this, "failed to read htcs port event");
                break;
            }
            catch (Exception e)
            {
                Debug.WriteLine(LogPrefix + "HtcsMonitorWorker: unknown exception:\n" + e);
                DebugUtil.DebugBreak();
                break;
            }

            if (res != TargetResult.Success || reply == null)
            {
                Debug.WriteLine(LogPrefix + "HtcsMonitorWorker: GetPortEvent failed: " + res);
                _ = this.manager.OnConnectionFailure(this, "htcs port scan failed: " + res);
                return;
            }

            /* Update our port list. */
            if (reply.Type == PortEventType.Added)
                await this.OnHtcsPortAdded(reply.Info);
            else
                await this.OnHtcsPortRemoved(reply.Info);
        }

        this.htcsMonitorCts = null;
        this.htcsMonitorTask = null;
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
            this.StartHtcsMonitor();

            /* If a shell isn't needed, we're done. */
            if (!this.requireShell)
                this.CancelTimeoutTask();
            
            /* If a shell is required but the system isn't fully awake, defer shell creation. */
            if (this.requireShell && info.Status != TargetStatus.Connected)
            {
                this.CancelTimeoutTask();
                this.deferShell = true;
            }
        }

        /* If connected and shell session creation was deferred, restart the timeout wait. */
        if (this.requireShell && this.Shell is null && info.Status == TargetStatus.Connected)
        {
            /* Resume the timeout. */
            if (this.deferShell)
            {
                this.deferShell = false;
                this.StartTimeoutTask();
            }

            /* Set status to connecting. */
            info.Status = TargetStatus.Connecting;
        }
        else if (this.Shell is null && this.requireShell && !this.deferShell)
        {
            /* Target when to sleep before the shell could connect, defer. */
            this.CancelTimeoutTask();
            this.deferShell = true;
        }

        /* Update our info. */
        this.UpdateInfo(info);
        this.LastEvent = type;
    }

    /* Command shell interface. */
    public void ThrowIfNotAttached()
    {
        if (!this.IsShellAttached)
            throw new InvalidOperationException("shell isn't attached");
    }
    public async Task<Result> LaunchProgramFromHost(string path, string args, string unknownStr, UInt32 launchFlags)
    {
        this.ThrowIfNotAttached();
        return await this.Shell!.LaunchProgramFromHost(path, args, unknownStr, launchFlags);
    }

    public async Task<Result> LaunchInstalledSystemProgram(UInt64 programId, string args)
    {
        this.ThrowIfNotAttached();
        return await this.Shell!.LaunchInstalledSystemProgram(programId, args);
    }

    public async Task<Result> TerminateProcesses()
    {
        this.ThrowIfNotAttached();
        return await this.Shell!.TerminateProcesses();
    }

    public async Task<Result> Reboot()
    {
        this.ThrowIfNotAttached();
        return await this.Shell!.Reboot();
    }

    public async Task<Result> Shutdown()
    {
        this.ThrowIfNotAttached();
        return await this.Shell!.Shutdown();
    }
}