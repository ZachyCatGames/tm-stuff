using Test.Htcs;
using TmLibrary;

namespace Test.Services.htcs;

public class HtcsShutdownTask : HtcsTaskBase
{
    private TargetSocketManager htcsManager;
    public HtcsShutdownTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, manager, TaskType.Close, taskId)
    {
        this.htcsManager = manager;
    }

    protected override async Task Run()
    {
        /* Receive info packet. */
        Int32 fd;
        ShutdownType type;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
                pkt.Read(out type);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendStandardReply(-1, ErrorCode.HTCS_EMSGSIZE, -1);
                return;
            }
        }

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Shutdown on fd={0}", fd);
#endif

        /* Close the socket. */
        ErrorCode result = ErrorCode.HTCS_EUNKNOWN;
        Int32 retval = -1;
        try
        {
            this.htcsManager.Shutdown(fd, type);
            retval = 0;
            result = ErrorCode.HTCS_ENONE;
        }
        catch (HtcsException excpt)
        {
            result = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[htcs] Unknown exception in Shutdown:\n{0}", e);
            DebugUtil.DebugBreak();
        }

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Shutdown res = {0}", retval);
#endif
        
        /* Send a reply. */
        await this.SendStandardReply(fd, result, retval);
    }
}
