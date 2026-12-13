using Test.htcs;

namespace Test.Htcs;

public class TargetSocketManager : IDisposable
{
    private class UnboundSocket : IHostSocket
    {
        public override void Dispose() {}
        
        public override HostSocketType GetPortType() => HostSocketType.Unbound;

        public override PortInfo GetPortInfo() => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
        
        public override Task<(IHostSocket, SockAddrHtcs)> AcceptAsync(CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
    
        public override void Listen(int backlog) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);

        public override Task<int> SendAsync(ArraySegment<byte> buffer, int flags, CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
        public override Task<int> RecvAsync(ArraySegment<byte> buffer, int flags, CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
    }

    private class SocketInfo
    {
        public int fd;
        public IHostSocket socket;

        public SocketInfo(int fd, IHostSocket socket)
        {
            this.fd = fd;
            this.socket = socket;
        }
    }
    
    private readonly IHostSocketManager hostSocketManager;
    private readonly FileDescriptorManager<SocketInfo?> fileDescriptorManager = new(100);
    private readonly Dictionary<IHostSocket, int> socketFdMap = new();
    private readonly List<SocketInfo> targetSockets = new();
    private readonly List<SocketInfo> targetPorts = new();
    private readonly SemaphoreSlim socketsLock = new(1);
    private readonly string peerName;
    
    private readonly List<EventRecorder<PortEvent>> portEvObservers = new();

    public int PortCount => targetPorts.Count;
    
    public TargetSocketManager(IHostSocketManager hostSocketManager, string peerName)
    {
        this.hostSocketManager = hostSocketManager;
        this.peerName = peerName;
    }

    public void Dispose() => targetSockets.ForEach(x => x.socket.Dispose());
    
    private bool DoesPortNameExist(string portName) => this.FindPortByName(portName) != null;

    private SocketInfo? FindPortByName(string portName) => targetPorts.Find((sock) => sock.socket.GetPortInfo().PortName == portName);

    
    public PortInfo? GetPortInfoByName(string portName)
    {
        var port = this.FindPortByName(portName);
        if (port is not null)
            return port?.socket.GetPortInfo();

        return null;
    }


    public async Task RegisterEventCallbackAsync(EventRecorder<PortEvent> callback)
    {
        using var s = await AsyncLockHolder.EnterAsync(this.socketsLock);
        
        if (this.portEvObservers.Contains(callback))
            return;

        /* Push creation events for all current target ports. */
        this.targetPorts.ForEach(port => callback.OnNext(new PortEvent { Info = port.socket.GetPortInfo(), Type = PortEventType.Added }));

        /* Register the callback. */
        this.portEvObservers.Add(callback);
    }
    
    public async Task UnregisterEventCallbackAsync(EventRecorder<PortEvent> callback)
    {
        using var s = await AsyncLockHolder.EnterAsync(this.socketsLock);
        this.portEvObservers.Remove(callback);
    }

    /* I should not be allowed to use one-liners */
    public List<PortInfo> GetPortInfos(int maxCount)
    {
        using var s = AsyncLockHolder.Enter(this.socketsLock);
        return this.targetPorts.Slice(0, Math.Min(maxCount, targetPorts.Count)).ConvertAll((t) => t.socket.GetPortInfo());
    }

    private SocketInfo GetSocketOrThrow(int fd)
    {
        var sock = this.fileDescriptorManager[fd];
        if (sock != null)
            return sock;
        throw new HtcsException(ErrorCode.HTCS_EBADF);
    }

    private void RebindFd(int fd, IHostSocket sock)
    {
        var old = this.fileDescriptorManager[fd];
        if (old != null)
        {
            old.socket.Dispose();
            this.fileDescriptorManager[fd].socket = sock;
        }
        else
        {
            var info = new SocketInfo(fd, sock);
            this.fileDescriptorManager[fd] = info;
            this.targetSockets.Add(info);
            this.socketFdMap.Add(info.socket, fd);
        }
    }

    private void HandleException(int fd, HtcsException exception)
    {
        /* TODO: Do any error codes require us to close a socket immediately  */
    }

    private void CloseImpl(int fd, SocketInfo sock)
    {
        /* Remove it from our local port list if it's a port. */
        if (sock.socket.GetPortType() == HostSocketType.Port)
        {
            this.targetPorts.Remove(sock);
            
            /* Send an event to each port even observer. */
            this.portEvObservers.ForEach(c => c.OnNext(new PortEvent { Info = sock.socket.GetPortInfo(), Type = PortEventType.Added }));
        }
        
        /* Deallocate the file descriptor. */
        this.fileDescriptorManager[fd] = null;
        
        /* Dispose the object. */
        sock.socket.Dispose();
        
        /* Remove it from other lists. */
        this.socketFdMap.Remove(sock.socket);
        this.targetSockets.Remove(sock);
    }

    public int CreateSocket()
    {
        /* Allocate a file descriptor. */
        int fd = this.fileDescriptorManager.AllocateFileDescriptor();
        if (fd < 0)
            throw new HtcsException(ErrorCode.HTCS_EMFILE);
        
        /* Create a unbound socket. */
        var sock = new UnboundSocket();
        this.RebindFd(fd, sock);
        
        return fd;
    }

    public void Close(int fd)
    {
        var sock = this.GetSocketOrThrow(fd);
        this.CloseImpl(fd, sock);
    }

    public void Bind(int fd, SockAddrHtcs addr)
    {
        /* Is this name already in use? */
        if (this.DoesPortNameExist(addr.portName))
            throw new HtcsException(ErrorCode.HTCS_EADDRINUSE);
        
        /* Find the current socket. */
        var sock = this.GetSocketOrThrow(fd).socket;
        
        /* It must not be unbound. */
        if (sock.GetPortType() != HostSocketType.Port)
            throw new HtcsException(ErrorCode.HTCS_EINVAL);
        
        /* Create a new port. */
        addr.peerName = this.peerName;
        var port = this.hostSocketManager.CreatePort(addr);
        
        /* Bind it to fd. */
        this.RebindFd(fd, port);
    }

    public void Listen(int fd, int backlogCount)
    {
        var sock = this.GetSocketOrThrow(fd).socket;
        sock.Listen(backlogCount);
    }

    public async ValueTask<(int, SockAddrHtcs)> AcceptAsync(int fd, CancellationToken ct)
    {
        var socket = this.GetSocketOrThrow(fd);
        
        /* Try to accept a session. */
        var (sessSock, sessInfo) = await socket.socket.AcceptAsync(ct);
        
        /* Try to allocate a file descriptor. */
        int sessFd = this.fileDescriptorManager.AllocateFileDescriptor();
        if (sessFd < 0)
        {
            sessSock.Dispose();
            throw new HtcsException(ErrorCode.HTCS_EMFILE);
        }
        
        /* Bind to the file desc. */
        this.RebindFd(sessFd, sessSock);

        return (sessFd, sessInfo);
    }

    public async ValueTask ConnectAsync(int fd, SockAddrHtcs addr, CancellationToken ct)
    {
        /* Find the current socket. */
        var sock = this.GetSocketOrThrow(fd);
        
        /* It must not be unbound. */
        if (sock.socket.GetPortType() != HostSocketType.Unbound)
            throw new HtcsException(ErrorCode.HTCS_EISCONN);
        
        /* Try to create a connection. */
        var sess = await this.hostSocketManager.CreateSession(addr);
        
        /* Bind it. */
        this.RebindFd(fd, sess);
    }

    public async ValueTask<int> RecvAsync(int fd, ArraySegment<byte> buffer, int flags, CancellationToken ct)
    {
        var sock = this.GetSocketOrThrow(fd);
        return await sock.socket.RecvAsync(buffer, flags, ct);
    }

    public async ValueTask<int> SendAsync(int fd, ArraySegment<byte> buffer, int flags, CancellationToken ct)
    {
        var sock = this.GetSocketOrThrow(fd);
        return await sock.socket.SendAsync(buffer, flags, ct);
    }

    private List<IHostSocket> GetSocketListFromFdList(List<int> fds)
    {
        List<IHostSocket> socks = new(fds.Count);
        foreach (var fd in fds)
        {
            var sock = this.GetSocketOrThrow(fd);
            socks.Add(sock.socket);
        }

        return socks;
    }

    private void PopulateFdList(List<int> fdList, List<IHostSocket> socks)
    {
        fdList.Clear();
        foreach (var sock in socks)
        {
            fdList.Add(this.socketFdMap[sock]);
        }
    }
    
    public async ValueTask SelectAsync(List<int> readFds, List<int> writeFds, List<int> errorFds, CancellationToken ct)
    {
        /* Convert fd lists to socket lists. */
        var readSocks  = this.GetSocketListFromFdList(readFds);
        var writeSocks = this.GetSocketListFromFdList(writeFds);
        var errorSocks = this.GetSocketListFromFdList(errorFds);

        /* Call Select on manager. */
        await this.hostSocketManager.Select(readSocks, writeSocks, errorSocks, ct);
        
        /* Update the fd lists. */
        this.PopulateFdList(readFds, readSocks);
        this.PopulateFdList(writeFds, writeSocks);
        this.PopulateFdList(errorFds, errorSocks);
    }
}