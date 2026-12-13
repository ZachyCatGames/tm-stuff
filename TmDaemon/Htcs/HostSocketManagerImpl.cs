using System.Diagnostics;
using Test.htcs;
using System.Net;
using System.Net.Sockets;

namespace Test.Htcs;

public class HostSocketManagerImpl : IHostSocketManager
{
    private abstract class HostSocketImplBase : IHostSocket
    {
        protected HostSocketManagerImpl parent;
        private PortInfo portInfo;
        
        public Socket Socket { get; init; }
        
        /* These refer to the host end. I.e., can host call Send/Recv */
        public abstract bool CanRead { get; }
        public abstract bool CanWrite { get; }
        public abstract bool CheckError { get; }

        public HostSocketImplBase(HostSocketManagerImpl parent, Socket socket, PortInfo portInfo)
        {
            this.parent   = parent;
            this.portInfo = portInfo;
            this.Socket   = socket;
        }

        public override PortInfo GetPortInfo() => this.portInfo;

        public SockAddrHtcs GetAddress() => new SockAddrHtcs(HtcsAddressFamily.Htcs, this.portInfo.PeerName, this.portInfo.PortName);

        public abstract void SetError(SocketError error);
    }
    
    
    private class HostPortSocket : HostSocketImplBase
    {
        public override bool CanRead  => false; // TODO?
        public override bool CanWrite => false;
        public override bool CheckError => false;

        public HostPortSocket(HostSocketManagerImpl parent, Socket socket, PortInfo portInfo) : base(parent, socket, portInfo) {}
        
        public override void Dispose()
        {
            this.parent.UnregisterPort(this);
            this.Socket.Dispose();
        }
        
        public override HostSocketType GetPortType() => HostSocketType.Port;

        public override async Task<(IHostSocket, SockAddrHtcs)> AcceptAsync(CancellationToken token)
        {
            /* NOTE: using standard AcceptAsync here since it seems fine for this(?) */
            var rawSock = await this.Socket.AcceptAsync(token);
            
            /* Register the new session. */
            var sock = this.parent.RegisterSessionImpl(rawSock);

            return (sock, sock.GetAddress());
        }

        public override void Listen(int backlog) => this.Socket.Listen(backlog);
        
        public override Task<int> SendAsync(ArraySegment<byte> buffer, int flags, CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
        public override Task<int> RecvAsync(ArraySegment<byte> buffer, int flags, CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);

        public override void SetError(SocketError error)
        {
            throw new NotImplementedException();
        }
    }

    private class HostSessionSocket : HostSocketImplBase
    {
        private class SendTask
        {
            public ArraySegment<byte> buffer;
            public int flags;
            public CancellationToken ct;
            public TaskCompletionSource<int> task = new();

            public SendTask(ArraySegment<byte> buffer, int flags, CancellationToken ct)
            {
                this.buffer = buffer;
                this.flags = flags;
                this.ct = ct;
            }
        }

        private class RecvTask
        {
            public ArraySegment<byte> buffer;
            public int flags;
            public CancellationToken ct;
            public TaskCompletionSource<int> task = new();

            public RecvTask(ArraySegment<byte> buffer, int flags, CancellationToken ct)
            {
                this.buffer = buffer;
                this.flags = flags;
                this.ct = ct;
            }
        }

        private readonly Queue<SendTask> sendQueue = new();
        private readonly Queue<RecvTask> recvQueue = new();

        private SendTask? curSendTask = null;
        private RecvTask? curRecvTask = null;
        
        private readonly RingBuffer sendBuffer = new(0x10000);
        private readonly RingBuffer recvBuffer = new(0x10000);

        private readonly Lock sendLock = new();
        private readonly Lock recvLock = new();

        private ErrorCode? curError = null;

        public override bool CanRead  => !this.sendBuffer.IsEmpty; // data available from target
        public override bool CanWrite => !this.recvBuffer.IsFull; // target has free space
        public override bool CheckError => false;
        
        public HostSessionSocket(HostSocketManagerImpl parent, Socket socket, PortInfo portInfo) : base(parent, socket, portInfo) {}
        
        public override void Dispose()
        {
            this.parent.UnregisterSession(this);
            this.Socket.Dispose();
        }
        
        public override HostSocketType GetPortType() => HostSocketType.Session;
        
        public override Task<(IHostSocket, SockAddrHtcs)> AcceptAsync(CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_EINVAL);
    
        public override void Listen(int backlog) => throw new HtcsException(ErrorCode.HTCS_EINVAL);

