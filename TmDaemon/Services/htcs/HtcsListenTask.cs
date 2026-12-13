using Test.Htcs;

namespace Test.Services.htcs;

public class HtcsListenTask : ServiceTask
{
    private TargetSocketManager htcsManager;
    public HtcsListenTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, TaskType.Listen, taskId, 0)
    {
        this.htcsManager = manager;
    }

    protected override async Task Run()
    {
        /* Receive info packet. */
        Packets.Packet pkt = await this.WaitForPacket();

        /* Parse the packet. */
        pkt.Read(out Int32 fd);
        pkt.Read(out Int32 backlogCount);
        pkt.Release();

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Listen on fd={0}", fd);
#endif

        /* Bind the socket. */
        Int32 result = 0;
        Int32 retval = 0;
        try
        {
            this.htcsManager.Listen(fd, backlogCount);
        }
        catch (HtcsException excpt)
        {
            result = ResultConversion.HtcsToTmipc(excpt.error);
            retval = -1;
        }

        /* Allocate a reply packet. */
        var reply = await this.AllocSendPacketAsync();

        /* Setup our reply. */
        reply.isInitiate = false;
        reply.Write(fd); // I think these are the same?
        reply.Write(retval);
        reply.Write(result);

        /* Send it off. */
        await this.SendPacketAsync(reply);
    }

}
