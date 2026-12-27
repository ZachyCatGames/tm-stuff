

using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;

namespace TmGui.Services;

public class TargetConnectionManager
{
    private readonly ITargetManager managerImpl;
    private readonly ITargetManager.IUserContext implContext;

    private readonly Task targetDiscoveryTask;
    private readonly Task targetEventTask;

    private readonly List<TargetConnection> connections = new();
    private readonly Dictionary<string, TargetConnection> connectionsBySerial = new();

    public delegate void TargetEventFunc(TargetEventType type, TargetInfo info);
    public delegate void TargetDiscoveredEventFunc(TargetInfo info);

    public event TargetEventFunc? TargetUpdateEvent;

    public event TargetDiscoveredEventFunc? TargetDiscoveredEvent;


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
    }

    public async Task<TargetConnectionManager> Create(ITargetManager impl)
    {
        /* Create a user context. */
        var ctx = await impl.InitializeUserContextAsync(ManagerContextFlags.TargetDiscover | ManagerContextFlags.TargetEvent);
    
        return new TargetConnectionManager(impl, ctx);
    }

    public async Task ConnectToTarget(string serial, bool requireShell)
    {
        /* Create a target proxy. */
        var targetImpl = this.managerImpl.CreateTarget(serial);

        /* Create a connection object. */
        var tempInfo = new TargetInfo()
        {
            SerialNumber = serial,
            Status = TargetStatus.Connecting
        };
        var conn = new TargetConnection(this, targetImpl, new TargetInfo() { SerialNumber=serial }, requireShell);

        /* Register the connection. */
        this.connections.Add(conn);
        this.connectionsBySerial.Add(serial, conn);

        /* Actually start connecting. */
        var (res, info) = await targetImpl.ConnectAsync();

        /* Update the connection's info. */
        conn.UpdateInfo(info);

        /* Notify observers. */
        this.TargetUpdateEvent?.Invoke(TargetEventType.Connecting, tempInfo);
    }

    private void OnTargetConnected(TargetInfo info)
    {



    }

    private void OnTargetDisconnected(TargetInfo info)
    {
        
    }

    private void OnTargetEvent(TargetEventType type, TargetInfo info)
    {
        /* Check if we already have a connection object registered. */
        if (!this.connectionsBySerial.TryGetValue(info.SerialNumber, out TargetConnection conn) && type != TargetEventType.Disconnected)
        {
            /* Create a new proxy. */
            var targetImpl = this.managerImpl.CreateTarget(info.SerialNumber);

            /* Create and register a new connection object. */
            conn = new TargetConnection(this, targetImpl, info, true);
        }
        else if (type == TargetEventType.Disconnected)
        {
            /* This target wasn't register but disconnected... do nothing. */
            return;
        }

        /* Notify the target. */
        conn?.OnTargetEvent(type, info);

        /* If disconnecting, deregister the target. */
        if (type == TargetEventType.Disconnected)
        {
            conn?.Dispose();
            this.connectionsBySerial.Remove(info.SerialNumber);
            this.connections.Remove(conn);
        }
    }

    private async Task TargetDiscoveryWorker()
    {
        while (true)
        {

        }
    }

    private async Task TargetEventWorker()
    {
        while (true)
        {
            /* Wait for an event. */
            var reply = await this.implContext.GetTargetUpdateAsync();
            if (reply.Result != TargetResult.Success)
                continue;

            /* Process the event. */
            this.OnTargetEvent(reply.EventType, reply.Info);
            switch (reply.EventType)
            {
                case TargetEventType.Connected:
                    this.OnTargetConnected(reply.Info);
                    break;
                case TargetEventType.Disconnected:
                    this.OnTargetDisconnected(reply.Info);
                    break;
                default:
                    this.OnTargetEvent(reply.EventType, reply.Info);
                    break;
            }

            /* Notify all observers, defer connected events. */
            this.TargetUpdateEvent?.Invoke(reply.EventType, reply.Info);
        }
    }
}