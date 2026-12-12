using System.Net;

namespace Test.Htcs;

public interface IHostSocketManager
{
    public IHostSocket CreatePort(SockAddrHtcs addr);

    public Task<IHostSocket> CreateSession(SockAddrHtcs addr);

    public void RegisterHostPort(SockAddrHtcs addr, IPEndPoint ip);

    public Task Select(List<IHostSocket> readSocks, List<IHostSocket> writeSockets, List<IHostSocket> errorSockets, CancellationToken token);
}