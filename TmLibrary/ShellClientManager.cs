using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using TmLibrary.nn.cs;

namespace TmLibrary;

/* NOTE: As of 17.x Nintendo serializes all commands so this is a bit more complicated than needed */
public class ShellClientManager : IDisposable
{
    private static ShellClientManager? sInstance;

    public static ShellClientManager GetInstance()
    {
        if (sInstance == null)
            sInstance = new ShellClientManager();
        return sInstance;
    }
    
    public struct ReplyInfo
    {
        public nn.cs.ReplyHeader header;
        public byte[] buffer;
    }
    
    private class TargetState : IDisposable
    {
        private struct CommandInfo
        {
            public nn.cs.CommandHeader header;
            public byte[] buffer;

            public CommandInfo(nn.cs.CommandType type, UInt64 number, byte[] buffer)
            {
                this.header = new CommandHeader()
                {
                    cmdNumber = number,
                    type      = type,
                    size      = (uint)buffer.Length
                };
            
                this.buffer = buffer;
            }
        }
        
        private enum CommandTaskState
        {
            SendCmd,
            SendHeader,
            ReceiveHeader,
            ReceiveCmd,
            Completed
        }
        
        private class CommandTask
        {
            public readonly TaskCompletionSource<ReplyInfo?> tcs = new();
            public CommandTaskState state;
            public CommandInfo cmd;
            public ReplyInfo reply;
            public UInt64 number;
        
            public CommandTask(nn.cs.CommandType type, UInt64 number, byte[] buffer)
            {
                this.state  = CommandTaskState.SendHeader;
                this.cmd    = new(type, number, buffer);
                this.reply  = new();
                this.number = number;
            }
        }
        
        public Socket Socket { get; init; }

        private CommandTask? currentSendTask;
        private CommandTask? currentReceiveTask;

        private readonly Dictionary<UInt64, CommandTask> receiveReadyTasks = new();
        
        private Queue<CommandTask> sendQueue = new();

        private UInt64 currentTaskId = 1;

        private int receiveOffset;
        private int receiveRemaining;
        private int sendOffset;
        private int sendRemaining;

        private readonly byte[] replyHeaderBuffer = new byte[Unsafe.SizeOf<ReplyHeader>()];
        
        private ArraySegment<byte> receiveBuffer;
        private ArraySegment<byte> sendBuffer;

        private bool receivingHeader = false;

        public bool HasActiveSendTask => this.currentSendTask != null;
        public bool HasActiveReceiveTask => this.currentReceiveTask != null;

        public bool IsReadyForSend => this.HasActiveSendTask;
        public bool IsReadyForReceive => this.HasActiveReceiveTask || this.receiveReadyTasks.Count > 0;

        public TargetState(Socket socket)
        {
            this.Socket = socket;
        }

        public Task<ReplyInfo?> AddTask(CommandType type, byte[] buffer)
        {
            var task = new CommandTask(type, currentTaskId++, buffer);
            if (this.currentSendTask == null)
            {
                Debug.Assert(this.sendQueue.Count == 0);
                this.UpdateCurrentSendTask(task);
            }
            else
                this.sendQueue.Enqueue(task);

            return task.tcs.Task;
        }

        private void UpdateCurrentSendTask(CommandTask task)
        {
            /* Assign the current send task. */
            this.currentSendTask       = task;
            this.currentSendTask.state = CommandTaskState.SendHeader;
            
            /* Update send info. */
            this.ClearSendPointers(MemoryUtils.AsByteSpan(ref this.currentSendTask.cmd.header).ToArray());
        }

        public void Dispose()
        {
            this.Socket.Close();
            this.Socket.Dispose();

            foreach (var task in this.sendQueue)
                task.tcs.TrySetCanceled();
            foreach (var task in this.receiveReadyTasks)
                task.Value.tcs.TrySetCanceled();

            if (this.currentReceiveTask != null)
                this.currentReceiveTask.tcs.TrySetCanceled();
            if (this.currentSendTask != null)
                this.currentSendTask.tcs.TrySetCanceled();
        }

        private void ClearReceivePointers(byte[] buffer)
        {
            this.receiveBuffer    = new ArraySegment<byte>(buffer);
            this.receiveOffset    = 0;
            this.receiveRemaining = this.receiveBuffer.Count;
        }

