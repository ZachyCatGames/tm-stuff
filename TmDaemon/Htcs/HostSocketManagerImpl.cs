using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Google.Protobuf;
using Microsoft.AspNetCore.HttpOverrides;
using Test.Services.htcs;
using TmLibrary;
using TmLibrary.SocketServer;

namespace Test.Htcs;

public class HostSocketManagerImpl : IHostSocketManager
{
    private class RecvShutdownException : Exception {}

    private class SelectSet
    {
        public HashSet<IHostSocket> read;
        public HashSet<IHostSocket> write;
        public HashSet<IHostSocket> exception;
        public TaskCompletionSource task = new();
        public bool finished             = false;

        public SelectSet(HashSet<IHostSocket> readSockets, HashSet<IHostSocket> writeSockets, HashSet<IHostSocket> errorSockets)
        {
            this.read = readSockets;
            this.write = writeSockets;
            this.exception = errorSockets;
        }
    }

    private abstract class HostSocketImplBase : ISocket, IHostSocket
    {
        protected readonly HostSocketManagerImpl parent;
        
        private readonly HtcsEndPoint localEndPoint;
        private readonly HtcsEndPoint? remoteEndPoint;

        private readonly Lock selectSetsLock = new();
        private readonly List<SelectSet> readSets = new();
        private readonly List<SelectSet> writeSets = new();
        private readonly List<SelectSet> exceptionSets = new();

        public Lock ConfigLock { get; } = new();
        public SocketConfig Config { get; private set; } = new();
        
        public Socket Socket { get; init; }
        
        public abstract bool CanRead { get; }
        public abstract bool CanWrite { get; }
        public abstract bool CheckError { get; }

        public bool HasReadSets => this.readSets.Count > 0;
        
        public HostSocketImplBase(HostSocketManagerImpl parent, Socket socket, HtcsEndPoint localEndPoint, HtcsEndPoint? remoteEndPoint)
        {
            this.parent = parent;
            this.localEndPoint = localEndPoint;
            this.remoteEndPoint = remoteEndPoint;
            this.Socket = socket;
        }

        public IPEndPoint GetEndpoint() => (IPEndPoint)this.Socket.LocalEndPoint;
        
        /* IHostSocket stuff. */
        public abstract void Dispose();
        public abstract void DisposeImpl();

        public SocketConfig GetConfig() => this.Config;
        public void SetConfig(SocketConfig conf) => this.Config = conf;
        
        public abstract HostSocketType GetSocketType();
        
        public HtcsEndPoint? GetLocalEndPoint() => this.localEndPoint;
        public HtcsEndPoint? GetRemoteEndPoint() => this.remoteEndPoint;

        public abstract Task<(IHostSocket, SockAddrHtcs)> AcceptAsync(CancellationToken token);
    
        public abstract void Listen(int backlog);

        public void Shutdown(ShutdownType type)
        {
            this.Config.Shutdown(type);
        }

        public int Fcntl(FcntlOperation op, FcntlFlag flag)
        {
            lock (this.ConfigLock)
            {
                int v = this.Config.Fcntl(op, flag);
                this.OnFcntlUpdate(op, flag, v);
                return v;
            }
        }

        public virtual void OnFcntlUpdate(FcntlOperation op, FcntlFlag flag, int retval) {}

        public abstract Task<int> SendAsync(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken token);
        public abstract Task<int> RecvAsync(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken token);

        public SockAddrHtcs GetAddress() => new SockAddrHtcs(AddressFamily.HTCS_AF_HTCS, this.localEndPoint.PeerName, this.localEndPoint.PortName);
        
        /* ISocket stuff. */
        public void OnReadReady()
        {
            /* Add to select set if idle. */
            lock (this.selectSetsLock)
            {
                if (this.IsReadIdle(true))
                    this.FinishReadSelectSets();
            }

            this.OnReadReadyImpl();
        }

        public void OnWriteReady()
        {
            /* Add to select set if idle. */
            lock (this.selectSetsLock)
            {
                if (this.IsWriteIdle(true))
                    this.FinishWriteSelectSets();
            }

            this.OnWriteReadyImpl();
        }
        
        public abstract bool IsReadIdle(bool sockAvail);
        public abstract bool IsWriteIdle(bool sockAvail);
        public bool HasException() => this.Socket.Poll(0, SelectMode.SelectError);

        public abstract void OnReadReadyImpl();
        public abstract void OnWriteReadyImpl();
        
        public bool SockReadReady  => this.Socket.Poll(0, SelectMode.SelectRead);
        public bool SockWriteReady => this.Socket.Poll(0, SelectMode.SelectWrite);
        public bool SockErrorReady => this.Socket.Poll(0, SelectMode.SelectError);
        
        public void RegisterReadSelectSet(SelectSet set)  => this.RegisterSelectSetImpl(this.readSets, set);
        public void RegisterWriteSelectSet(SelectSet set) => this.RegisterSelectSetImpl(this.writeSets, set);
        public void RegisterErrorSelectSet(SelectSet set) => this.RegisterSelectSetImpl(this.exceptionSets, set);
        
        public void UnregisterReadSelectSet(SelectSet set)  => this.UnregisterSelectSetImpl(this.readSets, set);
        public void UnregisterWriteSelectSet(SelectSet set) => this.UnregisterSelectSetImpl(this.writeSets, set);
        public void UnregisterErrorSelectSet(SelectSet set) => this.UnregisterSelectSetImpl(this.exceptionSets, set);
        
        public void FinishReadSelectSets()  => this.FinishSelectSetsImpl(this.readSets,      x => x.read.Add(this));
        public void FinishWriteSelectSets() => this.FinishSelectSetsImpl(this.writeSets,     x => x.write.Add(this));
        public void FinishErrorSelectSets() => this.FinishSelectSetsImpl(this.exceptionSets, x => x.exception.Add(this));

        private void RegisterSelectSetImpl(List<SelectSet> sets, SelectSet set) => sets.Add(set);

