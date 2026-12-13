using System.Net;

namespace Test.Htcs;

public abstract class IHostSocketManager
{
    public abstract IHostSocket CreatePort(SockAddrHtcs addr);

    public abstract Task<IHostSocket> CreateSession(SockAddrHtcs addr);

    public abstract void RegisterHostPort(SockAddrHtcs addr, IPEndPoint ip);

    public abstract Task Select(List<IHostSocket> readSocks, List<IHostSocket> writeSockets, List<IHostSocket> errorSockets, CancellationToken token);
}