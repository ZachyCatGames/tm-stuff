using TmLibrary;

namespace Test.Services.hio;

public class HostDirectoryIOCloseTask : HostIOTaskBaseWithManager
{
    public HostDirectoryIOCloseTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, mgr, TaskType.CloseDirectory, taskId)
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
        
        /* Close the directory. */
        HioErrorCode err = HioErrorCode.Unknown;
        try {
            this.mgr.CloseDirectory((int)fd);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in CloseDirectory:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send our reply. */
        await this.SendReply(fd, err);
    }
}