        private void UnregisterSelectSetImpl(List<SelectSet> sets, SelectSet set) => sets.Remove(set);

        private delegate void InsertFunc(SelectSet s);
        private void FinishSelectSetsImpl(List<SelectSet> selectSets, InsertFunc insertFunc)
        {

            foreach (var set in selectSets)
            {
                insertFunc(set);
                if (!set.finished)
                {
                    set.finished = true;
                    this.parent.FinishSelectSet(set);
                }
            }
        }
    }
    
    
    private class HostPortSocket : HostSocketImplBase
    {
        private class AcceptTask
        {
            public TaskCompletionSource<(IHostSocket, SockAddrHtcs)> Task { get; } = new();
            public CancellationToken CancelToken { get; }
            public bool IsCancelled { get; set; } = false;

            public AcceptTask(CancellationToken ct)
            {
                this.CancelToken = ct;
            }
        }

        private class CancellationObserver : ICancellable
        {
            private HostPortSocket parent;
            private AcceptTask task;

            public CancellationObserver(HostPortSocket parent, AcceptTask task)
            {
                this.parent = parent;
                this.task = task;
            }

            public void Cancel()
            {
                lock (this.parent.taskLock)
                {
                    /* Cancel the task. */
                    this.task.Task.SetCanceled();
                    this.task.IsCancelled = true;

                    /* Flush cancelled tasks. */
                    this.parent.FlushCancelledTasksUnsafe();
                }
            }
        }

        private int backlog = -1;
        private bool closed = false;

        private Queue<AcceptTask> taskQueue = new();
        private Lock taskLock = new();

        private int ActiveTaskCount => this.taskQueue.Count;

        private bool IsIdle => this.ActiveTaskCount == 0;
        
        public override bool CanRead  => !this.IsIdle;
        public override bool CanWrite => false;
        public override bool CheckError => false;

        public HostPortSocket(HostSocketManagerImpl parent, Socket socket, HtcsEndPoint localEndPoint) : base(parent, socket, localEndPoint, null) {}

        public override void Dispose()
        {
            /* Do nothing if we're already closed. */
            if (this.closed)
                return;
            
            /* Mark ourself as closed. */
            this.closed = true;
            
            /* Queue ourself for destruction. */
            this.parent.UnregisterPort(this);
        }

        public override void DisposeImpl() => this.Socket.Dispose();
        
        public override HostSocketType GetSocketType() => HostSocketType.Port;

        public async override Task<(IHostSocket, SockAddrHtcs)> AcceptAsync(CancellationToken token)
        {
            try
            {
                return await this.AcceptAsyncImpl(token);
            }
            catch (TaskCanceledException)
            {
                throw new HtcsException(ErrorCode.HTCS_ENETDOWN);
            }
        }

        private Task<(IHostSocket, SockAddrHtcs)> AcceptAsyncImpl(CancellationToken token)
        {
            using var l = this.taskLock.EnterScope();

            /* Return a closed error if this socket is closed. */
            if (this.closed)
                return this.CreateErrorTask(ErrorCode.HTCS_EBADF);

            /* Return if reads were shut down. */
            /* Check if this socket has been shutdown. */
            if (this.Config.IsReadShutdown)
                return this.CreateErrorTask(ErrorCode.HTCS_ECONNABORTED); // TODO?

            /* Listen must have been called. */
            int active = this.ActiveTaskCount;
            if (this.backlog < 0)
                throw new HtcsException(ErrorCode.HTCS_ENOTCONN);

            /* If we're past the backlog count, bail. */
            if (backlog > 0 && active >= this.backlog)
                throw new HtcsException(ErrorCode.HTCS_ECONNREFUSED);

            /* If we're non-blocking and there's an ongoing accept, bail. */
            if (active > 0 && this.Config.IsNonBlocking)
                throw new HtcsException(ErrorCode.HTCS_EAGAIN);

            /* If this is the only task, try just accepting. */
            if (active == 0)
            {
                try
                {
                    var rawSock = this.Socket.Accept();

                    /* If that succeeded, register the socket and return. */
                    if (rawSock != null)
                    {
                        var sock = this.parent.RegisterSession(rawSock, this.GetLocalEndPoint().PeerName);
                        return this.CreateFinishedTask(sock);
                    }
                }
                catch (SocketException e)
                {
                    if (e.SocketErrorCode != SocketError.WouldBlock || this.Config.IsNonBlocking)
                        return this.CreateErrorTask(Conversions.SocketErrorToError(e.SocketErrorCode));
                }
                catch (Exception)
                {
                    return this.CreateErrorTask(ErrorCode.HTCS_EUNKNOWN);
                }
            }

            bool idle = this.IsIdle;

            /* Create and register a new task. */
            var task = new AcceptTask(token);
            this.taskQueue.Enqueue(task);

            /* If we were idle before, wake the socket mgr. */
            if (idle)
                this.parent.manager.InterruptWorker();

            /* Register a cancellation object. */
            this.parent.RegisterCancellationObject(task.CancelToken.WaitHandle, new CancellationObserver(this, task));

            return task.Task.Task; // lol
        }

        private Task<(IHostSocket, SockAddrHtcs)> CreateFinishedTask(HostSessionSocket sock)
        {
            var src = new TaskCompletionSource<(IHostSocket, SockAddrHtcs)>();
            src.SetResult((sock, sock.GetAddress()));
            return src.Task;
        }

        private Task<(IHostSocket, SockAddrHtcs)> CreateErrorTask(ErrorCode error)
        {
            var src = new TaskCompletionSource<(IHostSocket, SockAddrHtcs)>();
            src.SetException(new HtcsException(error));
            return src.Task;
        }

        private void FinishTask(HostSessionSocket sock)
        {
            var top = this.taskQueue.Dequeue();
            top.Task.SetResult((sock, sock.GetAddress()));
            this.parent.UnregisterCancellationObject(top.CancelToken.WaitHandle);
        }

