using TmLibrary;

namespace Test.Services.hio;

// IO type == directory entry type
public class HostIOGetIOTypeTask : HostIOTaskBase
{
    public HostIOGetIOTypeTask(IService parent, uint taskId) : base(parent, TaskType.GetIOType, taskId)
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
                await this.SendReply(HioErrorCode.InvalidArgument);
                return;
            }
        }

        Console.WriteLine("[hio] GetIOType, fd={0}", fd);

        /* Try to get the path's entry type. */
        HioErrorCode err = HioErrorCode.Unknown;
        Int32 ioType = 0;
        try
        {
            ioType = HostFilesystemManager.GetIOType(path);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in GetIOType:\n{0}", e);
            DebugUtil.DebugBreak();
        }
        
        if (ioType == -1)
        {
            ioType = 0;
            err = HioErrorCode.PathNotFound;
        }

        /* Send a reply. */
        await this.SendReply(fd, err, ioType);
    }
}