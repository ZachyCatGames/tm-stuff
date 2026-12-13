using Test.htcs;
using System.Net;
using System.Net.Sockets;

namespace Test.Htcs;

public class HostSocketManagerImpl
{
    private abstract class HostPortBase : IHostSocket
    {
        protected HostSocketManagerImpl parent;
        private PortInfo portInfo;
        
        public Socket Socket { get; init; }
        
        /* These refer to the host end. I.e., can host call Send/Recv */
        public abstract bool CanRead { get; }
        public abstract bool CanWrite { get; }

        public HostPortBase(HostSocketManagerImpl parent, Socket socket, PortInfo portInfo)
        {
            this.parent   = parent;
            this.portInfo = portInfo;
            this.Socket   = socket;
        }
        
        public override void Dispose()
        {
            this.Socket.Dispose();
        }

        public override PortInfo GetPortInfo() => this.portInfo;
    }
    
    
    private class HostPortSocket : HostPortBase
    {
        public override bool CanRead  => true; // TODO
        public override bool CanWrite => true;
        
        public HostPortSocket(HostSocketManagerImpl parent, Socket socket, PortInfo portInfo) : base(parent, socket, portInfo) {}
        
        public override void Dispose()
        {
            this.Socket.Dispose();
        }
        
        public override HostSocketType GetPortType() => HostSocketType.Port;
        
        public override Task<(IHostSocket, SockAddrHtcs)> Accept(CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
    
        public override void Listen() => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);

        public override Task<int> Send(ArraySegment<byte> buffer, int flags, CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
        public override Task<int> Recv(ArraySegment<byte> buffer, int flags, CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
    }

    private class HostSessionSocket : HostPortBase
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

        public override bool CanRead  => !this.sendBuffer.IsEmpty; // data available from target
        public override bool CanWrite => !this.recvBuffer.IsFull; // target has free space
        
        public HostSessionSocket(HostSocketManagerImpl parent, Socket socket, PortInfo portInfo) : base(parent, socket, portInfo) {}
        
        public override HostSocketType GetPortType() => HostSocketType.Session;
        
        public override Task<(IHostSocket, SockAddrHtcs)> Accept(CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_EINVAL);
    
        public override void Listen() => throw new HtcsException(ErrorCode.HTCS_EINVAL);

        public override Task<int> Send(ArraySegment<byte> buffer, int flags, CancellationToken token)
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
            bool wasEmpty = this.CanRead;
            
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

        public override Task<int> Recv(ArraySegment<byte> buffer, int flags, CancellationToken token)
        {
            var l = sendLock.EnterScope();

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
            bool wasFull = this.CanWrite;
            
            /* Otherwise, we can recv instantly. */
            int read = this.recvBuffer.Read(data =>
            {
                int count = Math.Min(data.Count, buffer.Count);
                data.CopyTo(buffer[..count]);
                buffer = buffer[data.Count..];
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

        public void DrainSendBuffer()
        {
            
        }

        public void PopulateRecvBuffer()
        {
        }
    }

    private Thread workThread;
    private Socket selectWakeSocket;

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

    public IHostSocket CreatePort(SockAddrHtcs addr)
    {
        throw new NotImplementedException();
    }

    public Task<IHostSocket> CreateSession(SockAddrHtcs addr)
    {
        throw new NotImplementedException();
    }

    public void RegisterHostPort(SockAddrHtcs addr, IPEndPoint ip)
    {
        throw new NotImplementedException();
    }

    public Task Select(List<IHostSocket> readSocks, List<IHostSocket> writeSockets, List<IHostSocket> errorSockets, CancellationToken token)
    {
        throw new NotImplementedException();
    }

    private void InterruptWorkerUnsafe() => this.selectWakeSocket.Dispose();
    
    private void WorkThread()
    {
        
    }
}