        private void FinishTaskWithException(Exception error)
        {
            var top = this.taskQueue.Dequeue();
            top.Task.SetException(error);
            this.parent.UnregisterCancellationObject(top.CancelToken.WaitHandle);
        }

        private void FinishTaskWithError(ErrorCode error) => this.FinishTaskWithException(new HtcsException(error));

        public override void Listen(int backlog)
        {
            using var l = this.taskLock.EnterScope();

            /* Raise to 0 if below 0. */
            if (backlog < 0)
                backlog = 0;

            this.backlog = backlog;
            this.Socket.Listen(backlog);
        }

        public override void OnFcntlUpdate(FcntlOperation op, FcntlFlag flag, int retval)
        {
            /* Update non blocking flag. */
            if (op == FcntlOperation.HTCS_F_SETFL)
                this.Socket.Blocking = !this.Config.IsNonBlocking;
        }
        
        public override Task<int> SendAsync(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);
        public override Task<int> RecvAsync(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_ENOTCONN);

        public override void OnReadReadyImpl()
        {
            using var l = this.taskLock.EnterScope();

            /* Do nothing if we have no tasks. */
            if (this.IsIdle)
                return;

            /* NOTE: using standard AcceptAsync here since it seems fine for this(?) */
            Socket rawSock;
            try
            {
                rawSock = this.Socket.Accept();
            }
            catch (SocketException e)
            {
                if (e.SocketErrorCode != SocketError.WouldBlock)
                    this.FinishTaskWithError(ResultConversion.SocketToHtcs(e.SocketErrorCode));
                return;
            }
            catch (ObjectDisposedException)
            {
                this.FinishTaskWithError(ErrorCode.HTCS_EINTR);
                return;
            }
            catch (Exception)
            {
                this.FinishTaskWithError(ErrorCode.HTCS_EUNKNOWN);
                return;
            }

            /* Register the new session. */
            HostSessionSocket sock;
            try
            {
                sock = this.parent.RegisterSession(rawSock, this.GetLocalEndPoint().PeerName);
            }
            catch (Exception e)
            {
                this.FinishTaskWithException(e);
                return;
            }

            /* Finish the top task. */
            this.FinishTask(sock);

            /* Flush any canceled tasks. */
            this.FlushCancelledTasksUnsafe();
        }

        private void FlushCancelledTasksUnsafe()
        {
            while (this.taskQueue.Count > 0 && this.taskQueue.Peek().IsCancelled)
                this.taskQueue.Dequeue();
        }

        public override void OnWriteReadyImpl()
        {
            Debug.Assert(false);
        }
        
        public override bool IsReadIdle(bool sockAvail) => sockAvail && this.IsIdle;

        public override bool IsWriteIdle(bool sockAvail) => false;
    }

    private class HostSessionSocket : HostSocketImplBase
    {
        private class SendTask
        {
            public ArraySegment<byte> buffer;
            public MessageFlag flags;
            public CancellationToken ct;
            public TaskCompletionSource<int> task = new();
            public int sent;
            public bool isCancelled = false;

            public SendTask(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken ct, int sent)
            {
                this.buffer = buffer;
                this.flags = flags;
                this.ct = ct;
                this.sent = sent;
            }

            public void Advance(int size)
            {
                Debug.Assert(size <= this.buffer.Count);
                
                this.sent += size;
                this.buffer = this.buffer[size..];
            }

            public bool Finished => this.buffer.Count == 0;
        }

        private class RecvTask
        {
            public ArraySegment<byte> buffer;
            public MessageFlag flags;
            public CancellationToken ct;
            public TaskCompletionSource<int> task = new();
            public int received;
            public bool isCancelled = false;

            public SocketFlags RecvFlags;

            public bool IsPeekEnabled => (flags & MessageFlag.MSG_PEEK) != 0;

            public bool IsDone => this.IsPeekEnabled || this.buffer.Count == 0;

            public RecvTask(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken ct, int received)
            {
                this.buffer = buffer;
                this.flags = flags;
                this.ct = ct;
                this.received = received;

                this.RecvFlags = SocketFlags.None;
                if (this.IsPeekEnabled)
                    this.RecvFlags |= SocketFlags.Peek;
                
            }
            
            public void Advance(int size)
            {
                Debug.Assert(size <= this.buffer.Count);
                
                this.received += size;
                this.buffer = this.buffer[size..];
            }
            
            public bool Finished => this.buffer.Count == 0;
        }

        private class SendCancellationObserver : ICancellable
        {
            private HostSessionSocket sock;
            private SendTask task;
            public SendCancellationObserver(HostSessionSocket s, SendTask t)
            {
                this.sock = s;
                this.task = t;
            }

            public void Cancel() => this.sock.CancelSendTask(task);
        }
        
        private class RecvCancellationObserver : ICancellable
        {
            private HostSessionSocket sock;
            private RecvTask task;
            public RecvCancellationObserver(HostSessionSocket s, RecvTask t)
            {
                this.sock = s;
                this.task = t;
            }

            public void Cancel() => this.sock.CancelRecvTask(task);
        }

        private readonly Queue<SendTask> sendQueue = new();
        private readonly Queue<RecvTask> recvQueue = new();

        private SendTask? curSendTask = null;
        private RecvTask? curRecvTask = null;
        
        private readonly RingBuffer sendBuffer = new(0x10000);
        private readonly RingBuffer recvBuffer = new(0x10000);

        private readonly Lock sendLock = new();
        private readonly Lock recvLock = new();

        private ErrorCode? sendError = null;
        private ErrorCode? recvError = null;
        
        private bool recvShutdownDone = false;
        private bool closed = false;
        
        public int SessionId { get; init; }
        
        public override bool CanRead  => !this.recvBuffer.IsFull && this.sendError == null && !this.recvShutdownDone; // target has free space
        public override bool CanWrite => !this.sendBuffer.IsEmpty && this.recvError == null; // data available from target
        public override bool CheckError => false;