        public override Task<int> SendAsync(ArraySegment<byte> buffer, int flags, CancellationToken token)
        {
            var l = sendLock.EnterScope();

            /* Register a send task if we have other jobs or the send buffer is full. */
            if (this.sendQueue.Count > 0 || this.sendBuffer.IsFull)
            {
                var task = new SendTask(buffer, flags, token);
                
                if (this.sendQueue.Count == 0)
                    this.curSendTask = task;
                else
                    this.sendQueue.Enqueue(task);

                return task.task.Task;
            }
            
            /* Check whether the buffer was emtpy. */
            bool wasEmpty = !this.CanRead;
            
            /* Otherwise, we can send instantly. */
            int written = this.sendBuffer.Write(data =>
            {
                int count = Math.Min(data.Count, buffer.Count);
                buffer[..count].CopyTo(data);
                buffer = buffer[count..];
                return count;
            });
            
            /* Interrupt the worker thread if the send buffer was emtpy, but now has data. */
            if (wasEmpty)
                this.parent.InterruptWorkerUnsafe();
            
            /* Create + copmlete a task. */
            var taskSrc = new TaskCompletionSource<int>();
            taskSrc.SetResult(written);
            return taskSrc.Task;
        }

        public override Task<int> RecvAsync(ArraySegment<byte> buffer, int flags, CancellationToken token)
        {
            var l = recvLock.EnterScope();

            /* Register a recv task if we have other jobs or the recv buffer is empty. */
            if (this.recvQueue.Count > 0 || this.recvBuffer.IsEmpty)
            {
                var task = new RecvTask(buffer, flags, token);
                
                if (this.recvQueue.Count == 0)
                    this.curRecvTask = task;
                else
                    this.recvQueue.Enqueue(task);

                return task.task.Task;
            }
            
            /* Check whether the recv buffer is full. */
            bool wasFull = !this.CanWrite;
            
            /* Otherwise, we can recv instantly. */
            int read = this.recvBuffer.Read(data =>
            {
                int count = Math.Min(data.Count, buffer.Count);
                data.CopyTo(buffer[..count]);
                buffer = buffer[count..];
                return count;
            });
            
            /* Interrupt the worker thread if the recv buffer was full, but now has free space. */
            if (wasFull)
                this.parent.InterruptWorkerUnsafe();
            
            /* Create + copmlete a task. */
            var taskSrc = new TaskCompletionSource<int>();
            taskSrc.SetResult(read);
            return taskSrc.Task;
        }

        public void OnSendReady()
        {
            var l = sendLock.EnterScope();
            
            /* Send data from the send buffer. */
            try
            {
                /* If the send buffer isn't empty, send from it. */
                if (!this.sendBuffer.IsEmpty)
                {
                    sendBuffer.Read(data => this.Socket.Send(data));
                    return;
                }
                
                /* If we can still send data and we have an active task, send from its buffer. */
                if (this.curSendTask != null && this.Socket.Poll(0, SelectMode.SelectRead))
                {
                    int res = this.Socket.Send(this.curSendTask.buffer);
                    this.FinishSendTask(res);
                }
            }
            catch (SocketException e)
            {
                this.FinishSendTask(-1, new HtcsException(ErrorConversion.SocketErrorToError(e.SocketErrorCode)));
            }
        }

        public void OnRecvReady()
        {
            var l = recvLock.EnterScope();
            
            /* Send data from the send buffer. */
            try
            {
                /* If we have an in-progress task, just write directly into its buffer. */
                if (this.curRecvTask != null)
                {
                    int res = this.Socket.Receive(this.curRecvTask.buffer);
                    this.FinishRecvTask(res);
                }
                else
                    sendBuffer.Read(data => this.Socket.Receive(data));
            }
            catch (SocketException e)
            {
                this.FinishRecvTask(-1, new HtcsException(ErrorConversion.SocketErrorToError(e.SocketErrorCode)));
            }
        }

        public override void SetError(SocketError err)
        {
            
        }

        private void FinishSendTask(int res, HtcsException? e = null)
        {
            Debug.Assert(this.curSendTask != null);
            if (e != null)
                this.curSendTask.task.SetException(e);
            else
                this.curSendTask.task.SetResult(res);
            
            if (this.sendQueue.Count > 0)
                this.curSendTask = this.sendQueue.Dequeue();
            else
                this.curSendTask = null;
        }

        private void FinishRecvTask(int res, HtcsException? e = null)
        {
            Debug.Assert(this.curRecvTask != null);
            if (e != null)
                this.curRecvTask.task.SetException(e);
            else
                this.curRecvTask.task.SetResult(res);
            
            if (this.recvQueue.Count > 0)
                this.curRecvTask = this.recvQueue.Dequeue();
            else
                this.curRecvTask = null;
        }
    }

    private struct PortCollection
    {
        public Dictionary<string, HostPortSocket> ports = new();
        
