using TmLibrary;

namespace Test.Services.hio;

public class HostDirectoryIORenameTask : HostIOTaskBase
{
    public HostDirectoryIORenameTask(IService parent, uint taskId) : base(parent, TaskType.RenameDirectory, taskId)
    {}
    
    protected override async Task Run()
    {
        Int64 fd;
        string src, dst;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
                src = pkt.ReadString(0x301);
                dst = pkt.ReadString(0x301);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendReply(HioErrorCode.InvalidArgument);
                return;
            }
        }

        Console.WriteLine("[hio] RenameDirectory, fd={0}", fd);

        /* Try to rename the dir. */
        HioErrorCode err = HioErrorCode.Unknown;
        try
        {
            HostFilesystemManager.RenameDirectory(src, dst);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in RenameDirectory:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err);
    }
}