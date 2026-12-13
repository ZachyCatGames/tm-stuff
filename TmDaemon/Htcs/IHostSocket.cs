using Test.htcs;

namespace Test.Htcs;

public abstract class IHostSocket : IDisposable
{
    public abstract void Dispose();

    public abstract HostSocketType GetPortType();

    public abstract PortInfo GetPortInfo();

    public abstract Task<(IHostSocket, SockAddrHtcs)> Accept(CancellationToken token);
    
    public abstract void Listen();

    public abstract Task<int> Send(ArraySegment<byte> buffer, int flags, CancellationToken token);
    public abstract Task<int> Recv(ArraySegment<byte> buffer, int flags, CancellationToken token);
}