        private void ClearSendPointers(byte[] buffer)
        {
            this.sendBuffer    = new ArraySegment<byte>(buffer);
            this.sendOffset    = 0;
            this.sendRemaining = this.sendBuffer.Count;
        }
        
        public void OnReadReady()
        {
            /* If no read task is active, setup to read a reply header. */
            if (this.currentReceiveTask == null && !receivingHeader)
            {
                /* Allocate buffer for the reply header. */
                this.ClearReceivePointers(replyHeaderBuffer);
                this.receivingHeader = true;
                
                Debug.WriteLine("[ShellMgr] Begin receive reply header");
            }

            /* Receive data. */
            int received = this.Socket.Receive(this.receiveBuffer[this.receiveOffset..(this.receiveOffset+this.receiveRemaining)]);
            
            /* Advance offset/remaining. */
            this.receiveOffset += received;
            this.receiveRemaining -= received;
            
            /* Check if done in the current state. */
            if (this.receiveRemaining == 0)
            {
                if (this.receivingHeader)
                {
                    /* Decode the header. */
                    ReplyHeader header = Unsafe.As<byte, ReplyHeader>(ref replyHeaderBuffer[0]);
                    
                    /* Find the task the reply is for. */
                    if (!this.receiveReadyTasks.TryGetValue(header.cmdNumber, out var task))
                    {
                        /* TODO. */
                        return;
                    }
                    
                    /* Remove it from the ready list. */
                    this.receiveReadyTasks.Remove(header.cmdNumber);
                    
                    /* The task should be in the header pending state. */
                    if (task.state != CommandTaskState.ReceiveHeader)
                    {
                        /* TODO */
                        return;
                    }

                    /* Assign it as the active receive task + mark it as recv body. */
                    this.currentReceiveTask = task;
                    task.state = CommandTaskState.ReceiveCmd;
                    task.reply.header = header;
                    
                    /* Allocate receive buffer + update receive info. */
                    task.reply.buffer = new byte[header.size];
                    this.ClearReceivePointers(task.reply.buffer);
                    
                    /* Clear receive header flag. */
                    this.receivingHeader = false;

                    Debug.WriteLine("[ShellMgr] Received reply header, body_size={0}", header.size);
                }
                
                /* This may run after the above if the reply size is zero. */
                if (this.receiveRemaining == 0)
                {
                    Debug.Assert(this.currentReceiveTask != null);
                    //Debug.Assert(this.currentReceiveTask.state == CommandTaskState.SendHeader);
                    
                    /* Mark the task as complete + return the result. */
                    this.currentReceiveTask.state = CommandTaskState.Completed;
                    this.currentReceiveTask.tcs.SetResult(this.currentReceiveTask.reply);
                    
                    /* Clear the current receive task. */
                    this.currentReceiveTask = null;
                    
                    Debug.WriteLine("[ShellMgr] Received reply body");
                }
            }
        }
        
        public void OnWriteReady()
        {
            Debug.Assert(this.currentSendTask != null);
            
            /* Send data. */
            int sent = this.Socket.Send(this.sendBuffer[this.sendOffset..(this.sendOffset+this.sendRemaining)]);
            
            /* Advance offset/remaining. */
            this.sendOffset    += sent;
            this.sendRemaining -= sent;
            
            /* Check if the current send passs is done. */
            if (this.sendRemaining == 0)
            {
                if (this.currentSendTask.state == CommandTaskState.SendHeader)
                {
                    /* Update the task's state. */
                    this.currentSendTask.state = CommandTaskState.SendCmd;
                    
                    /* Update send info. */
                    this.ClearSendPointers(this.currentSendTask.cmd.buffer);
                    
                    Debug.WriteLine("[ShellMgr] Sent command header");
                }
                
                if (this.currentSendTask.state == CommandTaskState.SendCmd && this.sendRemaining == 0)
                {
                    /* Switch to the reply header pending state. */
                    this.currentSendTask.state = CommandTaskState.ReceiveHeader;
                    
                    /* Add it to the receive ready dict. */
                    this.receiveReadyTasks.Add(this.currentSendTask.number, this.currentSendTask);

                    /* Switch to a new task if one is pending. */
                    if (this.sendQueue.Count > 0)
                        this.UpdateCurrentSendTask(this.sendQueue.Dequeue());
                    else
                        this.currentSendTask = null;
                    
                    Debug.WriteLine("[ShellMgr] Sent command body");
                }
            }
        }
    }
    
