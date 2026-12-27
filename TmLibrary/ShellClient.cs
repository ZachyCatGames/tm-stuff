using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.ConstrainedExecution;

namespace TmLibrary;

public class ShellClient : IDisposable
{
    private object shellHandle;

    private ShellClient(object handle)
    {
        this.shellHandle = handle;
    }

    public static async Task<ShellClient> Create(IPEndPoint address, CancellationToken ct)
    {
        ShellClientManager mgr = ShellClientManager.GetInstance();

        var handle = await mgr.RegisterClientAsync(address, ct);
        Debug.Assert(handle != null);

        return new ShellClient(handle);
    }

    public static async Task<ShellClient> Create(IPEndPoint address, int timeoutMs)
    {
        /* Setup a cts that auto-cancels after timeoutMs. */
        var cts = new CancellationTokenSource();
        cts.CancelAfter(timeoutMs);

        /* Start creating the instance. */
        return await Create(address, cts.Token);
    }

    public void Dispose()
    {
        ShellClientManager.GetInstance().UnregisterClient(this.shellHandle);
    }

    public Task<ShellClientManager.ReplyInfo?> DoCommandAsync(nn.cs.CommandType cmdType, byte[] buffer)
    {
        return ShellClientManager.GetInstance().DoCommandAsync(this.shellHandle, cmdType, buffer);
    }

    public static void FinalizeManager()
    {
        ShellClientManager.GetInstance().Dispose();
    }
}
