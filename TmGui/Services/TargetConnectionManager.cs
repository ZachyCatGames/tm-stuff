

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using TmGui.Services.Rpc;
using TmLibrary;

namespace TmGui.Services;

public class TargetConnectionManager : IDisposable
{
    private class ManagerInteraceImpl : TargetConnection.IManagerInterface
    {
        public TargetConnectionManager manager;
        public ManagerInteraceImpl(TargetConnectionManager manager)
        {
            this.manager = manager;
        }

        public Task OnTimeoutElapsed(TargetConnection conn) => this.manager.OnTargetConnectionTimeout(conn);
        public Task OnShellConnected(TargetConnection conn) => this.manager.OnTargetShellConnectionDone(conn);
        public Task OnConnectionFailure(TargetConnection conn, string message = "") => this.manager.OnTargetConnectionFailure(conn, message);
    } 

    private readonly ITargetManager managerImpl;
    private readonly ITargetManager.IUserContext implContext;

    private readonly ManagerInteraceImpl connInterface;

    private readonly Task targetDiscoveryTask;
    private readonly CancellationTokenSource targetDiscoveryCts = new();
    private readonly Task targetEventTask;
    private readonly CancellationTokenSource targetEventCts = new();

    private readonly List<TargetConnection> connections = new();
    private readonly Dictionary<string, TargetConnection> connectionsBySerial = new();

    private readonly List<TargetInfo> discoveredTargets = new();

    public delegate void TargetEventFunc(TargetConnection conn, TargetEventType type, TargetInfo info);
    public delegate void TargetDiscoveredEventFunc(TargetInfo info);
    public delegate void TargetConnFailureEventFunc(TargetConnection conn, string message);

    private event TargetEventFunc? TargetUpdateEvent;

    private event TargetDiscoveredEventFunc? TargetDiscoveredEvent;

    public event TargetConnFailureEventFunc? TargetConnectionFailureEvent;


    private TargetConnectionManager(ITargetManager impl, ITargetManager.IUserContext implContext)
    {
        /* Assign manager. */
        this.managerImpl = impl;
        this.implContext = implContext;

        /* Start the target discovery worker. */
        /* TODO: This should not always be running. */
        this.targetDiscoveryTask = this.TargetDiscoveryWorker();

        /* Start the event monitor thread. */
        this.targetEventTask = this.TargetEventWorker();

        /* Setup manager interface for connections. */
        this.connInterface = new ManagerInteraceImpl(this);
    }

    public void Dispose()
    {
        /* Cancel the target discovery task. */
        this.targetDiscoveryCts.Cancel();

        /* Cancel the target event task. */
        this.targetEventCts.Cancel();

        /* Dispose all of our connections. */
        this.connections.ForEach(x => x.Dispose());
    }

    public void Test()
    {
        /* Cancel the target discovery task. */
        this.targetDiscoveryCts.Cancel();

        /* Cancel the target event task. */
        this.targetEventCts.Cancel();

        this.implContext.Dispose();
    }

    public void RegisterTargetEventHandler(TargetEventFunc f)
    {
        foreach (var conn in this.connections)
            f(conn, conn.LastEvent, conn.Info);

        this.TargetUpdateEvent += f;
    }

    public void UnregisterTargetEventHandler(TargetEventFunc f) => this.TargetUpdateEvent -= f;

    public void RegisterTargetDiscoveryHandler(TargetDiscoveredEventFunc f)
    {
        foreach (var targ in this.discoveredTargets)
            f(targ);

        this.TargetDiscoveredEvent += f;
    }

    public void UnegisterTargetDiscoveryHandler(TargetDiscoveredEventFunc f) => this.TargetDiscoveredEvent -= f;

    public static TargetConnectionManager Create(ITargetManager impl)
    {
        /* Create a user context. */
        var ctx = impl.InitializeUserContext(ManagerContextFlags.TargetDiscover | ManagerContextFlags.TargetEvent);
    
        return new TargetConnectionManager(impl, ctx);
    }

    public static async Task<TargetConnectionManager> CreateAsync(ITargetManager impl)
    {
        /* Create a user context. */
        var ctx = await impl.InitializeUserContextAsync(ManagerContextFlags.TargetDiscover | ManagerContextFlags.TargetEvent);
    
        return new TargetConnectionManager(impl, ctx);
    }

    public async Task ConnectToTarget(string serial, bool requireShell)
    {
        /* Do nothing if this target is already connected. */
        if (this.connectionsBySerial.ContainsKey(serial))
            return;

        /* Create a target proxy. */
        var targetImpl = this.managerImpl.CreateTarget(serial);

        /* Create a connection object. */
        var tempInfo = new TargetInfo()
        {
            SerialNumber = serial,
            Status = TargetStatus.Connecting
        };
        var conn = new TargetConnection(this.connInterface, targetImpl, new TargetInfo() { SerialNumber=serial }, requireShell);

        /* Register the connection. */
        this.connections.Add(conn);
        this.connectionsBySerial.Add(serial, conn);

        /* Actually start connecting. */
        var (res, info) = await targetImpl.ConnectAsync();

        /* Update the connection's info. */
        conn.UpdateInfo(info);

        /* Notify observers. */
        this.TargetUpdateEvent?.Invoke(conn, TargetEventType.Connecting, tempInfo);
    }

