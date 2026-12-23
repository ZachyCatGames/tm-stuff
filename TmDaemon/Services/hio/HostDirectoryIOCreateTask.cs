using TmLibrary;

namespace Test.Services.hio;

public class HostDirectoryIOCreateTask : HostIOTaskBase
{
    public HostDirectoryIOCreateTask(IService parent, uint taskId) : base(parent, TaskType.CreateDirectory, taskId)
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

        Console.WriteLine("[hio] CreateDirectory, fd={0}", fd);

        /* Try to create the dir. */
        HioErrorCode err = HioErrorCode.Unknown;
        try
        {
            HostFilesystemManager.CreateDirectory(path);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in CreateDirectory:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err);
    }
}