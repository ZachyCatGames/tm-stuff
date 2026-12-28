using System.Diagnostics;
using System.Net;
using System.Security.AccessControl;
using Test.Htcs;
using Test.RemoteVideo;
using Test.Services;
using Test.Services.dbg;
using Test.Services.env;
using Test.Services.hio;
using Test.Services.htcs;
using Test.Services.powermanagement;
using Test.Services.test;
using Test.TargetManager;

namespace Test.Target;

public class Target : IDisposable
{
    private class TargetPmObserver : IPmObserver
    {
        private readonly Target parent;

        public TargetPmObserver(Target target)
        {
            this.parent = target;
        }

        public Task NotifyStateChange(TargetEventType trans) => this.parent.OnPmStateChanged(trans);

        public Task NotifySuspend() => this.parent.OnSuspend();
    }

    private const string RemoteVideoPortName = "iywys@$remoteVideo";

    private const int BcidVersionForPmStateUpdates          = 66;
    private const int BcidVersionForHtcsSendProgressUpdates = 93;
    
    private readonly ITargetManager parent;

    private readonly SemaphoreSlim asyncLock = new(1);
    
    private readonly ServiceManager serviceManager;
    private readonly IPacketManager packetManager;
    
    private readonly HostTaskIdAllocator taskIdAlloc = new ();

    private readonly HostFilesystemManager hostfsManager;

    private readonly IHostSocketManager  hostSocketManager;
    private readonly TargetSocketManager targetSocketManager;

    private readonly HostHtcsService        htcsService;
    private readonly HostIOService          hioService;
    private readonly HostDirectoryIOService hioDirService;
    private readonly HostEnvService         envService;
    private readonly HostDebugService       debugService;
    private readonly HostPmService          pmService;
    //private readonly ProxyService           perfService;

    private int currentContextId;
    private readonly Dictionary<int, TargetClientContext> clientContexts = new();

    private SemaphoreSlim remoteVideoLock = new(1);
    private RemoteVideoServer? remoteVideoServer = null;
    
    public TargetInfo Info { get; private set; }

    public bool IsSuspended => this.Info.Status == TargetStatus.MinimalSleep || this.Info.Status == TargetStatus.Asleep;
    
    public bool SupportsPmStateUpdates          => BcidVersionForPmStateUpdates <= Info.BcidVersion;
    public bool SupportsHtcsSendProgressUpdates => BcidVersionForHtcsSendProgressUpdates <= Info.BcidVersion;

    public string LogPrefix => string.Format("[target {0}] ", this.Info.SerialNumber);

    private async Task OnPmStateChanged(TargetEventType trans)
    {
        Debug.WriteLine(LogPrefix + "changing power state to: " + trans);

        /* Update our state as appropriate. */
        switch (trans)
        {
            case TargetEventType.Suspending:
            case TargetEventType.MinimalSleep:
            {
                this.Info.Status = TargetStatus.MinimalSleep;
                break;
            }
            case TargetEventType.Asleep:
            {
                this.Info.Status = TargetStatus.Asleep;
                break;
            }
            case TargetEventType.Connected:
            {
                this.Info.Status = TargetStatus.Connected;
                break;
            }
            default:
            {
                Console.WriteLine("[target] Unreachable Pm state change: {0}", trans);
                break;
            }
        }
        
        /* Notify our parent manager. */
        this.parent.NotifyTargetPmTransition(this, trans);
    }
    
    public Target(ITargetManager parent, IHostSocketManager sockManager, ServiceManager serviceManager, IPacketManager packetManager, TargetInfo info)
    {
        this.parent = parent;
        
        this.packetManager  = packetManager;
        this.serviceManager = serviceManager;
        
        /* Set info. */
        this.Info = info;
        
        /* Setup hio and htcs managers. */
        this.hostfsManager       = new HostFilesystemManager();
        this.hostSocketManager   = sockManager;
        this.targetSocketManager = new TargetSocketManager(this.hostSocketManager, this.Info.SerialNumber);
        
        /* Create services. */
        this.htcsService   = new HostHtcsService(serviceManager, this.targetSocketManager, this.SupportsHtcsSendProgressUpdates);
        this.hioService    = new HostIOService(serviceManager, this.hostfsManager);
        this.hioDirService = new HostDirectoryIOService(serviceManager, this.hostfsManager);
        this.envService    = new HostEnvService(serviceManager);
        this.debugService  = new HostDebugService(serviceManager, this.taskIdAlloc);
        this.pmService     = new HostPmService(serviceManager, new TargetPmObserver(this), SupportsPmStateUpdates);
        //this.perfService   = new ProxyService(0xA148F3A6, serviceManager);

        /* Register services. */
        this.serviceManager.RegisterService(this.htcsService);
        this.serviceManager.RegisterService(this.hioService);
        this.serviceManager.RegisterService(this.hioDirService);
        this.serviceManager.RegisterService(this.envService);
        this.serviceManager.RegisterService(this.debugService);
        this.serviceManager.RegisterService(this.pmService);
        //this.serviceManager.RegisterService(this.perfService);

        /* Setup client context vars. */
        this.currentContextId = 0;

        /* Update our status to connected. */
        Debug.Assert(this.Info != null);
        this.Info.Status = TargetStatus.Connected;
    }
    
    public AsyncLockHolder AcquireLock() =>  AsyncLockHolder.Enter(this.asyncLock);

    public Task<AsyncLockHolder> AcquireLockAsync() => AsyncLockHolder.EnterAsync(this.asyncLock);
    
