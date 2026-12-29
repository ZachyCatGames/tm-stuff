using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;

namespace TmLibrary.SocketServer;

public class SocketServerManager : IDisposable
{
    private object? parent;

    private Thread workThread;
    private Socket selectWakeSocket;
    private bool workThreadInterrupted = false;
    private bool threadDone = false;
    
    private readonly List<ISocket> sockets = new();
    private readonly Dictionary<Socket, ISocket> socketMap = new();
    private readonly Lock socketsLock = new();

    private readonly Lock callbacksLock = new();
    private readonly List<OnSocketsProcessed> socketCallbacks = new();

    private readonly Lock destroyListLock = new();
    private readonly List<ISocket> destroyList = new();
    
    public delegate void OnSocketsProcessed();
    
    protected virtual void OnSocketProcessingDone() {}

    public SocketServerManager(object? parent = null)
    {
        /* Assign parent (this isn't ever used, it's just to make debugging easier). */
        this.parent = parent;

        /* Setup the selecter wake socket. */
        this.SetupSelectWakeSocket();
        
        /* Start the worker thread. */
        this.workThread = new(WorkThread);
        this.workThread.Start();
    }

    public void Dispose()
    {
        lock (this.socketsLock)
        {
            /* Set the done flag. */
            this.threadDone =true;

            /* Interrupt the work thread. */
            this.InterruptWorkerUnsafe();
        }
        
        /* Wait for the thread to finish. */
        this.workThread.Join();

        /* Destroy every socket. */
        foreach (var sock in this.sockets)
        {
            sock.Dispose();
            sock.DisposeImpl();
        }
    }

    public void RegisterSocketsProcessedCallback(OnSocketsProcessed c)
    {
        using var l = this.callbacksLock.EnterScope();
        this.socketCallbacks.Add(c);
    }

    public void UnegisterSocketsProcessedCallback(OnSocketsProcessed c)
    {
        using var l = this.callbacksLock.EnterScope();
        this.socketCallbacks.Remove(c);
    }
    
    public void RegisterSocket(ISocket sock)
    {
        using var l = this.socketsLock.EnterScope();
        
        /* Register the socket. */
        sockets.Add(sock);
        socketMap.Add(sock.Socket, sock);
        
        /* Interrupt the work thread. */
        this.InterruptWorkerUnsafe();
    }
    
    public void UnregisterSocket(ISocket sock)
    {
        lock (destroyListLock)
            this.destroyList.Add(sock);
    }
    
    public void InterruptWorker()
    {
        using var l = this.socketsLock.EnterScope();
        this.InterruptWorkerUnsafe();
    }

    private void InterruptWorkerUnsafe()
    {
        this.workThreadInterrupted = true;
        this.selectWakeSocket.Dispose();
    }

    private void SetupSelectWakeSocket()
    {
        using var l = this.socketsLock.EnterScope();
        this.selectWakeSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        this.selectWakeSocket.Bind(new IPEndPoint(0,0));
        this.selectWakeSocket.Listen(1);
    }
    
    private void WorkThread()
    {
        while (true)
        {
            /* Setup the socket lists. */
            var readList  = new List<Socket>();
            var writeList = new List<Socket>();
            var errorList = new List<Socket>();
            lock(this.socketsLock)
            {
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
            }
        
            /* Wait for smth to happen. */
            try
            {
                Socket.Select(readList, writeList, errorList, -1);
            }
            catch (ObjectDisposedException)
            {
                if (this.threadDone)
                    return;
                if (this.workThreadInterrupted)
                    this.SetupSelectWakeSocket();

                readList.Clear();
                writeList.Clear();
                errorList.Clear();
            }
            
            foreach (var sock in errorList)
            {
                if (sock == this.selectWakeSocket)
                {
                    this.SetupSelectWakeSocket();
                    continue;
                }
            }
            
            /* Perform any reads. */
            foreach (var sock in readList)
            {
                if (!this.socketMap.TryGetValue(sock, out var sockBase))
                    continue;
                sockBase.OnReadReady();
            }
            
            /* Perform any writes. */
            foreach (var sock in writeList)
            {
                if (!this.socketMap.TryGetValue(sock, out var sockBase))
                    continue;
                sockBase.OnWriteReady();
            }
            
            /* Invoke callbacks. */
            using (var l = callbacksLock.EnterScope())
                this.socketCallbacks.ForEach(x => x());
            
            /* Perform any pending destructions. */
            lock (this.destroyListLock)
            {
                lock (this.socketsLock)
                {
                    foreach (var sock in this.destroyList)
                    {
                        this.sockets.Remove(sock);
                        this.socketMap.Remove(sock.Socket);
                        sock.DisposeImpl();
                    }
                }
                this.destroyList.Clear();
            }
            
        }
    }
}