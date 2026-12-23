using TmLibrary;

namespace Test.Services.hio;

class HostIOCloseTask : HostIOTaskBaseWithManager
{
    public HostIOCloseTask(IService parent, HostFilesystemManager mgr, uint taskId) : base(parent, mgr,TaskType.CloseFile, taskId)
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
        
        /* Try to close the file. */
        var result = HioErrorCode.Unknown;
        try
        {
            this.mgr.CloseFile((int)fd);
            result = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            result = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in CloseFile:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send our reply. */
        await this.SendReply(fd, result);
    }
}