        public HostSessionSocket(HostSocketManagerImpl parent, Socket socket, HtcsEndPoint localEndPoint,
            HtcsEndPoint remoteEndPoint, int sessionId) : base(parent, socket, localEndPoint, remoteEndPoint)
        {
            this.SessionId = sessionId;
        }
        
        public override void Dispose()
        {
            /* Do nothing if we're already closed. */
            if (this.closed)
                return;
            
            /* Mark ourself as closed. */
            this.closed = true;
            
            /* Queue ourself for destruction. */
            this.parent.UnregisterSession(this);
        }

        public override void DisposeImpl()
        {
            Debug.Assert(this.closed);
            
            /* Finish all tasks w/ EBADF. */
            while (this.curSendTask != null)
                this.FinishSendTaskUnsafe(-1, new HtcsException(ErrorCode.HTCS_EBADF));
            while (this.curRecvTask != null)
                this.FinishRecvTaskUnsafe(-1, new HtcsException(ErrorCode.HTCS_EBADF));
            
            /* Destroy our socket. */
            this.Socket.Dispose();
        }
        
        public override HostSocketType GetSocketType() => HostSocketType.Session;
        
        public override Task<(IHostSocket, SockAddrHtcs)> AcceptAsync(CancellationToken token) => throw new HtcsException(ErrorCode.HTCS_EINVAL);
    
        public override void Listen(int backlog) => throw new HtcsException(ErrorCode.HTCS_EINVAL);

        public override async Task<int> SendAsync(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken token)
        {
            Debug.WriteLine($"[HostSockMgr] Send: size={buffer.Count}, flags={flags}");

            try
            {
                return await this.SendAsyncImpl(buffer, flags, token);
            }
            catch (TaskCanceledException)
            {
                throw new HtcsException(ErrorCode.HTCS_ENETDOWN);
            }
        }

        private Task<int> SendAsyncImpl(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken token)
        {
            using var l = sendLock.EnterScope();

            /* Return a closed error if this socket is closed. */
            if (this.closed)
                return this.CreateErrorTask(ErrorCode.HTCS_EBADF);

            /* Return if the socket was shut down. */
            if (this.Config.IsWriteShutdown)
                return this.CreateErrorTask(ErrorCode.HTCS_ECONNABORTED);

            /* Check if we hit an error. */
            if (this.sendQueue.Count == 0 && this.sendError != null)
            {
                var err = this.sendError;
                this.sendError = null;
                return CreateErrorTask((ErrorCode)this.sendError);
            }

            /* If this is the first / only task and the buffer isn't full, try immediately copying. */
            int initialSent = 0;
            if (this.sendQueue.Count == 0 && !this.sendBuffer.IsFull)
            {
                /* Check whether the buffer was emtpy. */
                bool wasEmpty = this.sendBuffer.IsEmpty;
            
                /* Otherwise, we can send instantly. */
                initialSent = this.CopyBufferToSendBufferUnsafe(buffer);
            
                /* Interrupt the worker thread if the send buffer was emtpy, but now has data. */
                if (wasEmpty)
                    this.parent.manager.InterruptWorker();
            
                /* Create + copmlete a task if we copied everything. */
                if (initialSent == buffer.Count)
                    return this.CreateFinishedTask(initialSent);

                /* Advance the buffer. */
                buffer = buffer[initialSent..];
            }
            
            /* Register a send task if we have other jobs or the send buffer is full. */
            var task = new SendTask(buffer, flags, token, initialSent);
            if (this.sendQueue.Count == 0)
                this.curSendTask = task;
            else 
                this.sendQueue.Enqueue(task);
            
            /* Register a cancellation object. */
            this.parent.RegisterCancellationObject(task.ct.WaitHandle, new SendCancellationObserver(this, task));

            return task.task.Task;
        }

        public override async Task<int> RecvAsync(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken token)
        {
            try
            {
                return await this.RecvAsyncImpl(buffer, flags, token);
            }
            catch (TaskCanceledException)
            {
                throw new HtcsException(ErrorCode.HTCS_ENETDOWN);
            }
        }

        private Task<int> RecvAsyncImpl(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken token)
        {
            using var l = recvLock.EnterScope();

            /* Check if peek is enabled. */
            bool peek = (flags & MessageFlag.MSG_PEEK) != 0;
            
            /* Return a closed error if this socket is closed. */
            if (this.closed)
                return this.CreateErrorTask(ErrorCode.HTCS_EBADF);

            /* Check if this socket has been shutdown. */
            if (this.Config.IsReadShutdown || this.recvShutdownDone)
                return this.CreateFinishedTask(0);

            /* Check if we hit an error. */
            if (this.recvQueue.Count == 0 && this.recvError != null)
            {
                var err = this.recvError;
                this.recvError = null;
                return CreateErrorTask((ErrorCode)this.sendError);
            }

            /* If this is the first/only task, try pulling data directly off the buffer. */
            int initialReceived = 0;
            if (this.recvQueue.Count == 0 && !this.recvBuffer.IsEmpty)
            {
                /* Check whether the recv buffer is full. */
                bool wasFull = this.recvBuffer.IsFull;
            
                /* Otherwise, we can recv instantly. */
                initialReceived = this.recvBuffer.Read(data =>
                {
                    int count = Math.Min(data.Count, buffer.Count);
                    data.CopyTo(buffer[..count]);
                    buffer = buffer[count..];
                    return count;
                }, peek);

                /* Interrupt the worker thread if the recv buffer was full, but now has free space. */
                if (wasFull)
                    this.parent.manager.InterruptWorker();
            
                /* Create + copmlete a task. */
                if (buffer.Count == 0 || peek)
                    return this.CreateFinishedTask(initialReceived);
            }
            
            /* Register a recv task if we have other jobs or the recv buffer is empty. */
            var task = new RecvTask(buffer, flags, token, initialReceived);
            
            if (this.recvQueue.Count == 0)
                this.curRecvTask = task;
            else
                this.recvQueue.Enqueue(task);
            
            /* Register a cancellation object. */
            this.parent.RegisterCancellationObject(task.ct.WaitHandle, new RecvCancellationObserver(this, task));
            
            return task.task.Task;
        }
        
