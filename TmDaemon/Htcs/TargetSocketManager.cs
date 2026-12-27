
namespace Test.Htcs;

public class TargetSocketManager : IDisposable
{
    private class UnboundSocket : IHostSocket
    {
        private SocketConfig config = new();

        public void Dispose() {}

        public SocketConfig GetConfig() => this.config;
        public void SetConfig(SocketConfig conf) => this.config = conf;
        
        public HostSocketType GetSocketType() => HostSocketType.Unbound;

        public HtcsEndPoint GetLocalEndPoint() => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
        public HtcsEndPoint? GetRemoteEndPoint() => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);

        public Task<(IHostSocket, SockAddrHtcs)> AcceptAsync(CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
    
        public void Listen(int backlog) {}

        public void Shutdown(ShutdownType type) {}

        public int Fcntl(FcntlOperation op, FcntlFlag flag) => config.Fcntl(op, flag);

        public Task<int> SendAsync(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
        public Task<int> RecvAsync(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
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
    private readonly Lock socketsLock = new();
    private readonly string peerName;
    
    private readonly List<EventRecorder<PortEvent>> portEvObservers = new();

    public int PortCount => targetPorts.Count;
    
    public TargetSocketManager(IHostSocketManager hostSocketManager, string peerName)
    {
        this.hostSocketManager = hostSocketManager;
        this.peerName = peerName;
    }

    public void Dispose()
    {
        lock (this.socketsLock)
        {
            /* Close every socket. */
            this.targetSockets.ForEach(x => x.socket.Dispose());
            
            /* Force disposals to take effect. */
            this.hostSocketManager.Flush();
        }
    }
    
    private bool DoesPortNameExist(string portName) => this.FindPortByName(portName) != null;

    private SocketInfo? FindPortByName(string portName) => targetPorts.Find((sock) => sock.socket.GetLocalEndPoint().PortName == portName);

    
    public HtcsEndPoint? GetPortInfoByName(string portName)
    {
        var port = this.FindPortByName(portName);
        if (port is not null)
            return port?.socket.GetLocalEndPoint();

        return null;
    }


    public async Task RegisterEventCallbackAsync(EventRecorder<PortEvent> callback)
    {
        using var l = socketsLock.EnterScope();
        
        if (this.portEvObservers.Contains(callback))
            return;

        /* Push creation events for all current target ports. */
        this.targetPorts.ForEach(port => callback.OnNext(new PortEvent { Info = port.socket.GetLocalEndPoint(), Type = PortEventType.Added }));

        /* Register the callback. */
        this.portEvObservers.Add(callback);
    }
    
    public async Task UnregisterEventCallbackAsync(EventRecorder<PortEvent> callback)
    {
        lock(this.socketsLock)
            this.portEvObservers.Remove(callback);
    }

    /* I should not be allowed to use one-liners */
    public List<HtcsEndPoint> GetPortInfos(int maxCount)
    {
        lock (this.socketsLock)
            return this.targetPorts.Slice(0, Math.Min(maxCount, targetPorts.Count)).ConvertAll((t) => t.socket.GetLocalEndPoint());
    }

    private SocketInfo GetSocketOrThrowUnsafe(int fd)
    {
        if (fd > this.fileDescriptorManager.MaxObjectCount || fd < 0)
            throw new HtcsException(ErrorCode.HTCS_EBADF);
        var sock = this.fileDescriptorManager[fd];
        if (sock != null)
            return sock;
        throw new HtcsException(ErrorCode.HTCS_EBADF);
    }

    private SocketInfo GetSocketOrThrow(int fd)
    {
        using var l = this.socketsLock.EnterScope();
        return this.GetSocketOrThrowUnsafe(fd);
    }

    private SocketInfo RebindFd(int fd, IHostSocket sock)
    {
        var old = this.fileDescriptorManager[fd];
        if (old != null)
        {
            /* Update the new socket's config. */
            sock.SetConfig(old.socket.GetConfig());

            /* Destroy the old socket. */
            old.socket.Dispose();

            /* Update the descriptor. */
            this.fileDescriptorManager[fd].socket = sock;
            return old;
        }
        else
        {
            var info = new SocketInfo(fd, sock);
            this.fileDescriptorManager[fd] = info;
            this.targetSockets.Add(info);
            this.socketFdMap.Add(info.socket, fd);
            return info;
        }
    }

    private void CloseImpl(int fd, SocketInfo sock)
    {
        /* Remove it from our local port list if it's a port. */
        if (sock.socket.GetSocketType() == HostSocketType.Port)
        {
            this.targetPorts.Remove(sock);
            
            /* Send an event to each port even observer. */
            this.portEvObservers.ForEach(c => c.OnNext(new PortEvent { Info = sock.socket.GetLocalEndPoint(), Type = PortEventType.Added }));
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
        using var l = socketsLock.EnterScope();
        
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
        lock (this.socketsLock)
        {
            var sock = this.GetSocketOrThrowUnsafe(fd);
            this.CloseImpl(fd, sock);
        }
    }

    public void Bind(int fd, ref SockAddrHtcs addr)
    {
        IHostSocket sock;
        lock (this.socketsLock)
        {
            /* Is this name already in use? */
            if (this.DoesPortNameExist(addr.GetPortName()))
                throw new HtcsException(ErrorCode.HTCS_EADDRINUSE);

            /* Find the current socket. */
            sock = this.GetSocketOrThrowUnsafe(fd).socket;
        }

        /* It must not be unbound. */
        if (sock.GetSocketType() != HostSocketType.Unbound)
            throw new HtcsException(ErrorCode.HTCS_EINVAL);
        
        /* Create a new port. */
        addr.AssignPeerName(this.peerName);
        var port = this.hostSocketManager.CreatePort(ref addr);
        
        lock (this.socketsLock)
        {
            /* Bind it to fd. */
            var info =this.RebindFd(fd, port);
            this.targetPorts.Add(info);

            /* Notify all listeners of the new port. */
            this.portEvObservers.ForEach(x => x.OnNext(new PortEvent() { Info = port.GetLocalEndPoint(), Type = PortEventType.Added }));
        }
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

        lock (this.socketsLock)
        {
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
    }

    public async ValueTask ConnectAsync(int fd, SockAddrHtcs addr, CancellationToken ct)
    {
        /* Find the current socket. */
        var sock = this.GetSocketOrThrow(fd);
        
        /* It must not be unbound. */
        if (sock.socket.GetSocketType() != HostSocketType.Unbound)
            throw new HtcsException(ErrorCode.HTCS_EISCONN);
        
        /* Try to create a connection. */
        var sess = await this.hostSocketManager.CreateSession(ref addr);
        
        /* Bind it. */
        lock (this.socketsLock)
            this.RebindFd(fd, sess);
    }

    public async ValueTask<int> RecvAsync(int fd, ArraySegment<byte> buffer, MessageFlag flags, CancellationToken ct)
    {
        var sock = this.GetSocketOrThrow(fd);
        return await sock.socket.RecvAsync(buffer, flags, ct);
    }

    public async ValueTask<int> SendAsync(int fd, ArraySegment<byte> buffer, MessageFlag flags, CancellationToken ct)
    {
        var sock = this.GetSocketOrThrow(fd);
        return await sock.socket.SendAsync(buffer, flags, ct);
    }

    public int Fcntl(int fd, FcntlOperation op, FcntlFlag flag)
    {
        var sock = this.GetSocketOrThrow(fd);
        return sock.socket.Fcntl(op, flag);
    }

    public void Shutdown(int fd, ShutdownType type)
    {
        var sock = this.GetSocketOrThrow(fd);
        sock.socket.Shutdown(type);
    }

    private List<IHostSocket> GetSocketListFromFdList(List<int> fds)
    {
        List<IHostSocket> socks = new(fds.Count);
        foreach (var fd in fds)
        {
            var sock = this.GetSocketOrThrowUnsafe(fd);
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
    
    public async ValueTask<int> SelectAsync(List<int> readFds, List<int> writeFds, List<int> errorFds, CancellationToken ct)
    {
        /* Convert fd lists to socket lists. */
        List<IHostSocket> readSocks;
        List<IHostSocket> writeSocks;
        List<IHostSocket> errorSocks;
        lock (this.socketsLock)
        {
            readSocks  = this.GetSocketListFromFdList(readFds);
            writeSocks = this.GetSocketListFromFdList(writeFds);
            errorSocks = this.GetSocketListFromFdList(errorFds);
        }

        /* Call Select on manager. */
        int count = await this.hostSocketManager.Select(readSocks, writeSocks, errorSocks, ct);
        
        /* Update the fd lists. */
        lock (this.socketsLock)
        {
            this.PopulateFdList(readFds, readSocks);
            this.PopulateFdList(writeFds, writeSocks);
            this.PopulateFdList(errorFds, errorSocks);
        }

        return count;
    }
}