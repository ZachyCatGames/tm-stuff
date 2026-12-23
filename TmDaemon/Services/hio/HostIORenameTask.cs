using TmLibrary;

namespace Test.Services.hio;

public class HostIORenameTask : HostIOTaskBase
{
    public HostIORenameTask(IService parent, uint taskId) : base(parent, TaskType.RenameFile, taskId)
    {}
    
    protected override async Task Run()
    {
        Int64 fd;
        string src, dst;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
                src = pkt.ReadString(0x301);
                dst = pkt.ReadString(0x301);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendReply(HioErrorCode.InvalidArgument);
                return;
            }
        }

        Console.WriteLine("[hio] RenameFile, src={0}, dst={1}", src, dst);

        /* Try to rename the file. */
        HioErrorCode err = HioErrorCode.Unknown;
        try
        {
            HostFilesystemManager.RenameFile(src, dst);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in RenameFile:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err);
    }
}