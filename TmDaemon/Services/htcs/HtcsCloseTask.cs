using Test.Htcs;

namespace Test.Services.htcs;

public class HtcsCloseTask : ServiceTask
{
    private TargetSocketManager htcsManager;
    public HtcsCloseTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, TaskType.Close, taskId, 0)
    {
        this.htcsManager = manager;
    }

    protected override async Task Run()
    {
        /* Receive info packet. */
        Packets.Packet pkt = await this.WaitForPacket();

        /* Parse the packet. */
        pkt.Read(out Int32 fd);
        pkt.Release();

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Close on fd={0}", fd);
#endif

        /* Close the socket. */
        Int32 result = 0;
        Int32 retval = 0;
        try
        {
            this.htcsManager.Close(fd);
        }
        catch (HtcsException excpt)
        {
            result = ResultConversion.HtcsToTmipc(excpt.error);
            retval = -1;
        }

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Close res = {0}", retval);
#endif

        /* Allocate a reply packet. */
        var reply = await this.AllocSendPacketAsync();

        /* Setup our reply. */
        reply.isInitiate = false;
        reply.Write(fd);
        reply.Write(retval);
        reply.Write(result);

        /* Send it off. */
        await this.SendPacketAsync(reply);
    }
}
