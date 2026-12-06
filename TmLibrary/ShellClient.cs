using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace TmLibrary;

public class ShellClient
{
    private object shellHandle;

    public ShellClient(IPEndPoint address)
    {
        ShellClientManager mgr = ShellClientManager.GetInstance();

        var handle = mgr.RegisterClient(address);
        Debug.Assert(handle != null);
        
        this.shellHandle = handle;
    }

    public Task<ShellClientManager.ReplyInfo?> DoCommandAsync(nn.cs.CommandType cmdType, byte[] buffer)
    {
        return ShellClientManager.GetInstance().DoCommandAsync(this.shellHandle, cmdType, buffer);
    }
}
