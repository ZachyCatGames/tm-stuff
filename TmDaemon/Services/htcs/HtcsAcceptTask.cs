using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Test.Htcs;
using TmLibrary;

namespace Test.Services.htcs;

public class HtcsAcceptTask : HtcsTaskBase
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Reply
    {
        public HtcsTaskReplyHeader Header;
        public SockAddrHtcs Address;

        public Reply()
        {
            Debug.Assert(Unsafe.SizeOf<Reply>() == 0x4E);
        }
    }
    
    public HtcsAcceptTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, manager, TaskType.Accept, taskId)
    { }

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
            catch
            {
                /* NOTE: Not sending the addr is fine on release fw, but will fail some assets on debug fw. */
                await this.SendReply(-1, -1, ErrorCode.HTCS_EMSGSIZE, null);
                return;
            }
        }


#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Accept on fd={0}", fd);
#endif

        /* Accept the socket. */
        ErrorCode result = ErrorCode.HTCS_EUNKNOWN;
        Int32 retval = -1;
        SockAddrHtcs? addr = null;
        try
        {
            var ret = await this.htcsManager.AcceptAsync(fd, GetCancelToken());
            addr = ret.Item2;
            retval = ret.Item1;
        }
        catch (HtcsException excpt)
        {
            result = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[htcs] Unknown exception in Accept:\n{0}", e);
            DebugUtil.DebugBreak();
        }

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Accept res={0}", retval);
#endif

        /* Send our reply. */
        await this.SendReply(fd, retval, result, addr);
    }

    private async Task SendReply(int fd, int retval, ErrorCode result, SockAddrHtcs? addr)
    {
        /* Allocate a reply packet. */
        var reply = await this.AllocSendPacketAsync();

        /* Allocate an emtpy addres if needed. */
        if (addr == null)
            addr = new SockAddrHtcs();

        /* Setup our reply. */
        reply.isInitiate = false;
        var replyStruct = new Reply()
        {
            Header = new HtcsTaskReplyHeader(fd, retval, ResultConversion.HtcsToTmipc(result)),
            Address = (SockAddrHtcs)addr
        };
        reply.Write(replyStruct);

        /* Send it off. */
        await this.SendPacketAsync(reply);
    }
}
