namespace Test.Htcs;

public interface IHostSocket
{
    public HostSocketType GetPortType();

    Task<(IHostSocket, SockAddrHtcs)> Accept(CancellationToken token);

    void Listen();

    ValueTask<int> Send(ArraySegment<byte> buffer, int flags, CancellationToken token);
    ValueTask<int> Recv(ArraySegment<byte> buffer, int flags, CancellationToken token);
}
