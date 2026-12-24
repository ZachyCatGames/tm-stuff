
namespace Test.Htcs;

public interface IHostSocket : IDisposable
{
    public void Dispose();

    public SocketConfig GetConfig();
    public void SetConfig(SocketConfig conf);

    public HostSocketType GetSocketType();

    public HtcsEndPoint? GetLocalEndPoint();
    public HtcsEndPoint? GetRemoteEndPoint();

    public Task<(IHostSocket, SockAddrHtcs)> AcceptAsync(CancellationToken token);
    
    public void Listen(int backlog);

    public void Shutdown(ShutdownType type);

    public int Fcntl(FcntlOperation op, FcntlFlag flag);

    public Task<int> SendAsync(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken token);
    public Task<int> RecvAsync(ArraySegment<byte> buffer, MessageFlag flags, CancellationToken token);
}
