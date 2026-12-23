using TmLibrary;

namespace Test.Services.hio;

public class HostIOGetSizeTask : HostIOTaskBaseWithManager
{
    public HostIOGetSizeTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, mgr, TaskType.GetFileSize, taskId)
    {}
    
    protected override async Task Run()
    {
        /* Get and parse a packet. */
        Int64 fd;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            try
            {
                /* Parse the packet. */
                pktRef.Packet.Read(out fd);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendReply(HioErrorCode.InvalidArgument);
                return;
            }
        }
        
        Console.WriteLine("[hio] Get file size, fd={0}", fd);
        
        /* Try to get the file's size. */
        Int64 size = 0;
        HioErrorCode err = HioErrorCode.Unknown;
        try
        {
            size = this.mgr.GetFileSize((int)fd);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in GetFileSize:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err, size);
    }
}