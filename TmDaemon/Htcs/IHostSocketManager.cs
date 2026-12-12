using System.Net;

namespace Test.Htcs;

public interface IHostSocketManager
{
    IHostSocket CreatePort();

    IHostSocket CreateSession(SockAddrHtcs addr);

    void RegisterHostPort(SockAddrHtcs addr, IPEndPoint ip);
}