using TmLibrary;

namespace Test.Services.hio;

public class HostDirectoryIOGetPriorityTask : HostIOTaskBaseWithManager
{
    public HostDirectoryIOGetPriorityTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, mgr, TaskType.GetPriorityForDirectory, taskId)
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

        Console.WriteLine("[hio] GetPriorityForDirectory, fd={0}", fd);

        /* Try to set the dir's priority. */
        HioErrorCode err = HioErrorCode.Unknown;
        Int32 prio = -1;
        try
        {
            prio = this.mgr.GetPriorityForDirectory((int)fd);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in GetPriorityForDirectory:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err, prio);
    }
}