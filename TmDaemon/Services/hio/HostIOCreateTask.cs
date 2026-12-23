using TmLibrary;

namespace Test.Services.hio;

public class HostIOCreateTask : HostIOTaskBase
{
    public HostIOCreateTask(IService parent, uint taskId) : base(parent, TaskType.CreateFile, taskId)
    {}
    
    protected override async Task Run()
    {
        /* Get the packet. */
        Int64 fd, size;
        string path;
        using (var pktRef = await this.WaitForPacketByRef())
        {
            /* Parse the packet. */
            var pkt = pktRef.Packet;
            try
            {
                pkt.Read(out fd);
                path = pkt.ReadString(0x301);
                pkt.Read(out size);
            }
            catch (IndexOutOfRangeException)
            {
                await this.SendReply(HioErrorCode.InvalidArgument);
                return;
            }
        }

        Console.WriteLine("[hio] CreateFile, fd={0}", fd);

        /* Try to create the file. */
        HioErrorCode err = HioErrorCode.Unknown;
        try
        {
            HostFilesystemManager.CreateFile(path, size);
            err = HioErrorCode.SuccessEnd;
        }
        catch (HioException excpt)
        {
            err = excpt.error;
            Console.WriteLine(excpt);
        }
        catch (Exception e)
        {
            Console.WriteLine("[hio] Unknown exception in CreateFile:\n{0}", e);
            DebugUtil.DebugBreak();
        }

        /* Send a reply. */
        await this.SendReply(fd, err);
    }
}