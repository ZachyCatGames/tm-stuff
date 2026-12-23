using TmLibrary;

namespace Test.Services.hio;

public class HostIOSetSizeTask : HostIOTaskBaseWithManager
{
    public HostIOSetSizeTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, mgr, TaskType.SetFileSize, taskId)
    {}
    
    protected override async Task Run()
    {
        Int64 fd, size;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
                pkt.Read(out size);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendReply(HioErrorCode.InvalidArgument);
                return;
            }
        }
        
        Console.WriteLine("[hio] Set file size, fd={0}", fd);
        
        /* Try to set the file's size. */
        HioErrorCode err = HioErrorCode.SuccessEnd;
        try
        {
            this.mgr.SetFileSize((int)fd, size);
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in SetFileSize:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err);
    }
}