using Test.Htcs;
using TmLibrary;

namespace Test.Services.htcs;

public class HtcsFcntlTask : HtcsTaskBase
{
    private TargetSocketManager htcsManager;
    public HtcsFcntlTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, manager, TaskType.Close, taskId)
    {
        this.htcsManager = manager;
    }

    protected override async Task Run()
    {
        /* Receive info packet. */
        Int32 fd;
        FcntlOperation op;
        FcntlFlag flag;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
                pkt.Read(out op);
                pkt.Read(out flag);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendStandardReply(-1, ErrorCode.HTCS_EMSGSIZE, -1);
                return;
            }
        }

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Fcntl on fd={0}", fd);
#endif

        /* Close the socket. */
        ErrorCode result = ErrorCode.HTCS_EUNKNOWN;
        Int32 retval = -1;
        try
        {
            retval = this.htcsManager.Fcntl(fd, op, flag);
            result = ErrorCode.HTCS_ENONE;
        }
        catch (HtcsException excpt)
        {
            result = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[htcs] Unknown exception in Fcntl:\n{0}", e);
            DebugUtil.DebugBreak();
        }

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Fcntl res = {0}", retval);
#endif
        
        /* Send a reply. */
        await this.SendStandardReply(fd, result, retval);
    }
}
