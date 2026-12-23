using TmLibrary;

namespace Test.Services.hio;

public class HostIOGetFileTimeStampTask : ServiceTask
{
    public HostIOGetFileTimeStampTask(IService parent, uint taskId) : base(parent, TaskType.GetFileTimeStamp, taskId, 0)
    {}
    
    protected override async Task Run()
    {
        /* Get the packet. */
        Int64 fd, size;
        string path;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
                path = pkt.ReadString(0x301);
                pkt.Read(out size);
            }
            catch (IndexOutOfRangeException)
            {
                /* Setup a reply. */
                Packets.Packet r = await this.AllocSendPacketAsync();
                r.isInitiate = false;
                r.Write(-1);
                r.Write(HioErrorCode.InvalidArgument);
                r.Write((Int64)0);
                r.Write((Int64)0);
                r.Write((Int64)0);

                /* Send the reply. */
                await this.SendPacketAsync(r);
                return;
            }
        }

        Console.WriteLine("[hio] GetFileTimeStamp, fd={0}", fd);

        /* Try to delete the file. */
        HioErrorCode err = HioErrorCode.Unknown;
        FileTimeStamp ft = new(0,0,0);
        try
        {
            ft = HostFilesystemManager.GetFileTimeStamp(path);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in GetFileTimeStamp:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Setup a reply. */
        Packets.Packet reply = await this.AllocSendPacketAsync();
        reply.isInitiate = false;
        reply.Write(fd);
        reply.Write((UInt32)err);
        reply.Write(ft.v1);
        reply.Write(ft.v2);
        reply.Write(ft.v3);

        /* Send the reply. */
        await this.SendPacketAsync(reply);
    }
}