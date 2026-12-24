using Test.Htcs;
using TmLibrary;

namespace Test.Services.htcs;

public class HtcsCloseTask : HtcsTaskBase
{
    private TargetSocketManager htcsManager;
    public HtcsCloseTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, manager, TaskType.Close, taskId)
    {
        this.htcsManager = manager;
    }

    protected override async Task Run()
    {
        /* Receive info packet. */
        Int32 fd;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendStandardReply(-1, ErrorCode.HTCS_EMSGSIZE, -1);
                return;
            }
        }

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Close on fd={0}", fd);
#endif

        /* Close the socket. */
        ErrorCode result = ErrorCode.HTCS_EUNKNOWN;
        Int32 retval = -1;
        try
        {
            this.htcsManager.Close(fd);
            retval = 0;
            result = ErrorCode.HTCS_ENONE;
        }
        catch (HtcsException excpt)
        {
            result = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[htcs] Unknown exception in Close:\n{0}", e);
            DebugUtil.DebugBreak();
        }

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Close res = {0}", retval);
#endif
        
        /* Send a reply. */
        await this.SendStandardReply(fd, result, retval);
    }
}
