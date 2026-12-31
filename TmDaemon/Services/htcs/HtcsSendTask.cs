using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Test.Htcs;
using Test.Packets;
using TmLibrary;

namespace Test.Services.htcs;

public class HtcsSendTask : ServiceTask
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Request
    {
        public Int32 FileDescriptor;
        public Int32 Flags;
        public Int32 Size;
        public byte IsLast;
        
        public Request()
        {
            Debug.Assert(Unsafe.SizeOf<Request>() == 0xD);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Reply
    {
        public Int32 ReturnValue;
        public Int32 ErrorCode;
        public Int32 ErrorReturnValue;
        
        public Reply()
        {
            Debug.Assert(Unsafe.SizeOf<Reply>() == 0xC);
        }
    }

    private const int ProgressUpdateInterval = 500;

    private readonly TargetSocketManager htcsManager;
    private Int32 sentSoFar;
    private Int32 packetNum;
    private bool useSendProgress;

    public HtcsSendTask(IService parent, TargetSocketManager manager, uint taskId, bool useSendProgress) : base(parent, TaskType.Send, taskId, 0)
    {
        this.htcsManager = manager;
        this.useSendProgress = useSendProgress;
    }

    async Task<bool> ProcessImpl(Packet pkt)
    {
        /* Parse the packet header. */
        Request req;
        int hdrSize = Unsafe.SizeOf<Request>();
        Debug.Assert(hdrSize == 0xD);
        try
        {
            
            pkt.Read(out req);
        }
        catch (IndexOutOfRangeException)
        {
            await this.SendReply(-1, ErrorCode.HTCS_EMSGSIZE);
            return true;
        }

        /* Ensure size is within bounds. */
        if (Packet.DataMaxSize - hdrSize < req.Size)
        {
            await this.SendReply(-1, ErrorCode.HTCS_EMSGSIZE);
            return true;
        }

        /* Get buffer. */
        var buf = pkt.GetDataBuffer(hdrSize, req.Size);

        /* Send the packet to the host socket. */
        ErrorCode result = ErrorCode.HTCS_EUNKNOWN;
        Int32 retval = -1;
        try
        {
            //retval = await this.htcsManager.SendAsync(req.FileDescriptor, buf, (MessageFlag)req.Flags, GetCancelToken());
            retval = req.Size;
            result = ErrorCode.HTCS_ENONE;
        }
        catch (HtcsException excpt)
        {
            result = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[htcs] Unknown exception in Send:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Increment sent count. */
        this.sentSoFar += retval;

        /* End if this is the final packet or we hit an error. */
        if (req.IsLast != 0 || retval < 0)
        {
            if (retval >= 0)
                retval = this.sentSoFar;

            /* Send our reply. */
            await this.SendReply(retval, result);
            
            return true;
        }

        /* If progress updates are enabled, check if we need to send one. */
        if (this.useSendProgress)
        {
            /* Advance packet num. */
            this.packetNum++;

            /* Send an update every $NUM packets. */
            if (this.packetNum % ProgressUpdateInterval == 0)
                await this.SendProgressUpdate();
        }

        return false;
    }

    async Task Process()
    {
        bool done = false;
        while (!done)
        {
            /* Wait for a packet. */
            using (var pktRef = await this.WaitForPacketByRef())
                /* Process the packet. */
                done = await this.ProcessImpl(pktRef.Packet);
        }
    }

    private async Task SendReply(Int32 retval, ErrorCode result)
    {
        var pkt = await this.AllocSendPacketAsync();

        var reply = new Reply()
        {
            ReturnValue = retval,
            ErrorCode = ResultConversion.HtcsToTmipc(result),
            ErrorReturnValue = result == ErrorCode.HTCS_ENONE ? 0 : -1
        };
        pkt.isInitiate = false;
        pkt.Write(reply);

        await this.SendPacketAsync(pkt);
    }

    private async Task SendProgressUpdate()
    {
        var pkt = await this.AllocSendPacketAsync();

        /* Setup reply. */
        pkt.isInitiate = false;
        pkt.taskType   = TaskType.SendProgressUpdate;
        pkt.Write(this.packetNum);

        /* Send it. */
        await this.SendPacketAsync(pkt);
    }

    protected override Task Run()
    {
        return this.Process();
    }
}
