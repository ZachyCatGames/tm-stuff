using System.Diagnostics;
using Test.Htcs;
using TmLibrary;

namespace Test.Services.htcs;

public class HtcsSelectTask : ServiceTask
{
    private TargetSocketManager htcsManager;

    private const int MaxDescriptorsPerList = 0x40;

    public HtcsSelectTask(IService parent, TargetSocketManager manager, uint taskId) : base(parent, TaskType.Listen, taskId, 0)
    {
        this.htcsManager = manager;
    }

    protected override async Task Run()
    {
        /* Setup fd lists. */
        var readList  = new List<Int32>();
        var writeList = new List<Int32>();
        var errorList = new List<Int32>();
        
        /* Receive info packet. */
        using (var pktRef = await this.WaitForPacketByRef())
        {
            var pkt = pktRef.Packet;
            try
            {
                /* Parse the timeout. */
                pkt.Read(out UInt64 tvSec);
                pkt.Read(out UInt64 tvUsec);

                /* Parse the fd lists. */
                var parseListImpl = (List<int> list) =>
                {
                    /* Read the file descriptor count. */
                    pkt.Read(out Int32 count);

                    /* Read each file descriptor. */
                    for (Int32 i = 0; i < count; i++)
                    {
                        pkt.Read(out Int32 val);
                        list.Add(val);
                    }

                    /* Lists cannot contain more than 0x40 descriptors. */
                    if (list.Count > MaxDescriptorsPerList)
                        throw new IndexOutOfRangeException();
                };
                parseListImpl(readList);
                parseListImpl(writeList);
                parseListImpl(errorList);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendError(ErrorCode.HTCS_EINVAL);
                return;
            }
        }

        /* Call Select on our manager. */
        Int32 retval;
        try
        {
            retval = await this.htcsManager.SelectAsync(readList, writeList, errorList, this.GetCancelToken());
        }
        catch (HtcsException e)
        {
            await this.SendError(e.error);
            return;
        }
        catch (Exception e)
        {
            Console.WriteLine("[htcs] Unknown exception in Select:\n{0}", e);
            DebugUtil.DebugBreak();
            await this.SendError(ErrorCode.HTCS_EUNKNOWN);
            return;
        }
        
        /* The lists still cannot contain more than 0x40 descriptors. */
        Debug.Assert(readList.Count <= MaxDescriptorsPerList);
        Debug.Assert(writeList.Count <= MaxDescriptorsPerList);
        Debug.Assert(errorList.Count <= MaxDescriptorsPerList);

        /* Allocate a reply packet. */
        var reply = await this.AllocSendPacketAsync();
        
        /* Setup the reply header. */
        reply.Write(retval);
        reply.Write(ErrorCode.HTCS_ENONE);
        
        /* Write the descriptor lists. */
        var writeListImpl = (List<int> list) =>
        {
            /* Write the number of descriptors. */
            reply.Write((Int32)list.Count);
            
            /* Actually write the descriptors. */
            for (Int32 i = 0; i < list.Count; i++)
                reply.Write((Int32)list[i]);
        };
        writeListImpl(readList);
        writeListImpl(writeList);
        writeListImpl(errorList);
        
        /* Send our reply. */
        await this.SendPacketAsync(reply);
    }

    private async Task SendError(ErrorCode error)
    {
        var pkt = await this.AllocSendPacketAsync();
        
        /* Setup the packet w/ the error code and empty descriptor lists. */
        pkt.Write((Int32)(-1));
        pkt.Write((Int32)error);
        pkt.Write((Int32)0);
        pkt.Write((Int32)0);
        pkt.Write((Int32)0);
        
        await this.SendPacketAsync(pkt);
    }
}