    private Thread? shellThread;
    
    private readonly List<TargetState> targets = new();
    
    private readonly Dictionary<Socket, TargetState> targetsMap = new();

    private readonly Lock targetsLock = new();
    private readonly Lock threadLock  = new();

    private bool done = true;

    public ShellClientManager()
    {
    }

    public void Dispose()
    {
        this.EndWorkerUnsafe();
    }

    public object? RegisterClient(IPEndPoint address)
    {
        using var s = targetsLock.EnterScope();
        
        /* Try to connect. */
        Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Connect(address);
        socket.Blocking = false;
        
        
        TargetState target = new(socket);
        
        /* Register the target. */
        this.targets.Add(target);
        this.targetsMap[socket] = target;
        
        /* Start the worker thread if needed. */
        using (var t = threadLock.EnterScope())
        {
            if (this.done)
                this.StartWorkerUnsafe();
        }

        return socket;
    }

    public void UnregisterClient(object targetId)
    {
        using var t = threadLock.EnterScope();
        
        using (var s = this.targetsLock.EnterScope())
        {
            /* Find the target. */
            if (targetId is not Socket socket)
                return;
            if (!this.targetsMap.TryGetValue(socket, out var target))
                return;
        
            /* Remove it from both lists. */
            this.targets.Remove(target);
            this.targetsMap.Remove(socket);
        
            /* Dispose/destroy it. */
            target.Dispose();
        }
        
        /* Stop the worker if no more clients are registered. */
        if (this.targets.Count == 0 && !this.done)
            this.EndWorkerUnsafe();
    }
    
    public async Task<ReplyInfo?> DoCommandAsync(object targetId, CommandType cmdType, byte[] buffer)
    {
        Task<ReplyInfo?> tcs;
        using (var s = targetsLock.EnterScope())
        {
            if (targetId is not Socket socket)
                return null;
            if (!this.targetsMap.TryGetValue(socket, out var target))
                return null;
            
            tcs = target.AddTask(cmdType, buffer);
        }

        return await tcs;
    }

    private void StartWorkerUnsafe()
    {
        this.EndWorkerUnsafe();
        this.done = false;
        this.shellThread = new(ShellWorker);
        this.shellThread.Start();
    }

    private void EndWorkerUnsafe()
    {
        this.done = true;
        if (this.shellThread != null)
        {
            this.shellThread.Join();
            this.shellThread = null;
        }
    }
    
    private void ShellWorker()
    {
        while (true)
        {
            /* Setup socket lists. */
            var readList  = new List<Socket>();
            var writeList = new List<Socket>();
            var errorList = new List<Socket>();
            using (var s = targetsLock.EnterScope())
            {
                foreach (var target in targets)
                {
                    if (target.IsReadyForSend)
                        writeList.Add(target.Socket);
                    else if (target.IsReadyForReceive)
                        readList.Add(target.Socket);
                    errorList.Add(target.Socket);
                }
                
                /* Check if we're done. */
                if (this.done || errorList.Count == 0)
                {
                    this.done = true;
                    return;
                }

            }
            
            /* Wait for a socket to be ready. */
            Socket.Select(readList, writeList, errorList, 10);

            using (var s = targetsLock.EnterScope())
            {
                /* Check if we're done (again). */
                if (this.done)
                    return;
                
                /* Process reads. */
                foreach (var sock in readList)
                {
                    if (!targetsMap.TryGetValue(sock, out var target))
                        continue;
                    
                    target.OnReadReady();
                }

                /* Process writes. */
                foreach (var sock in writeList)
                {
                    if (!targetsMap.TryGetValue(sock, out var target))
                        continue;
                    
                    target.OnWriteReady();
                }

                /* Process errors. */
                foreach (var sock in errorList)
                {
                    /* Cancel any tasks. */
                    if (!targetsMap.TryGetValue(sock, out var target))
                        continue;
                    
                    /* TODO: do that ^ */
                }
            }
        }
    }
}