        /*
         * NOTE: it shouldn't ever be possible for a current task to be cancelled due to cancelled tasks being
         * flushed any time the task queues are updated or a task is cancelled.
         * */
        private void CancelSendTask(SendTask task)
        {
            /* Mark the task as cancelled. */
            lock (sendLock)
            {
                /* Mark the task as cancelled. */
                Debug.Assert(this.curSendTask == task || this.sendQueue.Contains(task));
                task.task.SetCanceled();
                task.isCancelled = true;
                
                /* Flush out upcoming cancelled tasks. */
                this.FlushCancelledSendTasksUnsafe();
            }
        }

        private void CancelRecvTask(RecvTask task)
        {
            /* Mark the task as cancelled. */
            lock (recvLock)
            {
                /* Mark the task as cancelled. */
                Debug.Assert(this.curRecvTask == task || this.recvQueue.Contains(task));
                task.task.SetCanceled();
                task.isCancelled = true;
                
                /* Flush out upcoming cancelled tasks. */
                this.FlushCancelledRecvTasksUnsafe();
            }
        }
        
        /* NOTE: These should be called with the partent's handle list lock held. */
        private void FlushCancelledSendTasksUnsafe()
        {
            /* Cycle through any upcoming cancelled tasks on the queue. */
            while (this.curSendTask != null && this.curSendTask.isCancelled && this.sendQueue.Count > 0)
            {
                this.parent.UnregisterCancellationObjectUnsafe(this.curSendTask.ct.WaitHandle);
                this.curSendTask = this.sendQueue.Dequeue();
            }

            /* Remove the current task if it was cancelled. */
            if (this.curSendTask != null && this.curSendTask.isCancelled)
            {
                this.parent.UnregisterCancellationObjectUnsafe(this.curSendTask.ct.WaitHandle);
                this.curSendTask = null;
            }
        }
        
        private void FlushCancelledRecvTasksUnsafe()
        {
            /* Cycle through any upcoming cancelled tasks on the queue. */
            while (this.curRecvTask != null && this.curRecvTask.isCancelled && this.recvQueue.Count > 0)
            {
                this.parent.UnregisterCancellationObjectUnsafe(this.curRecvTask.ct.WaitHandle);
                this.curSendTask = this.sendQueue.Dequeue();
            }

            /* Remove the current task if it was cancelled. */
            if (this.curRecvTask != null && this.curRecvTask.isCancelled)
            {
                this.parent.UnregisterCancellationObjectUnsafe(this.curRecvTask.ct.WaitHandle);
                this.curRecvTask = null;
            }
        }

        private int CopyBufferToSendBufferUnsafe(ArraySegment<byte> buffer)
        {
            int written = this.sendBuffer.Write(data =>
            {
                int count = Math.Min(data.Count, buffer.Count);
                buffer[..count].CopyTo(data);
                buffer = buffer[count..];
                return count;
            });
            return written;
        }

        /* We're idle if have no recv tasks and have buffered data. */
        public override bool IsReadIdle(bool sockAvail)
        {
            lock (this.recvLock)
                return (this.curRecvTask == null && !this.recvBuffer.IsEmpty) || this.recvShutdownDone;
        }  

        /* We're idle if we have no send tasks and have buffer space. */
        public override bool IsWriteIdle(bool sockAvail)
        {
            lock (this.sendLock)
                return this.curSendTask == null && !this.sendBuffer.IsFull;
        } 

        public override void OnWriteReadyImpl()
        {
            using var l = sendLock.EnterScope();
            
            /* If the send buffer isn't empty, send from it. */
            bool sendMore = true;
            if (!this.sendBuffer.IsEmpty)
            {
                try
                {
                    sendBuffer.Read(data => this.Socket.Send(data));

                    /* If it's still not empty, we must return. */
                    sendMore = this.sendBuffer.IsEmpty;
                }
                catch (SocketException e)
                {
                    /* Sometimes Select is cringe and tags a socket as readable when it's not... so ignore this. */
                    if (e.SocketErrorCode != SocketError.WouldBlock)
                    {
                        if (this.curSendTask != null)
                            this.FinishSendTaskUnsafe(-1,
                                new HtcsException(Conversions.SocketErrorToError(e.SocketErrorCode)));
                        else
                            this.sendError = Conversions.SocketErrorToError(e.SocketErrorCode);

                        return;
                    }

                    sendMore = false;
                }
                catch (Exception e)
                {
                    this.SetSendExceptionUnsafe(ErrorCode.HTCS_EUNKNOWN);
                }
            }
            
            /* Try sending data from the active task's buffer. */
            if (this.curSendTask != null && sendMore)
            {
                try
                {
                    /* While we can still send data and we have active tasks, send from their buffer. */
                    bool cont = true;
                    while (this.curSendTask != null && cont)
                    {
                        /* Sent from the buffer if data is available, otherwise skip sending (for 0 sized sends). */
                        if (this.curSendTask.Finished)
                        {
                            int sent = this.Socket.Send(this.curSendTask.buffer);
                            this.curSendTask.Advance(sent);
                        }
                        
                        /* Check if the task is done now. */
                        if (this.curSendTask.Finished)
                            this.FinishSendTaskUnsafe(this.curSendTask.sent);
                        else
                            cont = false;
                    }
                }
                catch (SocketException e)
                {
                    /* Ignore would-block errors. */
                    if (e.SocketErrorCode != SocketError.WouldBlock)
                    {
                        this.SetSendExceptionUnsafe(Conversions.SocketErrorToError(e.SocketErrorCode));
                        return;
                    }
                }
                catch (Exception e)
                {
                    this.SetSendExceptionUnsafe(ErrorCode.HTCS_EUNKNOWN);
                }
            }
            
            /* Copy as many task buffers into the send buffer as possible. */
            while (this.curSendTask != null && this.curSendTask.buffer.Count <= this.sendBuffer.Free)
            {
                /* Skip sending if this task is already finished (for 0 sized sends). */
                if (!this.curSendTask.Finished)
                {
                    /* Try writing more into the send buffer. */
                    int sent = this.CopyBufferToSendBufferUnsafe(this.curSendTask.buffer);
                    Debug.Assert(sent == this.curSendTask.buffer.Count);
                    this.curSendTask.Advance(sent);
                }
                Debug.Assert(this.curSendTask.Finished);
                    
                /* Finish the task. */
                this.FinishSendTaskUnsafe(this.curSendTask.sent);
            }
        }

