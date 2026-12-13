using Test.Htcs;

namespace Test.Services.htcs;

public class HtcsAcceptTask : ServiceTask
{
    private TargetSocketManager htcsManager;
    public HtcsAcceptTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, TaskType.Accept, taskId, 0)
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
        Console.WriteLine("[htcs] Accept on fd={0}", fd);
#endif

        /* Accept the socket. */
        Int32 result = 0;
        Int32 retval = 0;
        SockAddrHtcs? addr = null;
        try
        {
            var ret = await this.htcsManager.AcceptAsync(fd, GetCancelToken());
            addr = ret.Item2;
            retval = ret.Item1;
        }
        catch (HtcsException excpt)
        {
            result = ResultConversion.HtcsToTmipc(excpt.error);
            retval = -1;
        }

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Accept res={0}", retval);
#endif

        /* Allocate a reply packet. */
        var reply = await this.AllocSendPacketAsync();

        /* Address -> bytes. */
        byte[] addrBytes;
        if (retval >= 0 && addr is SockAddrHtcs a)
        {
            addrBytes = a.ToBytes();
        }
        else
        {
            addrBytes = new byte[SockAddrHtcs.PackedSize];
        }

        /* Setup our reply. */
        reply.isInitiate = false;
        reply.Write(fd); // I think these are the same?
        reply.Write(retval);
        reply.Write(result);
        reply.Write(addrBytes);

        /* Send it off. */
        await this.SendPacketAsync(reply);
    }
}
