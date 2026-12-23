using TmLibrary;

namespace Test.Services.hio;

public class HostIOFlushTask : HostIOTaskBaseWithManager
{
    public HostIOFlushTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, mgr, TaskType.FlushFile, taskId)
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

        Console.WriteLine("[hio] FlushFile, fd={0}", fd);

        /* Try to flush the file. */
        HioErrorCode err = HioErrorCode.Unknown;
        try
        {
            await this.mgr.FlushFileAsync((int)fd, GetCancelToken());
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in FlushFile:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send our reply. */
        await this.SendReply(fd, err);
    }
}