        public override void OnReadReadyImpl()
        {
            using var l = recvLock.EnterScope();
            
            /* Send data from the send buffer. */
            try
            {
                /* If we have in-progress tasks, just write directly into their buffers. */
                while (this.curRecvTask != null)
                {
                    /* Receive data if the task requests any. */
                    int res = 0;
                    if (this.curRecvTask.buffer.Count > 0)
                    {
                        res = this.Socket.Receive(this.curRecvTask.buffer, this.curRecvTask.RecvFlags);
                        if (res < 1)
                            throw new RecvShutdownException();

                        this.curRecvTask.Advance(res);
                    }
                    
                    /* Break if the task isn't done. */
                    if (!this.curRecvTask.IsDone)
                        break;

                    /* Mark the task as finished. */
                    this.FinishRecvTaskUnsafe(this.curRecvTask.received);
                }
                
                /* Try to receive data into the recv buffer. */
                recvBuffer.Write(data =>
                {
                    int ret = this.Socket.Receive(data);
                    
                    /* If nothing was received, receiving has been shut off. */
                    if (ret < 1)
                        throw new RecvShutdownException();
                        
                    return ret;
                });
            }
            catch (SocketException e)
            {
                /* Sometimes Select is cringe and tags a socket as readable when it's not... so ignore this. */
                if (e.SocketErrorCode == SocketError.WouldBlock)
                    return;
                
                this.SetRecvExceptionUnsafe(Conversions.SocketErrorToError(e.SocketErrorCode));
            }
            catch (RecvShutdownException)
            {
                /* Shutdown the recv end. */
                this.CompleteRecvShutdownUnsafe();
            }
            catch (Exception)
            {
                this.SetRecvExceptionUnsafe(ErrorCode.HTCS_EUNKNOWN);
            }
        }
        
        private void CompleteRecvShutdownUnsafe()
        {
            /* Set recv shutdown flag. */
            this.recvShutdownDone = true;
            
            /* Flush all current recv tasks. */
            while (this.curRecvTask != null)
                this.FinishRecvTaskUnsafe(0, null);
            
            /* Signal all read select sets. */
            this.FinishReadSelectSets();
        }
        
        private void FinishSendTaskUnsafe(int res, HtcsException? e = null)
        {
            Debug.Assert(this.curSendTask != null);
            
            /* Set the result or exception. */
            if (e != null)
                this.curSendTask.task.SetException(e);
            else
                this.curSendTask.task.SetResult(res);

            var waitHandle = this.curSendTask.ct.WaitHandle;
            
            /* Switch to the next task, if available. */
            if (this.sendQueue.Count > 0)
                this.curSendTask = this.sendQueue.Dequeue();
            else
                this.curSendTask = null;
            
            lock (this.parent.waitHandlesLock)
            {
                /* Unregister its cancellation object. */
                this.parent.UnregisterCancellationObject(waitHandle);
                
                /* Flush cancelled tasks. */
                this.FlushCancelledSendTasksUnsafe();
            }
        }

        private void FinishRecvTaskUnsafe(int res, HtcsException? e = null)
        {
            Debug.Assert(this.curRecvTask != null);
            
            /* Set the result or exception. */
            if (e != null)
                this.curRecvTask.task.SetException(e);
            else
                this.curRecvTask.task.SetResult(res);
            
            var waitHandle = this.curRecvTask.ct.WaitHandle;
            
            /* Switch to the next task, if available. */
            if (this.recvQueue.Count > 0)
                this.curRecvTask = this.recvQueue.Dequeue();
            else
                this.curRecvTask = null;
            
            lock (this.parent.waitHandlesLock)
            {
                /* Unregister its cancellation object. */
                this.parent.UnregisterCancellationObject(waitHandle);
                
                /* Flush cancelled tasks. */
                this.FlushCancelledRecvTasksUnsafe();
            }
        }

        private void SetSendExceptionUnsafe(ErrorCode ec)
        {
            if (this.curSendTask != null)
                this.FinishSendTaskUnsafe(-1, new HtcsException(ec));
            else
                this.sendError = ec;
        }
        
        private void SetRecvExceptionUnsafe(ErrorCode ec)
        {
            if (this.curRecvTask != null)
                this.FinishRecvTaskUnsafe(-1, new HtcsException(ec));
            else
                this.recvError = ec;
        }

        private Task<int> CreateFinishedTask(int res)
        {
            var task = new TaskCompletionSource<int>();
            task.SetResult(res);
            return task.Task;
        }

        private Task<int> CreateErrorTask(ErrorCode error)
        {
            var task = new TaskCompletionSource<int>();
            task.SetException(new HtcsException(error));
            return task.Task;
        }
    }

    private struct PortCollection
    {
        public Dictionary<string, HostPortSocket> ports = new();
        
        public PortCollection() {}
    }

    private const int MaxSessionCount = 0x1000;
    private const string SessionNamePrefix = "$SESSION_";

    private SocketServerManager manager;

    private readonly Lock peerListLock = new();
    private readonly Dictionary<string, PortCollection> peerList = new();

    private readonly Lock setLock = new();
    private readonly List<SelectSet> finishedSets = new();

