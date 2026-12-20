using System.Net.Sockets;

namespace TmLibrary.SocketServer;

public interface ISocket : IDisposable
{
    public Socket Socket { get; }
    
    public bool CanRead { get; }
    public bool CanWrite { get; }
    public bool CheckError { get; }

    public void OnReadReady();
    public void OnWriteRead();
}
