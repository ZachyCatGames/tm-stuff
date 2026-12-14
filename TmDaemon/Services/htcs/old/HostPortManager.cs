using System.Net;
using System.Net.Sockets;
using Test.Htcs;

namespace Test.Services.htcs;

public class HostPortManager
{
    class HostPort
    {
        public UInt32 hostIp;
        public UInt16 hostTcpPort;

        public string htcsPortName;
        public string htcsPeerName;

        public HostPort(UInt32 ip, UInt16 port, string htcsPort, string htcsPeer)
        {
            this.hostIp = ip;
            this.hostTcpPort = port;
            this.htcsPortName = htcsPort;
            this.htcsPeerName = htcsPeer;
        }
    }

    readonly LinkedList<HostPort> hostPorts = new();

    HostPort? FindPortByName(string name)
    {
        foreach (var port in this.hostPorts)
        {
            if (port.htcsPortName == name)
            {
                return port;
            }
        }

        return null;
    }

    public void RegisterPort(UInt32 ip, UInt16 port, string htcsPort, string htcsPeer)
    {
        this.hostPorts.AddLast(new HostPort(ip, port, htcsPort, htcsPeer));
    }

    public ValueTask ConnectAsync(Socket sock, SockAddrHtcs addr, CancellationToken ct)
    {
        /* Find the port. */
        HostPort? port = this.FindPortByName(addr.GetPortName());
        if (port == null)
        {
            throw new HtcsException(ErrorCode.HTCS_EADDRNOTAVAIL);
        }

        /* Try to connect to the host port. */
        return sock.ConnectAsync(new IPEndPoint(port.hostIp, port.hostTcpPort), ct);
    }

    public bool DoesPortNameExist(string portName)
    {
        return this.FindPortByName(portName) != null;
    }
}