    public void Dispose()
    {
        using var l = AcquireLock();

        Debug.WriteLine(LogPrefix + "disposing");
        
        /* Lock out new tasks. */
        this.serviceManager.InitiateLock = true;
        
        /* Finalize service manager. */
        this.serviceManager.CancelAllTasks();
        this.serviceManager.Dispose();
        
        /* Tear down the packet manager. */
        this.packetManager.Dispose();
        
        /* Cancel any port event observers. */
        foreach (var ctx in this.clientContexts.Values)
            ctx.Cancel();
        
        /* Update our status to disconnected. */
        //Debug.Assert(this.Info != null);
        //this.Info.Status = TargetStatus.Disconnected;

        /* Finalize the file manager. */
        this.hostfsManager.Dispose();
        
        /* Finalize the htcs socket manager. */
        this.targetSocketManager.Dispose();

        Debug.WriteLine(LogPrefix + "disposed");
    }

    private async Task OnSuspend()
    {
        Debug.WriteLine(LogPrefix + "suspending");

        /* Tag ourself as suspended. */
        Debug.Assert(this.Info != null);
        this.Info.Status = TargetStatus.Asleep;
        
        /* Notify our packet manager. */
        await this.packetManager.NotifySuspendAsync();
    }

    public async Task NotifyResume(object obj)
    {
        Debug.WriteLine(LogPrefix + "resuming");

        Debug.Assert(this.Info != null);
        Debug.Assert(this.Info.Status == TargetStatus.Asleep);

        /* Notify pm service. */
        await this.pmService.NotifyResumed();
        
        /* Attempt resuming the packet manager. */
        await this.packetManager.NotifyResumeAsync(obj);
        
        Debug.WriteLine(LogPrefix + "resumed");
    }

    public async Task<int> InitializeClientContext(UInt64 flags)
    {
        /* Allocate a context id. */
        int contextId = Interlocked.Increment(ref currentContextId);
        
        /* Create a new client context. */
        var ctx = new TargetClientContext(flags);
        
        /* Register HTCS callback. */
        if ((flags & TargetContextFlags.HTCS) != 0)
        {
            Debug.Assert(ctx.HtcsContext != null);
            await this.targetSocketManager.RegisterEventCallbackAsync(ctx.HtcsContext);
        }
        
        /* Register the client context. */
        using (var h = await this.AcquireLockAsync())
            this.clientContexts.Add(contextId, ctx);

        return contextId;
    }

    public async Task<TargetResult> FinalizeClientContext(int contextId)
    {
        /* Find the correct context. */
        if (!this.clientContexts.TryGetValue(contextId, out var ctx))
            return TargetResult.InvalidContextId;

        /* Release the contextId. */
        using (var h = await this.AcquireLockAsync())
            this.clientContexts.Remove(contextId);
        
        /* Unregister our callback. */
        if ((ctx.Flags & TargetContextFlags.HTCS) != 0)
            await this.targetSocketManager.UnregisterEventCallbackAsync(ctx.HtcsContext);
        
        /* Cancel any push/pop operation. */
        ctx.Cancel();

        return TargetResult.Success;
    }

    public HtcsEndPoint? QueryHtcsPortByName(string portName) => this.targetSocketManager.GetPortInfoByName(portName);

    public int QueryHtcsPortCount() => this.targetSocketManager.PortCount;

    public List<HtcsEndPoint> QueryHtcsPortInfos(int maxCount) => this.targetSocketManager.GetPortInfos(maxCount);

    public async Task<(TargetResult, PortEvent?)> GetHtcsPortUpdateAsync(int contextId, CancellationToken cancelToken)
    {
        /* Find the correct context. */
        TargetClientContext? ctx;
        using (var h = await AcquireLockAsync())
        {
            if (!this.clientContexts.TryGetValue(contextId, out ctx))
                return (TargetResult.InvalidContextId, null);
        }
        
        /* This context must have HTCS events enabled. */
        if ((ctx.Flags & TargetContextFlags.HTCS) == 0)
            return (TargetResult.CtxOpNotEnabled, null);
        
        /* Wait for a port update. */
        PortEvent ev;
        try
        {
            ev = await ctx.HtcsContext.PopEvent();
        }
        catch (OperationCanceledException)
        {
            return (TargetResult.OperationCanceled, null);
        }

        return (TargetResult.Success, ev);
    }

    public async Task<(TargetResult, IPEndPoint?)> StartRemoteVideo()
    {
        using var l = new AsyncLockHolder(this.remoteVideoLock);

        /* Check if we already have an active stream. */
        if (this.remoteVideoServer != null)
            return (TargetResult.RemoteVideoAlreadyStarted, null);
        
        /* Check if the remote video port is up. */
        var ep = this.hostSocketManager.GetPortEndPoint(this.Info.SerialNumber, RemoteVideoPortName);
        if (ep == null)
            return (TargetResult.RemoteVideoPortUnavailable, null);
        
        /* Create a remote video server. */
        try
        {
            this.remoteVideoServer = await RemoteVideoServer.Create(ep, new IPEndPoint(IPAddress.Loopback, 0));
        }
        catch (Exception e)
        {
            return (TargetResult.RemoteVideoPortUnavailable, null);
        }

        return (TargetResult.Success, this.remoteVideoServer.GetPortEndpoint());
    }
    
    public async Task<TargetResult> EndRemoteVideo()
    {
        using var l = new AsyncLockHolder(this.remoteVideoLock);
        
        /* Ensure we have an active video server. */
        if (this.remoteVideoServer == null)
            return TargetResult.RemoteVideoNotStarted;
        
        /* Dispose and clear the video server. */
        this.remoteVideoServer.Dispose();
        this.remoteVideoServer = null;

        return TargetResult.Success;
    }
    
    public IPacketManager GetPacketManager()
    {
        return this.packetManager;
    }
}