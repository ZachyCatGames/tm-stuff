using Test.htcs;

namespace Test.Htcs;

public interface IHostSocket : IDisposable
{
    public HostSocketType GetPortType();

    public PortInfo GetPortInfo();

    public Task<(IHostSocket, SockAddrHtcs)> Accept(CancellationToken token);
    
    public void Listen();

    public ValueTask<int> Send(ArraySegment<byte> buffer, int flags, CancellationToken token);
    public ValueTask<int> Recv(ArraySegment<byte> buffer, int flags, CancellationToken token);
}
