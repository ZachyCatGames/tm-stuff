using TmLibrary;

namespace Test.Services.hio;

public class HostIOGetPriorityTask : HostIOTaskBaseWithManager
{
    public HostIOGetPriorityTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, mgr, TaskType.GetPriorityForFile, taskId)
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

        Console.WriteLine("[hio] GetPriorityForFile, fd={0}", fd);

        /* Try to set the file's priority. */
        HioErrorCode err = HioErrorCode.Unknown;
        Int32 prio = -1;
        try
        {
            prio = this.mgr.GetPriorityForFile((int)fd);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in GetPriorityForFile:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err, prio);
    }
}