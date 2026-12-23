using TmLibrary;

namespace Test.Services.hio;

public class HostDirectoryIOReadTask : ServiceTask
{
    HostFilesystemManager mgr;
    
    public HostDirectoryIOReadTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, TaskType.ReadDirectory, taskId, 0)
    {
        this.mgr = mgr;
    }
    
    async Task SendErrorImpl(HioErrorCode err)
    {
        Packets.Packet pkt = await this.AllocSendPacketAsync();
        pkt.Write((Int32)err);
        await this.SendPacketAsync(pkt);
    }

    protected override async Task Run()
    {
        Int64 fd;
        Int32 count;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
                pkt.Read(out count);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendErrorImpl(HioErrorCode.InvalidArgument);
                return;
            }
        }

        Console.WriteLine("[hio] ReadDirectory, fd={0}", fd);
        
        /* Read the directory entries. */
        LinkedList<HioDirectoryEntry> entries;
        try
        {
            entries = this.mgr.ReadDirectory((int)fd, count);
        }
        catch(HioException excpt)
        {
            /* Send an error back. */
            await this.SendErrorImpl(excpt.error);
            return;
        }
        catch(Exception e)
        {
            /* Send an error back. */
            Console.WriteLine("[hio] Unknown exception in ReadDirectory:\n{0}", e);
            DebugUtil.DebugBreak();
            await this.SendErrorImpl(HioErrorCode.Unknown);
            return;
        }
        
        foreach (var entry in entries) {
            Packets.Packet reply = await this.AllocSendPacketAsync();
            reply.Write((Int32)0);
            reply.AdvancePosition(entry.WriteTo(reply.GetBuffer(), Packets.Packet.HeaderSize + 0x4));
            await this.SendPacketAsync(reply);
        }

    }
}