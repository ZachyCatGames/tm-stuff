using Test.Htcs;
using TmLibrary;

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
        Int32 fd, backlogCount;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
                pkt.Read(out backlogCount);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendStandardReply(-1, ErrorCode.HTCS_EMSGSIZE, -1);
                return;
            }
        }

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Listen on fd={0}", fd);
#endif

        /* Bind the socket. */
        ErrorCode result = ErrorCode.HTCS_EUNKNOWN;
        Int32 retval = -1;
        try
        {
            this.htcsManager.Listen(fd, backlogCount);
            retval = 0;
            result = ErrorCode.HTCS_ENONE;
        }
        catch (HtcsException excpt)
        {
            result = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[htcs] Unknown exception in Listen:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send our reply. */
        await this.SendStandardReply(fd, result, retval);
    }

}
