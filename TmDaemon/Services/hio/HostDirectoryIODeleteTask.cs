using TmLibrary;

namespace Test.Services.hio;

public class HostDirectoryIODeleteTask : HostIOTaskBase
{
    public HostDirectoryIODeleteTask(IService parent, uint taskId) : base(parent, TaskType.DeleteDirectory, taskId)
    {}
    
    protected override async Task Run()
    {
        /* Get the packet. */
        Int64 fd;
        string path;
        bool recursive;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
                path = pkt.ReadString(0x301);
                pkt.Read(out recursive);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendReply(HioErrorCode.InvalidArgument);
                return;
            }
        }

        Console.WriteLine("[hio] DeleteDirectory, fd={0}", fd);

        /* Try to delete the dir. */
        HioErrorCode err = HioErrorCode.Unknown;
        try
        {
            HostFilesystemManager.DeleteDirectory(path, recursive);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in DeleteDirectory:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err);
    }
}