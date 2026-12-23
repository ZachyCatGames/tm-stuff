using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using LibUsbDotNet;
using Test.Htcs;
using Test.Packets;
using TmLibrary;

namespace Test.Services.htcs;

public class HtcsRecvTask : ServiceTask
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Reply
    {
        public Int32 ReceiveSize;
        public Int32 ReturnValue;
        public Int32 ErrorCode;
        public byte Continue;

        public Reply()
        {
            Debug.Assert(Unsafe.SizeOf<Reply>() == 0xD);
        }
    }
    
    private TargetSocketManager htcsManager;
    public HtcsRecvTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, TaskType.Recv, taskId, 0)
    {
        this.htcsManager = manager;
    }

    async Task Process()
    {
        /* Receive info packet. */
        Int32 fd, flags;
        Int64 remaining;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            var pkt = pktRef.Packet;
            try
            {
                /* NOTE: Not using a struct b/c the alignment here is off. */
                pkt.Read(out fd);
                pkt.Read(out remaining);
                pkt.Read(out flags);
            }
            catch (IndexOutOfRangeException)
            {

                var reply = await this.AllocSendPacketAsync();
                this.WriteReplyHeader(reply, 0, -1, ErrorCode.HTCS_EMSGSIZE, false);
                await this.SendPacketAsync(reply);
                return;
            }
        }

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] recv: size={0}", remaining);
#endif

        bool last = false;
        while (!last)
        {
            /* Allocate a send packet. */
            var reply = await this.AllocSendPacketAsync();

            /* Get data buffer. */
            Int64 curSize = Math.Min(remaining, Packets.Packet.DataMaxSize - 0xD);
            var buf = reply.GetDataBuffer(0xD, (int)curSize);

            /* Receive a packet from the host socket. */
            ErrorCode result = ErrorCode.HTCS_EUNKNOWN;
            Int32 retval = -1;
            try
            {
                retval = await this.htcsManager.RecvAsync(fd, buf, Conversions.ConvertFromWinsockMsgFlags(flags), GetCancelToken());
                result = ErrorCode.HTCS_ENONE;
            }
            catch (HtcsException excpt)
            {
                result = excpt.error;
            }
            catch (Exception e)
            {
                Console.WriteLine("[htcs] Unknown exception in Recv:\n{0}", e);
                DebugUtil.DebugBreak();
            }

            Int32 readSize, errorRetCode;
            if (retval < 0)
            {
                readSize = 0;
                errorRetCode = -1;
            }
            else
            {
                readSize = retval;
                errorRetCode = 0;
                result = 0;
            }

            last = retval == remaining || retval < 1;

            /* Setup the packet. */
            this.WriteReplyHeader(reply, retval, errorRetCode, result, last);
            reply.AdvancePosition(readSize);

            /* Send the packet to the device. */
            await this.SendPacketAsync(reply);

            /* Decrement remaining. */
            remaining -= retval;
        }
    }

    private void WriteReplyHeader(Packet pkt, Int32 size, Int32 retval, ErrorCode result, bool cont)
    {
        pkt.isInitiate = false;
        var reply = new Reply()
        {
            ReceiveSize = size,
            ReturnValue = retval,
            ErrorCode = ResultConversion.HtcsToTmipc(result),
            Continue = (byte)(cont ? 1 : 0)
        };
        pkt.Write(reply);
    }

    protected override Task Run()
    {
        return this.Process();
    }
}
