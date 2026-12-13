using Test.Htcs;

namespace Test.Services.htcs;

public class HtcsSendTask : ServiceTask
{
    private Int32 sentSoFar;
    private TargetSocketManager htcsManager;

    public HtcsSendTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, TaskType.Send, taskId, 0)
    {
        this.htcsManager = manager;
    }

    async Task<bool> ProcessImpl(Packets.Packet pkt)
    {
        /* Parse the packet recv header. */
        pkt.Read(out int fd);
        pkt.Read(out int flags);
        pkt.Read(out int size);
        pkt.Read(out bool last);

        // TODO: Check size

        /* Get buffer. */
        var buf = pkt.GetDataBuffer(0xD, size);

        /* Send the packet to the host socket. */
        Int32 result = 0;
        Int32 retval = 0;
        try
        {
            retval = await this.htcsManager.SendAsync(fd, buf, flags, GetCancelToken());
        }
        catch (HtcsException excpt)
        {
            result = ResultConversion.HtcsToTmipc(excpt.error);
            retval = -1;
        }
        catch (Exception excpt)
        {
            Console.WriteLine(excpt);
        }

        /* Increment sent count. */
        this.sentSoFar += retval;

        /* End if this is the final packet or we hit an error. */
        if (last || retval < 0)
        {
            /* Error? */
            int errorRetCode;
            if (retval < 0)
            {
                errorRetCode = -1;
                this.sentSoFar = -1;
            }
            else
            {
                errorRetCode = 0;
            }

            /* Allocate a packet for our response. */
            Packets.Packet reply = await this.AllocSendPacketAsync();

            /* Setup the packet. */
            reply.isInitiate = false;
            reply.Write(this.sentSoFar);
            reply.Write(result);
            reply.Write(errorRetCode);

            /* Send the packet to the device. */
            await this.SendPacketAsync(reply);

            return true;
        }

        return false;
    }

    async Task Process()
    {
        bool done = false;
        while (!done)
        {
            /* Wait for a packet. */
            Packets.Packet pkt = await this.WaitForPacket();

            /* Process the packet. */
            done = await this.ProcessImpl(pkt);
            
            /* Release the packet. */
            pkt.Release();
        }
    }

    protected override Task Run()
    {
        return this.Process();
    }
}
