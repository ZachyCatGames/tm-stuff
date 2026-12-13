using Test.htcs;

namespace Test.Htcs;

public abstract class IHostSocket : IDisposable
{
    public abstract void Dispose();

    public abstract HostSocketType GetPortType();

    public abstract PortInfo GetPortInfo();

    public abstract Task<(IHostSocket, SockAddrHtcs)> AcceptAsync(CancellationToken token);
    
    public abstract void Listen(int backlog);

    public abstract Task<int> SendAsync(ArraySegment<byte> buffer, int flags, CancellationToken token);
    public abstract Task<int> RecvAsync(ArraySegment<byte> buffer, int flags, CancellationToken token);
}
