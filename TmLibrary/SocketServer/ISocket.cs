using System.Net.Sockets;

namespace TmLibrary.SocketServer;

public interface ISocket : IDisposable
{
    public Socket Socket { get; }
    
    public bool CanRead { get; }
    public bool CanWrite { get; }
    public bool CheckError { get; }

    public void OnReadReady();
    public void OnWriteReady();

    /*
     * Dispose should call UnregisterSocket on the manager to queue the socket for deletion.
     * When the socket is actually being deleted, this will be called.
     */
    public void DisposeImpl();
}