    private readonly Lock waitHandlesLock = new();
    private readonly List<WaitHandle> waitHandles = new();
    private readonly Dictionary<WaitHandle, ICancellable> waitHandleMap = new ();
    private readonly Thread cancelThread;
    private readonly EventWaitHandle cancelInterruptHandle = new(false, EventResetMode.AutoReset);
    private bool cancelThreadDone = false;

    private readonly Lock sessionIdAllocLock = new();
    private readonly DescriptorAllocator sessionIdAllocator = new(MaxSessionCount);
    
    public HostSocketManagerImpl()
    {
        this.manager = new SocketServerManager(this);
        this.manager.RegisterSocketsProcessedCallback(this.ProcessedFinishedSets);
        
        /* Register the interrupt event to the wait handle list. */
        this.waitHandles.Add(cancelInterruptHandle);
        
        /* Start the cancellation monitor thread. */
        this.cancelThread = new Thread(this.CancellationThread);
        this.cancelThread.Start();
    }

    public override IHostSocket CreatePort(ref SockAddrHtcs addr)
    {
        /* Disallow using port names starting w/ the session prefix. */
        string portName = addr.GetPortName();
        if (portName.StartsWith(SessionNamePrefix))
            throw new HtcsException(ErrorCode.HTCS_EADDRNOTAVAIL);
        
        /* Return EADDRNOTAVAIL if this target is already using this port name. */
        string peerName = addr.GetPeerName();
        if (this.peerList.TryGetValue(peerName, out var ports))
        {
            if (ports.ports.ContainsKey(portName))
                throw new HtcsException(ErrorCode.HTCS_EADDRNOTAVAIL);
        }
        
        /* Create a new socket. */
        var rawSock = new Socket(System.Net.Sockets.AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)
        {
            Blocking = false,
        };
        
        /* Bind it to any port. */
        rawSock.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        
        /* Get port info. */
        var ep = (IPEndPoint)rawSock.LocalEndPoint;
        var info = new HtcsEndPoint()
        {
            Ip = ByteString.CopyFrom(ep.Address.GetAddressBytes()),
            Port = (uint)ep.Port,
            PeerName = peerName,
            PortName = portName
        };
        
        /* Create a port object. */
        var port = new HostPortSocket(this, rawSock, info);

        /* Register the port. */
        this.manager.RegisterSocket(port);
        
        lock (this.peerListLock)
        {
            /* Create an entry for this peer if needed. */
            if (!this.peerList.TryGetValue(info.PeerName, out ports))
            {
                ports = new PortCollection();
                this.peerList.Add(info.PeerName, ports);
            }

            /* Register the port name. */
            ports.ports.Add(info.PortName, port);
        }

        
        return port;
    }

    public override Task<IHostSocket> CreateSession(ref SockAddrHtcs addr)
    {
        throw new HtcsException(ErrorCode.HTCS_EUNKNOWN);
    }

    public override void RegisterHostPort(ref SockAddrHtcs addr, IPEndPoint ip)
    {
        throw new HtcsException(ErrorCode.HTCS_EUNKNOWN);
    }

    public override void Flush() => this.manager.InterruptWorker();

    private bool EarlySelectImpl(List<IHostSocket> readSockets, HashSet<IHostSocket> readOut, List<IHostSocket> writeSockets, HashSet<IHostSocket> writeOut, List<IHostSocket> errorSockets, HashSet<IHostSocket> errorOut)
    {
        var checkImpl = (HashSet<IHostSocket> outList, List<IHostSocket> inList, Func<HostSocketImplBase, bool> checkIdleFunc) =>
        {
            foreach (var sock in inList)
            {
                var impl = (HostSocketImplBase)sock;
                if (checkIdleFunc(impl))
                    outList.Add(impl);
            }
        };
        
        /* Check each list. */
        checkImpl(readOut,  readSockets,  x => x.IsReadIdle(x.SockReadReady));
        checkImpl(writeOut, writeSockets, x => x.IsWriteIdle(x.SockErrorReady));
        checkImpl(errorOut, errorSockets, x => x.HasException());

        /* If complete sockets were found, update the lists immediately. */
        bool found = readOut.Count > 0 || writeOut.Count > 0 || errorOut.Count > 0;
        if (found)
        {
            /* Clear the lists. */
            readSockets.Clear();
            writeSockets.Clear();
            errorSockets.Clear();
            
            /* Copy the new elements. */
            readSockets.AddRange(readOut);
            writeSockets.AddRange(writeOut);
            errorSockets.AddRange(errorSockets);
        }
        
        return found;
    }
    
    public override async Task<int> Select(List<IHostSocket> readSockets, List<IHostSocket> writeSockets, List<IHostSocket> errorSockets, CancellationToken token)
    {
        /* Create output lists. */
        var readSet  = new HashSet<IHostSocket>();
        var writeSet = new HashSet<IHostSocket>();
        var errorSet = new HashSet<IHostSocket>();
        
        /* Check if any are already idle / have errors, immediately return if there are. */
        if (this.EarlySelectImpl(readSockets, readSet, writeSockets, writeSet, errorSockets, errorSet))
            return readSockets.Count + writeSockets.Count + errorSockets.Count;
        
        /* Create a select set. */
        var set = new SelectSet(readSet, writeSet, errorSet);
        
        var registerImpl = (List<IHostSocket> x, Action<HostSocketImplBase, SelectSet> registerFunc) =>
        {
            /* Register the set w/ each socket. */
            foreach (var sock in x)
            {
                var impl = (HostSocketImplBase)sock;
                registerFunc(impl, set);
            }
        };

        /* Register the set with each socket. */
        lock (this.setLock)
        {
            registerImpl(readSockets,  (impl, set) => impl.RegisterReadSelectSet(set));
            registerImpl(writeSockets, (impl, set) => impl.RegisterWriteSelectSet(set));
            registerImpl(errorSockets, (impl, set) => impl.RegisterErrorSelectSet(set));
        }

        /* Wait for the task to be signaled. */
        await set.task.Task;

        var unregisterImpl = (List<IHostSocket> socks, HashSet<IHostSocket> newSocks, Action<HostSocketImplBase, SelectSet> unregisterFunc) =>
        {
            /* Unregister the set. */
            foreach (var sock in socks)
            {
                var impl = (HostSocketImplBase)sock;
                unregisterFunc(impl, set);
            }
            
            /* Clear the socket list and copy the new list. */
            socks.Clear();
            socks.AddRange(newSocks);
            newSocks.Clear();
        };
        
        /* Unregister the set with each socket and copy the results to the input lists. */
        lock (this.setLock)
        {
            unregisterImpl(readSockets,  set.read,      (impl, set) => impl.UnregisterReadSelectSet(set));
            unregisterImpl(writeSockets, set.write,     (impl, set) => impl.UnregisterWriteSelectSet(set));
            unregisterImpl(errorSockets, set.exception, (impl, set) => impl.UnregisterErrorSelectSet(set));
        }
        
        return readSockets.Count + writeSockets.Count + errorSockets.Count;
    }

