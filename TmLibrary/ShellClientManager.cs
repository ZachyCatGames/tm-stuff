using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using TmLibrary.nn.cs;
using TmLibrary.SocketServer;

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
    
    private class TargetState : ISocket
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
        
        private ShellClientManager parent;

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

        public bool CanWrite => this.HasActiveSendTask;
        public bool CanRead => this.HasActiveReceiveTask || this.receiveReadyTasks.Count > 0;
        public bool CheckError => true;

        public TargetState(ShellClientManager parent, Socket socket)
        {
            this.parent = parent;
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

        public void Dispose() {}

        public void DisposeImpl()
        {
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

                    /* Wake the manager. */
                    this.parent.manager.InterruptWorker();
                    
                    Debug.WriteLine("[ShellMgr] Sent command body");
                }
            }
        }
    }
    
    private SocketServerManager manager = new();

    public void Dispose()
    {
        this.manager.Dispose();
    }

    public async Task<object> RegisterClientAsync(IPEndPoint address, CancellationToken ct)
    {
        /* Try to connect. */
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(address, ct);
        socket.Blocking = false;

        var target = new TargetState(this, socket);
        
        /* Register the target. */
        this.manager.RegisterSocket(target);

        return target;
    }

    public void UnregisterClient(object targetId)
    {
        /* Ensure this is a socket. */
        if (targetId is not TargetState)
            return;
    
        /* Queue it for destruction. */
        this.manager.UnregisterSocket((ISocket)targetId);

        /* Flush the destruction. */
        this.manager.InterruptWorker();
    }
    
    public async Task<ReplyInfo?> DoCommandAsync(object targetId, CommandType cmdType, byte[] buffer)
    {
        /* Ensure this is a socket. */
        if (targetId is not TargetState)
            return null;

        /* Add/Start the task. */
        var task = ((TargetState)targetId).AddTask(cmdType, buffer);

        /* Wake the manager. */
        this.manager.InterruptWorker();

        return await task;
    }
}