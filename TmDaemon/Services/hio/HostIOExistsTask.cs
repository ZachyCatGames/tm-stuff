using TmLibrary;

namespace Test.Services.hio;

public class HostIOExistsTask : HostIOTaskBase
{
    public HostIOExistsTask(IService parent, uint taskId) : base(parent, TaskType.FileExists, taskId)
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
        
        Console.WriteLine("[hio] FileExists, fd={0}", fd);
        
        /* Check if the file exists. */
        HioErrorCode err = HioErrorCode.Unknown;
        bool exists = false;
        try
        {
            exists = HostFilesystemManager.FileExists(path);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in FileExists:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err, exists ? 1 : 0);
    }
}