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
    
    private Int32 sentSoFar;
    private TargetSocketManager htcsManager;

    public HtcsSendTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, TaskType.Send, taskId, 0)
    {
        this.htcsManager = manager;
    }

    async Task<bool> ProcessImpl(Packets.Packet pkt)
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
            retval = await this.htcsManager.SendAsync(req.FileDescriptor, buf, req.Flags, GetCancelToken());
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

        /* End if this is the final packet or we hit an error. */
        if (req.IsLast != 0 || retval < 0)
        {
            /* Send our reply. */
            await this.SendReply(retval, result);
            
            return true;
        }
        
        /* Increment sent count. */
        this.sentSoFar += retval;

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

    protected override Task Run()
    {
        return this.Process();
    }
}
