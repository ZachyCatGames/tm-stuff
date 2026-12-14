using Test.Htcs;

namespace Test.Services.htcs;

public class HtcsListenTask : HtcsTaskBase
{
    private TargetSocketManager htcsManager;
    public HtcsListenTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, manager, TaskType.Listen, taskId)
    {
        this.htcsManager = manager;
    }

    protected override async Task Run()
    {
        /* Receive info packet. */
        Packets.Packet pkt = await this.WaitForPacket();

        /* Parse the packet. */
        Int32 fd, backlogCount;
        try
        {
            pkt.Read(out fd);
            pkt.Read(out backlogCount);
        }
        catch (IndexOutOfRangeException)
        {
            pkt.Release();
            await this.SendStandardReply(-1, ErrorCode.HTCS_EMSGSIZE, -1);
            return;
        }
        pkt.Release();

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Listen on fd={0}", fd);
#endif

        /* Bind the socket. */
        ErrorCode result = 0;
        Int32 retval = 0;
        try
        {
            this.htcsManager.Listen(fd, backlogCount);
        }
        catch (HtcsException excpt)
        {
            result = excpt.error;
            retval = -1;
        }

        /* Send our reply. */
        await this.SendStandardReply(fd, result, retval);
    }

}
