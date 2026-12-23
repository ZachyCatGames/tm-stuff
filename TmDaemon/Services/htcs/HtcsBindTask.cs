using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Test.Htcs;
using TmLibrary;

namespace Test.Services.htcs;

public class HtcsBindTask : HtcsTaskBase
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Request
    {
        public Int32 FileDescriptor;
        public SockAddrHtcs Address;

        public Request()
        {
            Debug.Assert(Unsafe.SizeOf<Request>() == 0x46);
        }
    }
    
    private TargetSocketManager htcsManager;
    public HtcsBindTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, manager, TaskType.Bind, taskId)
    {
        this.htcsManager = manager;
    }

    protected override async Task Run()
    {
        /* Receive info packet. */
        Request msg;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out msg);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendStandardReply(-1, ErrorCode.HTCS_EMSGSIZE, -1);
                return;
            }
        }


#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Bind on fd={0}\n" +
            "\tPort Name: {1}\n" +
            "\tPeer Name: {2}", msg.FileDescriptor, msg.Address.GetPortName(), msg.Address.GetPeerName());
#endif

        /* Bind the socket. */
        ErrorCode result = ErrorCode.HTCS_EUNKNOWN;
        Int32 retval = -1;
        try
        {
            this.htcsManager.Bind(msg.FileDescriptor, ref msg.Address);
            retval = 0;
            result = ErrorCode.HTCS_ENONE;
        }
        catch (HtcsException excpt)
        {
            result = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[htcs] Unknown exception in Bind:\n{0}", e);
            DebugUtil.DebugBreak();
        }

#if HTCS_TASK_DEBUG
        Console.WriteLine("[htcs] Bind res = {0}, {1}", retval, result);
#endif
        
        /* Setup our reply. */
        await this.SendStandardReply(msg.FileDescriptor, result, retval);
    }
}
