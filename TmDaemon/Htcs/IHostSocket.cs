using Test.htcs;

namespace Test.Htcs;

public interface IHostSocket : IDisposable
{
    public void Dispose();

    public HostSocketType GetPortType();

    public PortInfo GetPortInfo();

    public Task<(IHostSocket, SockAddrHtcs)> AcceptAsync(CancellationToken token);
    
    public void Listen(int backlog);

    public Task<int> SendAsync(ArraySegment<byte> buffer, int flags, CancellationToken token);
    public Task<int> RecvAsync(ArraySegment<byte> buffer, int flags, CancellationToken token);
}
