using System.IO.Pipelines;
using System.Net;

namespace Test.Htcs;

public abstract class IHostSocketManager
{
    public abstract IHostSocket CreatePort(ref SockAddrHtcs addr);

    public abstract Task<IHostSocket> CreateSession(ref SockAddrHtcs addr);

    public abstract void RegisterHostPort(ref SockAddrHtcs addr, IPEndPoint ip);
    
    /* This forces any queued socket deletions to take effect immediately. */
    public abstract void Flush();

    public abstract Task<int> Select(List<IHostSocket> readSocks, List<IHostSocket> writeSockets, List<IHostSocket> errorSockets, CancellationToken token);

    public abstract IPEndPoint? GetPortEndPoint(string host, string portName);
}