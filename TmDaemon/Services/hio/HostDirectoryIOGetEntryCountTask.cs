using TmLibrary;

namespace Test.Services.hio;

public class HostDirectoryIOGetEntryCountTask : HostIOTaskBaseWithManager
{
    public HostDirectoryIOGetEntryCountTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, mgr, TaskType.GetDirectoryEntryCount, taskId)
    {}
    
    protected override async Task Run()
    {
        /* Get and parse a packet. */
        Int64 fd;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            try
            {
                pktRef.Packet.Read(out fd);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendReply(HioErrorCode.InvalidArgument);
                return;
            }
        }

        Console.WriteLine("[hio] GetDirectoryEntryCount, fd={0}", fd);

        /* Try to get the dir's entry count. */
        HioErrorCode err = HioErrorCode.Unknown;
        Int64 count = -1;
        try
        {
            count = this.mgr.GetDirectoryEntryCount((int)fd);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in GetDirectoryEntryCount:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err, count);
    }
}