        public PortCollection() {}
    }
    
    private Thread workThread;
    private Socket selectWakeSocket;

    private List<HostSocketImplBase> sockets = new();
    private Dictionary<Socket, HostSocketImplBase> socketMap = new();

    private Dictionary<string, PortCollection> peerList = new();

    private void SetupSelectWakeSocket()
    {
        this.selectWakeSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        this.selectWakeSocket.Bind(new IPEndPoint(0,0));
        this.selectWakeSocket.Listen(1);
    }
    
    public HostSocketManagerImpl()
    {
        this.workThread = new(WorkThread);
        this.workThread.Start();
    }

    public override IHostSocket CreatePort(SockAddrHtcs addr)
    {
        /* Create a new socket. */
        var rawSock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        
        /* Bind it to any port. */
        rawSock.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        
        /* Get port info. */
        var ep = (IPEndPoint)rawSock.LocalEndPoint;
        var info = new PortInfo()
        {
            Ip = 0x0100007F,
            Port = (uint)ep.Port,
            PeerName = addr.peerName,
            PortName = addr.portName
        };
        
        /* Create a port object. */
        var port = new HostPortSocket(this, rawSock, info);
        
        /* Create an entry for this peer if needed. */
        if (!this.peerList.TryGetValue(addr.peerName, out var ports))
        {
            ports = new PortCollection();
            this.peerList.Add(addr.peerName, ports);
        }
        
        /* Register the port. */
        ports.ports.Add(addr.portName, port);
        this.sockets.Add(port);
        this.socketMap.Add(port.Socket, port);

        return port;
    }

    public override Task<IHostSocket> CreateSession(SockAddrHtcs addr)
    {
        throw new HtcsException(ErrorCode.HTCS_EUNKNOWN);
    }

    public override void RegisterHostPort(SockAddrHtcs addr, IPEndPoint ip)
    {
        throw new HtcsException(ErrorCode.HTCS_EUNKNOWN);
    }

    public override Task Select(List<IHostSocket> readSocks, List<IHostSocket> writeSockets, List<IHostSocket> errorSockets, CancellationToken token)
    {
        throw new HtcsException(ErrorCode.HTCS_EUNKNOWN);
    }

    private void UnregisterSocketImpl(HostSocketImplBase sock)
    {
        this.sockets.Remove(sock);
        this.socketMap.Remove(sock.Socket);
    }

    private void UnregisterPort(HostPortSocket sock)
    {
        this.UnregisterSocketImpl(sock);
        this.peerList.Remove(sock.GetAddress().portName);
    }

    private void UnregisterSession(HostSessionSocket sock) => this.UnregisterSocketImpl(sock);
    
    private HostSessionSocket RegisterSessionImpl(Socket rawSock)
    {
        var ep = (IPEndPoint)rawSock.RemoteEndPoint;
        var info = new PortInfo()
        {
            Ip = 0x0100007F,
            Port = (uint)ep.Port,
            PeerName = "Host", // TODO
            PortName = ""
        };
        
        var sock = new HostSessionSocket(this, rawSock, info);

        sockets.Add(sock);
        socketMap.Add(rawSock, sock);

        return sock;
    }

    private void InterruptWorkerUnsafe() => this.selectWakeSocket.Dispose();
    
    private void WorkThread()
    {
        while (true)
        {
            /* Setup the socket lists. */
            var readList = new List<Socket>();
            var writeList = new List<Socket>();
            var errorList = new List<Socket>();
            foreach (var socket in this.sockets)
            {
                if (socket.CanRead)
                    readList.Add(socket.Socket);
                if (socket.CanWrite)
                    writeList.Add(socket.Socket);
                if (socket.CheckError)
                    errorList.Add(socket.Socket);
            }
        
            /* Add the interrupt socket. */
            errorList.Add(this.selectWakeSocket);
        
            /* Wait for smth to happen. */
            Socket.Select(readList, writeList, errorList, -1);

            foreach (var sock in errorList)
            {
                /* TODO */
            }
            
            /* Perform any receives. */
            foreach (var sock in readList)
            {
                if (!this.socketMap.TryGetValue(sock, out var sockBase))
                    continue;

                Debug.Assert(sockBase.GetPortType() == HostSocketType.Session);

                var sockSess = (HostSessionSocket)sockBase;
                sockSess.OnRecvReady();
            }
            
            /* Perform any sends. */
            foreach (var sock in writeList)
            {
                if (!this.socketMap.TryGetValue(sock, out var sockBase))
                    continue;

                Debug.Assert(sockBase.GetPortType() == HostSocketType.Session);

                var sockSess = (HostSessionSocket)sockBase;
                sockSess.OnSendReady();
            }
        }
    }
}