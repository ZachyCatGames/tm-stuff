using System.Net;
using System.Net.Sockets;

namespace TmLibrary.SocketServer;

public class SocketServerManager : IDisposable
{
    private Thread workThread;
    private Socket selectWakeSocket;
    private bool workThreadInterrupted = false;
    private bool threadDone = false;
    
    private readonly List<ISocket> sockets = new();
    private readonly Dictionary<Socket, ISocket> socketMap = new();
    private readonly Lock socketsLock = new();

    private readonly List<OnSocketsProcessed> socketCallbacks = new();
    
    public delegate void OnSocketsProcessed();
    
    protected virtual void OnSocketProcessingDone() {}

    public SocketServerManager()
    {
        /* Setup the selecter wake socket. */
        this.SetupSelectWakeSocket();
        
        /* Start the worker thread. */
        this.workThread = new(WorkThread);
        this.workThread.Start();
    }

    public void Dispose()
    {
        /* Interrupt the work thread. */
        this.InterruptWorker();
        
        /* Wait for the thread to finish. */
        this.workThread.Join();
    }
    
    public void RegisterSocketsProcessedCallback(OnSocketsProcessed c) => this.socketCallbacks.Add(c);
    public void UnegisterSocketsProcessedCallback(OnSocketsProcessed c) => this.socketCallbacks.Remove(c);
    
    public void RegisterSocket(ISocket sock)
    {
        /* Register the socket. */
        using (var l = this.socketsLock.EnterScope())
        {
            sockets.Add(sock);
            socketMap.Add(sock.Socket, sock);
        }
        
        /* Interrupt the work thread. */
        this.InterruptWorker();
    }

    public void UnregisterSocket(ISocket sock)
    {
        /* Unregister the socket. */
        using (var l = this.socketsLock.EnterScope())
        {
            sockets.Remove(sock);
            socketMap.Remove(sock.Socket);
        }
    }

    public void InterruptWorker()
    {
        this.workThreadInterrupted = true;
        this.selectWakeSocket.Dispose();
    }

    private void SetupSelectWakeSocket()
    {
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
            using (var l = this.socketsLock.EnterScope())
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

                continue;
            }

            using (var l = this.socketsLock.EnterScope())
            {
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
                    sockBase.OnReadReadyImpl();
                }
                
                /* Perform any writes. */
                foreach (var sock in writeList)
                {
                    if (!this.socketMap.TryGetValue(sock, out var sockBase))
                        continue;
                    sockBase.OnWriteReadyImpl();
                }
                
                /* Invoke callbacks. */
                this.socketCallbacks.ForEach(x => x());
            }
        }
    }
}