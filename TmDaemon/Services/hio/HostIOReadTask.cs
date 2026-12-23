using TmLibrary;
using TmLibrary.nn.cs;

namespace Test.Services.hio;

public class HostIOReadTask : ServiceTask
{
    HostFilesystemManager mgr;
    
    public HostIOReadTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, TaskType.ReadFile, taskId, 0)
    {
        this.mgr = mgr;
    }

    protected override async Task Run()
    {
        /* Get and parse a packet. */
        Int64 fd, offset, reamining;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            var pkt = pktRef.Packet;
            try
            {
                /* Parse the packet. */
                pkt.Read(out fd);
                pkt.Read(out offset);
                pkt.Read(out reamining);
            }
            catch (IndexOutOfRangeException)
            {
                /* Setup and send a reply. */
                var r = await this.AllocSendPacketAsync();
                r.isInitiate = false;
                r.Write((Int32)0);
                r.Write((Int32)HioErrorCode.InvalidArgument);
                await this.SendPacketAsync(r);
                return;
            }
        }
        
        Console.WriteLine("[hio] ReadFile, fd={0}", fd);

        HioErrorCode err = HioErrorCode.SuccessContinue;
        while (reamining > 0 && err == HioErrorCode.SuccessContinue)
        {
            /* Allocate a send a packet. */
            Packets.Packet reply = await this.AllocSendPacketAsync();
            reply.isInitiate = false;
            
            /* Determine how much we should read. */
            int curSize = (int)Math.Min(reamining, Packets.Packet.DataMaxSize - 0x8);
            Console.WriteLine("Reading {0}", curSize);
        
            /* Try to read the file. */
            err = HioErrorCode.SuccessContinue;
            try
            {
                await this.mgr.ReadFileAsync((int)fd, reply.GetBuffer(), offset, Packets.Packet.HeaderSize + 0x8, curSize, GetCancelToken());
            }
            catch (HioException excpt)
            {
                err = excpt.error;
                curSize = 0;
            }
            catch (Exception e)
            {
                Console.WriteLine("[hio] Unknown exception in ReadFile:\n{0}", e);
                DebugUtil.DebugBreak();
                err = HioErrorCode.Unknown;
                curSize = 0;
            }
            
            Console.WriteLine("Cringe");
            
            /* Reduce remaining, advance offset. */
            reamining -= curSize;
            offset    += curSize;

            /* Send SuccessEnd if this is the final packet. */
            if (err == HioErrorCode.SuccessContinue && reamining <= 0)
                err = HioErrorCode.SuccessEnd;
        
            /* Setup other reply fields. */
            reply.Write((Int32)curSize);
            reply.Write((Int32)err);
            reply.AdvancePosition(curSize);
        
            /* Send the reply. */
            await this.SendPacketAsync(reply);
        }
    }
}