    public override IPEndPoint? GetPortEndPoint(string host, string portName)
    {
        HostPortSocket sock;
        lock (peerListLock)
        {
            /* Try to find the host. */
            if (!this.peerList.TryGetValue(host, out PortCollection collection))
                return null;

            /* Try to find the port. */
            if (!collection.ports.TryGetValue(portName, out sock))
                return null;
        }

        return sock.GetEndpoint();
    }

    private void UnregisterPort(HostPortSocket sock)
    {
        /* Grab its endpoint info. */
        var ep = sock.GetLocalEndPoint();
        Debug.Assert(ep != null);

        /* Unregister the socket. */
        this.manager.UnregisterSocket(sock);

        /* Unregister its name. */
        lock (this.peerListLock)
        {
            Debug.Assert(this.peerList.ContainsKey(ep.PeerName));
            this.peerList[ep.PeerName].ports.Remove(ep.PortName);
        }

    }

    private void UnregisterSession(HostSessionSocket sock)
    {
        /* Unregister the socket. */
        this.manager.UnregisterSocket(sock);
        
        /* Free its session id. */
        lock (this.sessionIdAllocLock)
            this.sessionIdAllocator.Free(sock.SessionId);
    }

    private void FinishSelectSet(SelectSet set) => this.finishedSets.Add(set);
    
    private HostSessionSocket RegisterSession(Socket rawSock, string hostName)
    {
        /* Check endpoints. */
        if (rawSock.LocalEndPoint == null)
            throw new HtcsException(ErrorCode.HTCS_EADDRNOTAVAIL);
        var rawLocalEp = (IPEndPoint)rawSock.LocalEndPoint;
        
        if (rawSock.RemoteEndPoint == null)
            throw new HtcsException(ErrorCode.HTCS_EADDRNOTAVAIL);
        var rawRemoteEp = (IPEndPoint)rawSock.RemoteEndPoint;
        
        /* Allocate a session id. */
        int sessionId;
        lock (this.sessionIdAllocLock)
        {
            sessionId = this.sessionIdAllocator.Allocate();
            if (sessionId < 0)
                throw new HtcsException(ErrorCode.HTCS_EMFILE);
        }

        try
        {
            /* Setup session name. */
            string sessionName = SessionNamePrefix + sessionId;
        
            /* Setup local endpoint info. */
            var localEp = new HtcsEndPoint()
            {
                Ip = ByteString.CopyFrom(rawLocalEp.Address.GetAddressBytes()),
                Port = (uint)rawLocalEp.Port,
                PeerName = hostName,
                PortName = sessionName
            };

            /* Setup remote endpoint info. */
            var remoteEp = new HtcsEndPoint()
            {
                Ip = ByteString.CopyFrom(rawRemoteEp.Address.GetAddressBytes()),
                Port = (uint)rawRemoteEp.Port,
                PeerName = "Host", // TODO
                PortName = "FIXME" // TODO: Need to somehow communicate this b/w targets
            };

            /* Make it non-blocking. */
            rawSock.Blocking = false;

            var sock = new HostSessionSocket(this, rawSock, localEp, remoteEp, sessionId);

            /* Register the session. */
            this.manager.RegisterSocket(sock);

            return sock;
        }
        catch (Exception)
        {
            this.sessionIdAllocator.Free(sessionId);
            throw;
        }
    }

    private void ProcessedFinishedSets()
    {
        /* Tag any updated select sets as complete. */
        foreach (var set in this.finishedSets)
            set.task.SetResult();
                
        /* Clear the finish set list. */
        this.finishedSets.Clear();
    }

    private void CancellationThread()
    {
        while (!cancelThreadDone)
        {
            /* Get an array of handles. */
            WaitHandle[] handles;
            lock (waitHandlesLock)
                handles = this.waitHandles.ToArray();
            
            /* Wait for some object to finish. */
            int id = WaitHandle.WaitAny(handles);

            /* The first entry is the interrupt handle, ignore signals to it. */
            if (id != 0)
            {
                lock (waitHandlesLock)
                {
                    /* Do nothing if this object was removed already. */
                    if (!this.waitHandleMap.TryGetValue(handles[id], out var obj))
                        continue;

                    /* Cancel the task. */
                    obj.Cancel();
                    
                    /* Unregister this object. */
                    this.UnregisterCancellationObjectUnsafe(handles[id]);
                }
            }
        }
    }
    
    private void RegisterCancellationObject(WaitHandle ct, ICancellable obj)
    {
        lock (waitHandlesLock)
        {
            this.waitHandles.Add(ct);
            this.waitHandleMap.Add(ct, obj);
        }

        /* Wait the cancellation thread. */
        this.cancelInterruptHandle.Set();
    }

    private void UnregisterCancellationObject(WaitHandle ct)
    {
        lock (waitHandlesLock)
            this.UnregisterCancellationObjectUnsafe(ct);
    }

    private void UnregisterCancellationObjectUnsafe(WaitHandle ct)
    {
        this.waitHandles.Remove(ct);
        this.waitHandleMap.Remove(ct);
    }
}