    public async Task DisconnectTargetAsync(string serial)
    {
        /* Skip if this target isn't registered. */
        if (!this.connectionsBySerial.TryGetValue(serial, out var conn))
            return;

        await this.DisconnectTargetImplAsync(conn);
    }

    private async Task DisconnectTargetImplAsync(TargetConnection conn)
    {
        /* Unregister the target. */
        this.connectionsBySerial.Remove(conn.Info.SerialNumber);
        this.connections.Remove(conn);

        /* Disconnect the target. */
        _ = conn.DisconnectImplAsync();

        /* Notify observers of the disconnect. */
        var newInfo = new TargetInfo()
        {
            SerialNumber   = conn.Info.SerialNumber,
            Address        = conn.Info.Address,
            Status         = TargetStatus.Disconnected,
            ConnectionType = conn.Info.ConnectionType,
            BcidVersion    = conn.Info.BcidVersion
        };
        this.TargetUpdateEvent?.Invoke(conn, TargetEventType.Disconnected, newInfo);
    }

    private Task OnTargetConnectionTimeout(TargetConnection conn)
    {
        /* Disconnect the target. */
        return this.OnTargetConnectionFailure(conn, "connect timeout elapsed");
    }

    private async Task OnTargetShellConnectionDone(TargetConnection conn)
    {
        /* If connecting, send a connected event to observers. */
        if (conn.Info.Status == TargetStatus.Connecting)
        {
            var newInfo = new TargetInfo()
            {
                SerialNumber   = conn.Info.SerialNumber,
                Address        = conn.Info.Address,
                Status         = TargetStatus.Connected,
                ConnectionType = conn.Info.ConnectionType,
                BcidVersion    = conn.Info.BcidVersion
            };
            await conn.OnTargetEvent(TargetEventType.Connected, newInfo);

            try
            {
                this.TargetUpdateEvent?.Invoke(conn, TargetEventType.Connected, newInfo);
            }
            catch (Exception e)
            {
                Debug.WriteLine("[target] OnTargetShellConnectionDone: unknown exception:\n{0}", e);
                DebugUtil.DebugBreak();
            }
        }
    }

    private async Task OnTargetConnectionFailure(TargetConnection conn, string message)
    {
        /* Disconnect the target. */
        await this.DisconnectTargetImplAsync(conn);

        /* Notify observers. */
        this.TargetConnectionFailureEvent?.Invoke(conn, message);
    }

    private async Task OnTargetEvent(TargetEventType type, TargetInfo info)
    {
        /* Check if we already have a connection object registered. */
        if (!this.connectionsBySerial.TryGetValue(info.SerialNumber, out var conn) && type != TargetEventType.Disconnected)
        {
            /* Create a new proxy. */
            var targetImpl = this.managerImpl.CreateTarget(info.SerialNumber);

            /* Create and register a new connection object. */
            conn = new TargetConnection(this.connInterface,targetImpl, info, true);
        }
        else if (type == TargetEventType.Disconnected)
        {
            /* This target wasn't register but disconnected... do nothing. */
            return;
        }

        /* Notify the target. */
        await conn!.OnTargetEvent(type, info);

        /* Update type if target changed status. */
        info = conn!.Info;
        if (info.Status == TargetStatus.Connecting)
            type = TargetEventType.Connecting;

        /* If disconnected, dispose the connection. */
        if (type == TargetEventType.Disconnected)
        {
            conn!.Dispose();
            this.connections.Remove(conn);
            this.connectionsBySerial.Remove(info.SerialNumber);
        }

        /* If disconnecting, deregister the target. */
        if (type == TargetEventType.Disconnected)
        {
            conn?.Dispose();
            this.connectionsBySerial.Remove(info.SerialNumber);
            this.connections.Remove(conn!);
        }

        /* Notify all observers, defer connected events. */
        this.TargetUpdateEvent?.Invoke(conn!, type, info);
    }

    private async Task TargetDiscoveryWorker()
    {
        while (true)
        {
            /* Wait for an event. */
            DiscoverTargetReply reply;
            try {
                reply = await this.implContext.DiscoverTargetAsync(this.targetDiscoveryCts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception)
            {
                Debug.WriteLine("TODO: TargetDiscovery exception");
                DebugUtil.DebugBreak();
                return;
            }
            if (reply.Result != TargetResult.Success)
                continue;

            /* Record the target. */
            this.discoveredTargets.Add(reply.Info);
            
            /* Forward the discovery to our observers. */
            this.TargetDiscoveredEvent?.Invoke(reply.Info);
        }
    }

    private async Task TargetEventWorker()
    {
        while (true)
        {
            /* Wait for an event. */
            GetTargetUpdateReply reply;
            try
            {
                reply = await this.implContext.GetTargetUpdateAsync(this.targetEventCts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception)
            {
                Debug.WriteLine("TODO: TargetEvent exception");
                DebugUtil.DebugBreak();
                return;
            }
            if (reply.Result != TargetResult.Success)
                continue;

            /* Process the event. */
            await this.OnTargetEvent(reply.EventType, reply.Info);
        }
    }
}
