using TmLibrary;

namespace Test.Services.hio;

public class HostDirectoryIOSetPriorityTask : HostIOTaskBaseWithManager
{
    public HostDirectoryIOSetPriorityTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, mgr, TaskType.SetPriorityForDirectory, taskId)
    {}
    
    protected override async Task Run()
    {
        /* Get and parse a packet. */
        Int64 fd;
        Int32 prio;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
                pkt.Read(out prio);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendReply(HioErrorCode.InvalidArgument);
                return;
            }
        }

        Console.WriteLine("[hio] SetPriorityForDirectory, fd={0}", fd);

        /* Try to set the dir's priority. */
        HioErrorCode err = HioErrorCode.Unknown;
        try
        {
            this.mgr.SetPriorityForDirectory((int)fd, prio);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in SetPriorityForDirectory:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err);
    }
}