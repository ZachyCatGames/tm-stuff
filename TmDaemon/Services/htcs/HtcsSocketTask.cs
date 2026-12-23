using System.Diagnostics;
using Test.Htcs;

namespace Test.Services.htcs;

public class HtcsSocketTask : HtcsTaskBase
{
    readonly TargetSocketManager htcsManager;
    public HtcsSocketTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, manager, TaskType.Socket, taskId)
    {
        this.htcsManager = manager;
    }

    protected override async Task Run()
    {
        /* Receive info packet. */
        Packets.Packet pkt = await this.WaitForPacket();

        /* NOTE: This packet contains what I'm guessing is a fd placeholder? It's not of any use so we'll just ignore it. */
        pkt.Release();

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] CreateSocket");
#endif

        /* Create a new socket. */
        ErrorCode result = ErrorCode.HTCS_EUNKNOWN;
        Int32 newFd = -1;
        try
        {
            newFd = this.htcsManager.CreateSocket();
            result = ErrorCode.HTCS_ENONE;
        }
        catch (HtcsException excpt)
        {
            result = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[htcs] Unknown exception in Socket:\n{0}", e);
        }
#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] CreateSocket fd={0}", newFd);
#endif

        /* Send our reply. */
        await this.SendStandardReply(newFd, result, newFd);
    }
}
