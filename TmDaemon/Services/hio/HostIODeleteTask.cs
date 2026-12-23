using TmLibrary;

namespace Test.Services.hio;

public class HostIODeleteTask : HostIOTaskBase
{
    public HostIODeleteTask(IService parent, uint taskId) : base(parent, TaskType.DeleteFile, taskId)
    {}
    
    protected override async Task Run()
    {
        /* Get the packet. */
        Int64 fd;
        string path;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
                path = pkt.ReadString(0x301);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendReply(HioErrorCode.InvalidArgument);
                return;
            }
        }

        Console.WriteLine("[hio] DeleteFile, fd={0}", fd);

        /* Try to delete the file. */
        HioErrorCode err = HioErrorCode.Unknown;
        try
        {
            HostFilesystemManager.DeleteFile(path);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in DeleteFile:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err);
    }
}